using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace EasyCost.Infrastructure;

public sealed partial class LedgerStore
{
    private readonly TimeProvider time;
    private record Slot(int Index,DateOnly Date,string Hash);
    private record State(Guid Owner,string? Folder,List<Slot> Slots,string? LastPath=null,
        DateTimeOffset? LastSuccess=null,string? Problem=null,string? FailedFolder=null,bool DailyFailure=false);
    private State state=new(Guid.NewGuid(),null,[]);
    private string StateFile=>file+".backups.json";
    public string BackupFolder=>state.Folder??DefaultFolder;
    public string? LastBackup=>state.LastPath;
    public DateTimeOffset? LastBackupTime=>state.LastSuccess;
    public string? BackupProblem=>state.Problem;
    public Func<bool>? AllowUnprotectedWrite { get; set; }
    private (string Path,DateOnly Day,long Size,DateTime Modified)? verified;

    private void LoadBackupState()
    {
        if(!File.Exists(file) || !File.Exists(StateFile)) return;
        try
        {
            var loaded=JsonSerializer.Deserialize<State>(File.ReadAllText(StateFile));
            if(loaded==null || loaded.Owner==Guid.Empty || loaded.Slots==null ||
                loaded.Slots.Any(s=>s==null || s.Index is <1 or >30 || s.Hash?.Length!=64) ||
                loaded.Slots.Select(s=>s.Index).Distinct().Count()!=loaded.Slots.Count ||
                (loaded.Folder!=null && !Path.IsPathFullyQualified(loaded.Folder))) throw new InvalidDataException();
            state=loaded;
        }
        catch(Exception ex) when(ex is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            state=state with {Problem="备份配置无法读取，已回到默认目录，请重新核对。"};
        }
    }

