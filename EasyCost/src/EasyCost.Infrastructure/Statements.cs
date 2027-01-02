using EasyCost.Domain;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;

namespace EasyCost.Infrastructure;

public record Statement(Bill[] Rows,int Duplicates,int Ignored,int Invalid)
{
    public Bill[] ReviewRows { get; init; } = [];
    public Dictionary<Guid,string> TradeNumbers { get; init; } = new();
    private static IEnumerable<string[]> Lines(string path)
    {
        if(Path.GetExtension(path).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
        {
            using var zip=ZipFile.OpenRead(path);
            XDocument Load(ZipArchiveEntry entry)
            {
                using var stream=entry.Open();
                using var xml=XmlReader.Create(stream,new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=24000000});
                return XDocument.Load(xml);
            }
            XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            string Text(XElement cell)=>string.Concat(cell.Descendants(ns+"t").Select(t=>t.Value));
            var strings=zip.GetEntry("xl/sharedStrings.xml") is {} list?Load(list).Descendants(ns+"si").Select(Text).ToArray():[];
            var sheet=Load(zip.GetEntry("xl/worksheets/sheet1.xml")??throw new InvalidDataException());
            foreach(var row in sheet.Descendants(ns+"row"))
            {
                var fields=new List<string>();
                foreach(var cell in row.Elements(ns+"c"))
                {
                    int pos=0;
                    foreach(char ch in ((string?)cell.Attribute("r")??"").TakeWhile(char.IsAsciiLetterUpper))
                        pos=checked(pos*26+ch-'A'+1);
                    if(pos>256) break;
                    while(fields.Count<pos-1) fields.Add("");
                    var value=cell.Element(ns+"v")?.Value??"";
                    fields.Add((string?)cell.Attribute("t") switch {"s"=>strings[int.Parse(value)],"inlineStr"=>Text(cell),_=>value});
                }
                yield return fields.ToArray();
            }
            yield break;
        }
        var bytes=File.ReadAllBytes(path);
        string text;
        try {text=new UTF8Encoding(false,true).GetString(bytes);}
        catch(DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            text=Encoding.GetEncoding(54936).GetString(bytes);
        }
        using var parser=new TextFieldParser(new StringReader(text.TrimStart('\uFEFF')));
        parser.SetDelimiters(text.Count(c=>c=='\t')>text.Count(c=>c==',')?"\t":",");
        while(!parser.EndOfData) yield return parser.ReadFields()??[];
    }

