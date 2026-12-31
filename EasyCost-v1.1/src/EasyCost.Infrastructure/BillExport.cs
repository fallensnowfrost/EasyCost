using EasyCost.Domain;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace EasyCost.Infrastructure;

public static class BillExport
{
    public static string KindLabel(Bill b)=>b.Kind switch
    {
        Kind.Transfer=>"转账",Kind.Refund=>"退款",Kind.Income=>"收入",_=>"支出"
    };

    public static void Save(string path,Ledger book,IReadOnlyList<Bill> bills,bool excel)
    {
        var extension=excel?".xlsx":".csv";
        if(!Path.GetExtension(path).Equals(extension,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"请选择 {extension} 文件。");
        var names=book.Accounts.ToDictionary(a=>a.Id,a=>a.Name);
        IEnumerable<string[]> Rows()
        {
            yield return ["交易日期","时间","收支类型","金额","账户","转入账户","分类","备注","账单编号","标签","附件数"];
            foreach(var b in bills)
                yield return [b.Day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
                    b.Time?.ToString("HH:mm",CultureInfo.InvariantCulture)??"",KindLabel(b),
                    (b.Fen/100m).ToString("F2",CultureInfo.InvariantCulture),names[b.AccountId],
                    b.Destination is Guid id?names[id]:"",b.Category,b.Note,b.Id.ToString(),b.Tags,b.AttachmentCount.ToString(CultureInfo.InvariantCulture)];
        }
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=File.Open(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                if(excel) Workbook(output,Rows());
                else
                {
                    using var writer=new StreamWriter(output,new UTF8Encoding(true));
                    foreach(var row in Rows()) writer.WriteLine(string.Join(",",row.Select(Quote)));
                }
            }
            File.Move(tmp,path,true);
        }
        finally {File.Delete(tmp);}
    }

    private static string Quote(string value)
    {
        // Spreadsheet programs may evaluate a quoted CSV field as a formula.
        var text=value.TrimStart();
        if(text.Length>0 && "=+-@＝＋－＠".Contains(text[0])) value="'"+value;
        return "\""+value.Replace("\"","\"\"")+"\"";
    }

    private static void Workbook(Stream output,IEnumerable<string[]> rows)
    {
        using var zip=new ZipArchive(output,ZipArchiveMode.Create);
        const string ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        void Part(string name,string xml)
        {
            using var writer=new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(xml);
        }
        Part("[Content_Types].xml","""
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
              <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
            </Types>
            """);
        void Link(string path,string type,string target)=>Part(path,$"""
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="{rel}/{type}" Target="{target}"/>
            </Relationships>
            """);
        Link("_rels/.rels","officeDocument","xl/workbook.xml");
        Link("xl/_rels/workbook.xml.rels","worksheet","worksheets/sheet1.xml");
        Part("xl/workbook.xml",$"""
            <workbook xmlns="{ns}" xmlns:r="{rel}"><sheets><sheet name="账单" sheetId="1" r:id="rId1"/></sheets></workbook>
            """);
        using var stream=zip.CreateEntry("xl/worksheets/sheet1.xml").Open();
        using var xml=XmlWriter.Create(stream);
        void Start(string name)=>xml.WriteStartElement(name,ns);
        Start("worksheet");
        Start("cols");
        int column=0;
        foreach(var width in new[]{15,10,14,18,22,22,16,45,40,30,10})
        {
            Start("col");
            xml.WriteAttributeString("min",(++column).ToString());
            xml.WriteAttributeString("max",column.ToString());
            xml.WriteAttributeString("width",width.ToString());
            xml.WriteAttributeString("customWidth","1");
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        Start("sheetData");
        int n=0;
        foreach(var row in rows)
        {
            if(++n>1048576) throw new ArgumentException("超出 Excel 行数限制，请分批导出。");
            Start("row");
            for(int i=0;i<row.Length;i++)
            {
                Start("c");
                xml.WriteAttributeString("r",$"{(char)('A'+i)}{n}");
                if(i==3 && n>1 && row[i].Replace(".","").Length<=15)
                    xml.WriteElementString("v",ns,row[i]);
                else
                {
                    if(row[i].Length>32767) throw new ArgumentException("单元格内容过长，请改用 CSV。");
                    xml.WriteAttributeString("t","inlineStr");
                    Start("is");
                    Start("t");
                    xml.WriteAttributeString("xml","space",null,"preserve");
                    xml.WriteString(row[i]);
                    xml.WriteEndElement();
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        Start("autoFilter");
        xml.WriteAttributeString("ref",$"A1:K{n}");
        xml.WriteEndElement();
        xml.WriteEndElement();
    }
}
