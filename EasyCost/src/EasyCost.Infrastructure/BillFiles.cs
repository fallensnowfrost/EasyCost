using EasyCost.Domain;
using Microsoft.Data.Sqlite;

namespace EasyCost.Infrastructure;

public sealed record BillFile(string Name,byte[] Data)
{
    public const int MaxFiles=5,MaxBytes=8*1024*1024,MaxTotal=128*1024*1024;
    public static BillFile FromPath(string path)
    {
        using var input=File.OpenRead(path);
        if(input.Length is <=0 or >MaxBytes) throw new ArgumentException("请选择非空且不超过 8 MB 的文件。");
        var file=new BillFile(Path.GetFileName(path),new byte[(int)input.Length]);
        input.ReadExactly(file.Data);
        Validate(file.Name,file.Data,file.Data.Length);
        return file;
    }
    internal static void Validate(string name,ReadOnlySpan<byte> header,long size)
    {
        bool valid=Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".png"=>header.StartsWith(new byte[]{137,80,78,71,13,10,26,10}),
            ".jpg" or ".jpeg"=>header.StartsWith(new byte[]{255,216,255}),
            ".pdf"=>header.StartsWith("%PDF-"u8),
            _=>false
        };
        if(!valid || name.Length>200 || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
           name!=Path.GetFileName(name) || size is <=0 or >MaxBytes)
            throw new ArgumentException("附件须为 PNG、JPEG 或 PDF，单个不超过 8 MB，文件名不超过 200 个字符。");
    }
}

public sealed partial class LedgerStore
{
    private static bool HasTable(SqliteConnection db,SqliteTransaction tx,string name)=>
        Scalar(db,tx,"SELECT count(*) FROM sqlite_master WHERE type='table' AND name=$0",name)!=0;
    private static void EnsureExtras(SqliteTransaction tx)=>Execute(tx,"""
        CREATE TABLE IF NOT EXISTS bill_labels(
          tx_id TEXT PRIMARY KEY NOT NULL REFERENCES transactions(id),tags TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS bill_files(
          tx_id TEXT NOT NULL REFERENCES transactions(id),position INTEGER NOT NULL,
          name TEXT NOT NULL,content BLOB NOT NULL,PRIMARY KEY(tx_id,position));
        """);

    // Keep the list view lightweight. File bodies are read only when viewing or editing one bill.
    private static Dictionary<Guid,(string Tags,int Count)> ReadExtras(SqliteConnection db,SqliteTransaction tx)
    {
        var result=new Dictionary<Guid,(string Tags,int Count)>();
        if(HasTable(db,tx,"bill_labels"))
        {
            using var labels=Command(db,tx,"SELECT tx_id,tags FROM bill_labels");
            using var r=labels.ExecuteReader();
            while(r.Read())
            {
                string tags=r.GetString(1);
                if(tags!=Bill.NormalizeTags(tags) || !result.TryAdd(Guid.Parse(r.GetString(0)),(tags,0)))
                    throw new InvalidDataException("账单标签格式错误。");
            }
        }
        if(HasTable(db,tx,"bill_files"))
        {
            long total=0;
            using var files=Command(db,tx,"""
                SELECT tx_id,position,name,length(content),substr(content,1,8)
                FROM bill_files ORDER BY tx_id,position
                """);
            using var r=files.ExecuteReader();
            while(r.Read())
            {
                var id=Guid.Parse(r.GetString(0));
                var item=result.GetValueOrDefault(id);
                var size=r.GetInt64(3);
                BillFile.Validate(r.GetString(2),(byte[])r[4],size);
                total+=size;
                if(item.Count>=BillFile.MaxFiles || r.GetInt64(1)!=item.Count || total>BillFile.MaxTotal)
                    throw new InvalidDataException("附件数量、顺序或容量异常。");
                result[id]=(item.Tags??"",item.Count+1);
            }
        }
        return result;
    }

    public BillFile[] FilesFor(Bill bill)
    {
        if(bill.AttachmentCount==0) return [];
        using var db=Open(file,SqliteOpenMode.ReadOnly);
        using var tx=db.BeginTransaction(deferred:true);
        if(Scalar(db,tx,"SELECT revision FROM ledger_state WHERE id=1")!=revision)
            throw new ArgumentException("账本已变化，请重新打开。");
        using var cmd=Command(db,tx,"SELECT name,content FROM bill_files WHERE tx_id=$0 ORDER BY position",bill.Id.ToString());
        using var reader=cmd.ExecuteReader();
        var files=new List<BillFile>();
        while(reader.Read()) files.Add(new(reader.GetString(0),(byte[])reader[1]));
        if(files.Count!=bill.AttachmentCount) throw new InvalidDataException("附件数量不匹配。");
        return files.ToArray();
    }

    public void SaveWithFiles(Bill bill,Guid request,long expected,string labels,IReadOnlyList<BillFile> files)
    {
        string tags=Bill.NormalizeTags(labels);
        if(files.Count>BillFile.MaxFiles) throw new ArgumentException("每笔账单最多 5 个附件。");
        foreach(var f in files) BillFile.Validate(f.Name,f.Data,f.Data.Length);
        Write((next,tx)=>{
            var original=next.Find(bill.Id);
            var updated=bill with {Tags=tags,AttachmentCount=files.Count};
            SaveCore(next,tx,updated,request,expected,updateExtras:true);
            if(tags.Length==0 && files.Count==0 && (original==null ||
                original.Tags.Length==0 && original.AttachmentCount==0)) return;
            EnsureExtras(tx);
            var id=bill.Id.ToString();
            Execute(tx,"DELETE FROM bill_labels WHERE tx_id=$0",id);
            if(tags.Length>0) Execute(tx,"INSERT INTO bill_labels VALUES($0,$1)",id,tags);
            Execute(tx,"DELETE FROM bill_files WHERE tx_id=$0",id);
            long used=Scalar(tx.Connection!,tx,"SELECT coalesce(sum(length(content)),0) FROM bill_files");
            if(used+files.Sum(f=>f.Data.Length)>BillFile.MaxTotal)
                throw new ArgumentException("本账本附件总量上限为 128 MB，含回收站。请先移除不需要的附件。");
            for(int i=0;i<files.Count;i++)
                Execute(tx,"INSERT INTO bill_files VALUES($0,$1,$2,$3)",id,i,files[i].Name,files[i].Data);
        },request);
    }
}