    public static Statement Read(string path,Account account,Ledger book,DateTime now)
    {
        if(new FileInfo(path).Length>24000000) throw new ArgumentException("请分批导入，每个文件不超过 24 MB。");
        var rows=new List<Bill>();
        var review=new List<Bill>();
        var numbers=new Dictionary<Guid,string>();
        var occurrences=new Dictionary<string,int>();
        var known=book.Bills.Select(b=>(b.AccountId,b.Day,b.Time,b.Kind,b.Fen,b.Note)).ToHashSet();
        var ids=new HashSet<Guid>();
        int date=-1,amount=-1,flow=-1,credit=-1,debit=-1,note=-1,status=-1,number=-1,type=-1,stamp=-1;
        int skip=0,dup=0,bad=0;
        foreach(var cells in Lines(path))
        {
            if(date<0)
            {
                var headers=cells.Select(h=>h.Trim().Replace(" ","").Replace("（","(").Replace("）",")").Replace("(元)","")).ToArray();
                int Col(params string[] names)=>Array.FindIndex(headers,names.Contains);
                date=Col("交易时间","交易日期","日期","交易日期时间","记账日期","交易日","入账日期");
                if(date<0) continue;
                stamp=Col("时间","交易时刻");
                amount=Col("金额","交易金额","发生额","交易金额(人民币)");
                credit=Col("收入金额","收入","贷方发生额","贷方金额","存入");
                debit=Col("支出金额","支出","借方发生额","借方金额","支取");
                flow=Col("收/支","收支","收支类型","借贷标志","收支方向");
                note=Col("商品","商品说明","摘要","交易摘要","备注","交易对方","对方户名");
                type=Col("交易类型","交易分类","分类");
                status=Col("交易状态","当前状态","状态");
                number=Col("交易单号","交易订单号","交易号","流水号","交易流水号");
                if(amount<0 && (credit<0 || debit<0)) date=-1;
                continue;
            }
            string Get(int i)=>i>=0 && i<cells.Length?cells[i].Trim():"";
            if(Get(date)=="" || Get(date).StartsWith("---")) continue;
            try
            {
                var raw=Get(date);
                if(!DateTime.TryParseExact(raw,"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var time) &&
                   !DateTime.TryParse(raw,CultureInfo.GetCultureInfo("zh-CN"),DateTimeStyles.AllowWhiteSpaces,out time))
                    time=DateTime.FromOADate(double.Parse(raw,CultureInfo.InvariantCulture));
                if(TimeOnly.TryParse(Get(stamp),out var clock)) time=time.Date+clock.ToTimeSpan();
                var day=DateOnly.FromDateTime(time);
                TimeOnly? minute=raw.Contains(':') || time.TimeOfDay!=TimeSpan.Zero || Get(stamp)!=""?new(time.Hour,time.Minute):null;
                var state=Get(status);
                var direction=Get(flow);
                var label=Get(type);
                var memo=Get(note);
                static string Clean(string s)=>s.Replace("¥","").Replace("￥","").Replace(",","").Trim();
                var value=Clean(Get(amount));
                if(amount<0)
                {
                    bool incoming=decimal.TryParse(Clean(Get(credit)),out var income) && income>0;
                    value=Clean(Get(incoming?credit:debit));
                    direction=incoming?"收入":"支出";
                }
                if(new[]{"关闭","失败","撤销","处理中","待付款","已全额退款","已退款","已取消"}.Any(state.Contains) ||
                   direction is "不计收支" or "不计入收支" or "中性交易" or "/" || label.Contains("转账") || label.Contains("提现"))
                {skip++;continue;}
                Kind kind;
                if(direction.Contains("支") || direction is "借" or "借方" or "付款") kind=Kind.Expense;
                else if(direction.Contains("收") || direction is "贷" or "贷方" or "收款") kind=Kind.Income;
                else if(flow<0) kind=value.StartsWith('-')?Kind.Expense:Kind.Income;
                else {skip++;continue;}
                if(kind==Kind.Income && label.Contains("退款")) kind=Kind.Refund;
                var fen=Ledger.ParseFen(value.TrimStart('+','-'));
                if(day<account.Start || day.ToDateTime(minute??TimeOnly.MinValue)>now){bad++;continue;}
                var words=label+memo;
                bool Has(params string[] terms)=>terms.Any(words.Contains);
                var category=kind==Kind.Income?(Has("工资","薪资","薪酬")?"工资":"其他收入"):
                    Has("餐饮","外卖","咖啡","饭","早餐","美食","奶茶")?"餐饮":Has("交通","打车","地铁","公交","滴滴","铁路")?"交通":
                    Has("居住","房租","水费","电费","物业")?"居住":Has("购物","超市","淘宝","京东","日用")?"购物":"其他支出";
                var trade=Get(number);
                var identity=trade.Length>2?trade:$"{day:yyyyMMdd}|{minute:HHmm}|{fen}|{memo}";
                var key=$"statement/{account.Id:N}/{kind}/{identity}";
                // Preserve existing IDs. Identical rows without a trade number need separate reviewable IDs.
                if(trade.Length<=2)
                {
                    int index=occurrences.GetValueOrDefault(key);
                    occurrences[key]=index+1;
                    if(index>0) key+=$"/occurrence/{index}";
                }
                var id=LedgerStore.StableId(key);
                if(!ids.Add(id) || book.Find(id)!=null){dup++;continue;}
                var target=known.Add((account.Id,day,minute,kind,fen,memo)) ? rows : review;
                target.Add(new(id,kind,fen,account.Id,null,day,minute,category,memo,default));
                numbers[id]=trade;
            }
            catch(Exception ex) when(ex is ArgumentException or FormatException or OverflowException){bad++;}
        }
        if(date<0) throw new ArgumentException("未识别表头。请提供交易日期、金额和收支方向，或分别列出收入金额与支出金额。");
        return new(rows.ToArray(),dup,skip,bad){ReviewRows=review.ToArray(),TradeNumbers=numbers};
    }
}