    private void Persist(State next)
    {
        string temp=StateFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(next));
        File.Move(temp,StateFile,true);
        state=next;
    }
    public void SetBackupFolder(string folder)
    {
        folder=Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if(folder.Equals(BackupFolder,StringComparison.OrdinalIgnoreCase)) return;
        Directory.CreateDirectory(folder);
        Persist(state with {Folder=folder,Slots=[],Owner=Guid.NewGuid(),FailedFolder=null,DailyFailure=true});
        verified=null;
    }

    public string RetryBackup()=>state.DailyFailure?Backup(true):Backup(directory:state.FailedFolder);
    public string Backup(bool daily=false,string? directory=null)=>
        BackupCore(daily?"daily":"manual",daily?BackupFolder:directory??BackupFolder);

    private static bool IsBackupError(Exception ex)=>ex is IOException or SqliteException or InvalidDataException
        or UnauthorizedAccessException or ArgumentException or CryptographicException or FormatException or InvalidOperationException;
    private static string Explain(Exception ex)=>ex switch
    {
        UnauthorizedAccessException or SqliteException {SqliteErrorCode:3 or 8}=>"目录不可写，请检查权限或更换目录。",
        SqliteException {SqliteErrorCode:13} or IOException { HResult:unchecked((int)0x80070070) }=>"磁盘空间不足，请更换备份目录。",
        SqliteException {SqliteErrorCode:5 or 6}=>"账本正被占用，请稍后重试。",
        InvalidDataException=>"快照校验失败或副本已被修改，请更换目录，原副本已保留。",
        _=>"无法创建或校验备份，请检查磁盘、目录和文件占用。"
    };
    private static string Hash(string path)
    {
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
    private string SlotPath(int index)=>Path.Combine(BackupFolder,$"daily-{state.Owner:N}-{index:00}.db");
    internal Action? BeforeSnapshotWrite { get; set; }
    private string BackupCore(string purpose,string folder)
    {
        bool daily=purpose=="daily";
        try
        {
            var now=time.GetLocalNow();
            var day=DateOnly.FromDateTime(now.DateTime);
            string? existing=null;
            Slot? rotate=null;
            int slot=0;
            if(daily)
            {
                var current=state.Slots.FirstOrDefault(s=>s.Date==day);
                if(current!=null && Protected && !Encrypted(SlotPath(current.Index)))
                {
                    state=state with {Owner=Guid.NewGuid(),Slots=[]};
                    current=null;
                }
                if(current!=null)
                {
                    existing=SlotPath(current.Index);
                    var info=new FileInfo(existing);
                    if(info.Exists)
                    {
                        var stamp=(existing,day,info.Length,info.LastWriteTimeUtc);
                        if(verified!=stamp)
                        {
                            if(Hash(existing)!=current.Hash) throw new InvalidDataException();
                            verified=stamp;
                        }
                        if(state.DailyFailure && state.Problem!=null)
                            Persist(state with {Problem=null,FailedFolder=null,DailyFailure=false});
                        return existing;
                    }
                    slot=current.Index;
                }
                else if(state.Slots.Count==30)
                {
                    rotate=state.Slots[0];
                    slot=rotate.Index;
                }
                else slot=Enumerable.Range(1,30).First(i=>state.Slots.All(s=>s.Index!=i));
            }
            Directory.CreateDirectory(folder);
            var path=daily?SlotPath(slot):Path.Combine(folder,$"{purpose}-{now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.db");
            var temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            BeforeSnapshotWrite?.Invoke();
            if(key!=null)
            {
                using var encryptedSource=Open(file,SqliteOpenMode.ReadOnly);
                Seal(encryptedSource,temp,key,salt!,true);
            }
            else using(var source=Open(file,SqliteOpenMode.ReadOnly))
            using(var dest=Open(temp,SqliteOpenMode.ReadWriteCreate))
            {
                source.BackupDatabase(dest);
                using var tx=dest.BeginTransaction();
                Read(dest,tx);
                tx.Commit();
            }
            var slots=state.Slots.ToList();
            if(daily)
            {
                slots.RemoveAll(s=>s.Index==slot);
                slots.Add(new(slot,day,Hash(temp)));
            }
            // Replace only the one recorded, unchanged snapshot owned by this ledger.
            if(rotate!=null && File.Exists(path))
            {
                if(Hash(path)!=rotate.Hash) throw new InvalidDataException();
                File.Replace(temp,path,null);
            }
            else File.Move(temp,path);
            verified=null;
            Persist(state with {Slots=slots,LastPath=path,LastSuccess=now,Problem=null,FailedFolder=null,DailyFailure=false});
            return path;
        }
        catch(Exception ex) when(IsBackupError(ex))
        {
            state=state with {Problem=Explain(ex),FailedFolder=folder,DailyFailure=daily};
            try { Persist(state); } catch(Exception err) when(IsBackupError(err)) { }
            throw;
        }
    }

    private static string? ReadSettings(SqliteConnection db,SqliteTransaction? tx)
    {
        if(Scalar(db,tx,"SELECT count(*) FROM sqlite_master WHERE type='table' AND name='settings'")==0) return null;
        using var cmd=Command(db,tx,"SELECT value_json FROM settings WHERE key='shortcuts'");
        return cmd.ExecuteScalar() as string;
    }
    private static void PutSettings(SqliteTransaction tx,string json)
    {
        Execute(tx,"CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY,value_json TEXT NOT NULL)");
        Execute(tx,"INSERT OR REPLACE INTO settings VALUES('shortcuts',$0)",json);
    }
    public string? LoadShortcuts()
    {
        using var db=Open(file,SqliteOpenMode.ReadOnly);
        return ReadSettings(db,null);
    }
    public void SaveShortcuts(string json)
    {
        using var db=Open(file,SqliteOpenMode.ReadWrite);
        using var tx=db.BeginTransaction();
        if(Scalar(db,tx,"SELECT revision FROM ledger_state WHERE id=1")!=revision)
            throw new InvalidOperationException("账本已变化");
        PutSettings(tx,json);
        tx.Commit();
        FlushVault(db);
    }
}
