using EasyCost.Domain;
using Microsoft.Data.Sqlite;
using System.Globalization;

namespace EasyCost.Infrastructure;

public sealed partial class LedgerStore
{
    static LedgerStore() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
    private readonly string file;
    private long revision;
    public Ledger Book { get; private set; } = new();
    private string DefaultFolder => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "Backups"));
    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    private static DateOnly Parse(string s) => DateOnly.ParseExact(s,"yyyy-MM-dd",CultureInfo.InvariantCulture);
    private static DateTime Timestamp(string s) => DateTime.ParseExact(s,"O",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind);

    private static SqliteConnection Plain(string path, SqliteOpenMode mode)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource=path, Mode=mode, Pooling=false, ForeignKeys=true, DefaultTimeout=3
        }.ToString());
        try
        {
            db.Open();
            if (Scalar(db,null,"PRAGMA foreign_keys") != 1) throw new InvalidDataException();
            return db;
        }
        catch { db.Dispose(); throw; }
    }
    private static SqliteCommand Command(SqliteConnection db, SqliteTransaction? tx,string sql,params object?[] args)
    {
        var cmd=db.CreateCommand();
        cmd.Transaction=tx;
        cmd.CommandText=sql;
        for(int i=0;i<args.Length;i++) cmd.Parameters.AddWithValue("$"+i,args[i]??DBNull.Value);
        return cmd;
    }
    private static long Scalar(SqliteConnection db,SqliteTransaction? tx,string sql,params object?[] args)
    {
        using var cmd=Command(db,tx,sql,args);
        return (long)cmd.ExecuteScalar()!;
    }
    private static void Execute(SqliteTransaction tx,string sql,params object?[] args)
    {
        using var cmd=Command(tx.Connection!,tx,sql,args);
        cmd.ExecuteNonQuery();
    }

    private const string Schema="""
        CREATE TABLE ledger_state(id INTEGER PRIMARY KEY CHECK(id=1),revision INTEGER NOT NULL);
        INSERT INTO ledger_state VALUES(1,0);
        CREATE TABLE accounts(id TEXT PRIMARY KEY NOT NULL,name TEXT NOT NULL,name_key TEXT NOT NULL UNIQUE,
          kind TEXT NOT NULL,opening_day TEXT NOT NULL,opening_fen INTEGER NOT NULL CHECK(opening_fen>=0),
          sort_order INTEGER NOT NULL,version INTEGER NOT NULL DEFAULT 1);
        CREATE TABLE categories(id TEXT PRIMARY KEY NOT NULL,name TEXT NOT NULL,kind TEXT NOT NULL,UNIQUE(name,kind));
        INSERT INTO categories VALUES ('food','餐饮','expense'),('travel','交通','expense'),('shop','购物','expense'),
          ('home','居住','expense'),('other','其他支出','expense'),('salary','工资','income'),('extra','其他收入','income');
        CREATE TABLE transactions(id TEXT PRIMARY KEY NOT NULL,kind TEXT NOT NULL CHECK(kind IN ('expense','income','refund','transfer')),
          amount_fen INTEGER NOT NULL CHECK(amount_fen>0),day TEXT NOT NULL,minute INTEGER CHECK(minute BETWEEN 0 AND 1439),
          category_id TEXT REFERENCES categories(id),note TEXT NOT NULL,created_utc TEXT NOT NULL,updated_utc TEXT NOT NULL,
          version INTEGER NOT NULL,deleted INTEGER NOT NULL DEFAULT 0 CHECK(deleted IN (0,1)),
          CHECK((kind='transfer')=(category_id IS NULL)));
        CREATE TABLE entries(tx_id TEXT NOT NULL REFERENCES transactions(id),account_id TEXT NOT NULL REFERENCES accounts(id),
          delta_fen INTEGER NOT NULL CHECK(delta_fen<>0),PRIMARY KEY(tx_id,account_id));
        CREATE TABLE receipts(request_id TEXT PRIMARY KEY NOT NULL,tx_id TEXT NOT NULL REFERENCES transactions(id),
          result_version INTEGER NOT NULL,committed_utc TEXT NOT NULL,operation TEXT NOT NULL);
        CREATE INDEX active_day ON transactions(day DESC,minute DESC,created_utc DESC,id DESC) WHERE deleted=0;
        CREATE INDEX category_day ON transactions(category_id,day);
        CREATE INDEX account_tx ON entries(account_id,tx_id);
        PRAGMA user_version=1;
        """;

    public LedgerStore(string path,TimeProvider? clock=null,bool seedWallets=false,string? password=null)
    {
        file=Path.GetFullPath(path);
        time=clock??TimeProvider.System;
        LoadBackupState();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        bool fresh=!File.Exists(file);
        using var db=Open(file, fresh?SqliteOpenMode.ReadWriteCreate:SqliteOpenMode.ReadWrite,password);
        using var tx=db.BeginTransaction();
        if(fresh && Scalar(db,tx,"PRAGMA user_version")==0)
        {
            Execute(tx,Schema);
            if(seedWallets)
                foreach(var wallet in MissingWallets()) InsertAccount(Book,tx,wallet);
        }
        (Book,revision)=Read(db,tx);
        tx.Commit();
    }

    private static (Ledger,long) Read(SqliteConnection db,SqliteTransaction tx,List<Bill>? trash=null)
    {
        if(Scalar(db,tx,"PRAGMA user_version")!=1) throw new InvalidDataException("版本不兼容");
        using(var check=Command(db,tx,"PRAGMA quick_check"))
            if(check.ExecuteScalar() as string!="ok") throw new InvalidDataException();
        using(var fk=Command(db,tx,"PRAGMA foreign_key_check"))
            if(fk.ExecuteScalar()!=null) throw new InvalidDataException();
        if(Scalar(db,tx,"SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN ('accounts','categories','transactions','entries','ledger_state','receipts')")!=6)
            throw new InvalidDataException("缺少必要的账本表");
        var book=new Ledger();
        // Retained foreign keys are needed to verify soft-deleted transactions only.
        var retired=new List<Guid>();
        using(var cmd=Command(db,tx,"SELECT id,name,opening_day,opening_fen,kind,name_key='retired:'||id AS retired FROM accounts ORDER BY retired,sort_order"))
        using(var r=cmd.ExecuteReader())
            while(r.Read())
            {
                var accountId=Guid.Parse(r.GetString(0));
                var name=r.GetString(1);
                if(r.GetBoolean(5))
                {
                    retired.Add(accountId);
                    name="已删除账户 "+accountId;
                    while(book.Accounts.Any(a=>a.Name.Equals(name,StringComparison.OrdinalIgnoreCase))) name+="_";
                }
                book.Add(new(accountId,name,Parse(r.GetString(2)),r.GetInt64(3),r.GetString(4)),DateOnly.MaxValue);
            }

        var extras=ReadExtras(db,tx);
        using var bills=Command(db,tx,"""
            SELECT t.id,t.kind,t.amount_fen,t.day,t.minute,c.name,t.note,t.created_utc,t.updated_utc,t.version,
             t.deleted,c.kind,e.account_id,e.delta_fen
            FROM transactions t LEFT JOIN categories c ON t.category_id=c.id
            LEFT JOIN entries e ON e.tx_id=t.id ORDER BY t.id,e.delta_fen
            """);
        var seen=new HashSet<Guid>();
        using(var r=bills.ExecuteReader())
        {
            while(r.Read())
            {
                var id=Guid.Parse(r.GetString(0));
                if(!seen.Add(id)) throw new InvalidDataException();
                var kind=Enum.Parse<Kind>(r.GetString(1),true);
                if(kind!=Kind.Transfer && r.GetString(11)!=(kind==Kind.Income?"income":"expense"))
                    throw new InvalidDataException();
                var b=new Bill(id,kind,r.GetInt64(2),Guid.Parse(r.GetString(12)),null,Parse(r.GetString(3)),
                    r.IsDBNull(4)?null:TimeOnly.MinValue.AddMinutes(r.GetInt32(4)),r.IsDBNull(5)?"":r.GetString(5),
                    r.GetString(6),Timestamp(r.GetString(7)),r.GetInt64(9),Timestamp(r.GetString(8)));
                bool deleted=r.GetBoolean(10);
                if(extras.Remove(id,out var info)) b=b with {Tags=info.Tags,AttachmentCount=info.Count};
                if(b.Delta(b.AccountId)!=r.GetInt64(13)) throw new InvalidDataException();
                if(kind==Kind.Transfer)
                {
                    if(!r.Read() || Guid.Parse(r.GetString(0))!=id || r.GetInt64(13)!=b.Fen)
                        throw new InvalidDataException();
                    b=b with { Destination=Guid.Parse(r.GetString(12)) };
                }
                book.Save(b,DateTime.MaxValue);
                if(deleted)
                {
                    trash?.Add(b);
                    book.Delete(id);
                }
            }
        }
        if(Scalar(db,tx,"SELECT count(*) FROM entries")!=Scalar(db,tx,
            "SELECT count(*)+count(CASE WHEN kind='transfer' THEN 1 END) FROM transactions"))
            throw new InvalidDataException();
        if(extras.Count!=0) throw new InvalidDataException("存在未关联账单的标签或附件。");
        foreach(var id in retired) book.DeleteAccount(id);
        return (book,Scalar(db,tx,"SELECT revision FROM ledger_state WHERE id=1"));
    }

    public bool Restore(string source,Func<int,int,bool> confirm,Action<string>? validateKeys=null,string? password=null)
    {
        if(Path.GetFullPath(source).Equals(file,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请选择备份文件。");
        using var candidate=Open(source,SqliteOpenMode.ReadOnly,password);
        using var read=candidate.BeginTransaction(deferred:true);
        var (snapshot,_)=Read(candidate,read);
        var shortcuts=ReadSettings(candidate,read);
        var tools=ReadTools(candidate,read);
        var plans=ReadPlans(candidate,read);
        if(shortcuts!=null) validateKeys?.Invoke(shortcuts);
        if(!confirm(snapshot.Accounts.Count,snapshot.Bills.Count())) return false;
        BackupCore("before-restore",BackupFolder);
        using var db=Open(file,SqliteOpenMode.ReadWrite);
        using var tx=db.BeginTransaction();
        if(Scalar(db,tx,"SELECT revision FROM ledger_state WHERE id=1")!=revision)
            throw new ArgumentException("当前账本已变化，请重新打开后再恢复。");
        // Only copy data into the existing schema. Never execute DDL from a backup.
        string[] tables=["accounts","categories","transactions","entries","receipts","bill_labels","bill_files"];
        EnsureExtras(tx);
        foreach(var table in tables.Reverse()) Execute(tx,"DELETE FROM "+table);
        foreach(var table in tables)
        {
            if(table is "bill_labels" or "bill_files" && !HasTable(candidate,read,table)) continue;
            using var query=Command(candidate,read,"SELECT * FROM "+table);
            using var rows=query.ExecuteReader();
            var parameters=string.Join(",",Enumerable.Range(0,rows.FieldCount).Select(i=>"$"+i));
            using var insert=Command(db,tx,$"INSERT INTO {table} VALUES({parameters})");
            for(int i=0;i<rows.FieldCount;i++) insert.Parameters.AddWithValue("$"+i,DBNull.Value);
            while(rows.Read())
            {
                for(int i=0;i<rows.FieldCount;i++) insert.Parameters[i].Value=rows.GetValue(i);
                insert.ExecuteNonQuery();
            }
        }
        if(shortcuts!=null) PutSettings(tx,shortcuts);
        PutTools(tx,tools);
        PutPlans(tx,plans);
        Execute(tx,"UPDATE ledger_state SET revision=revision+1");
        var (restored,number)=Read(db,tx);
        if(!snapshot.Accounts.SequenceEqual(restored.Accounts) || !snapshot.Bills.SequenceEqual(restored.Bills))
            throw new InvalidDataException();
        tx.Commit();
        FlushVault(db);
        Book=restored;
        revision=number;
        return true;
    }

    private void Write(Action<Ledger,SqliteTransaction> update,Guid? request=null)
    {
        try { Backup(true); }
        catch(Exception ex) when(IsBackupError(ex))
        {
            if(AllowUnprotectedWrite?.Invoke()!=true) throw;
        }
        using var db=Open(file,SqliteOpenMode.ReadWrite);
        using var tx=db.BeginTransaction();
        if(request.HasValue && Scalar(db,tx,"SELECT count(*) FROM receipts WHERE request_id=$0",request.ToString())!=0)
        {
            (Book,revision)=Read(db,tx);
            tx.Commit();
            return;
        }
        using var cas=Command(db,tx,"UPDATE ledger_state SET revision=revision+1 WHERE id=1 AND revision=$0",revision);
        if(cas.ExecuteNonQuery()!=1) throw new ArgumentException("账本已在其他窗口修改，请重新打开后核对。");
        var next=Book.Copy();
        update(next,tx);
        tx.Commit();
        FlushVault(db);
        Book=next;
        revision++;
    }

    public Account[] MissingWallets() =>
        new[]{("微信","微信零钱"),("支付宝","支付宝余额")}
            .Where(pair=>!Book.Accounts.Any(a=>a.Type==pair.Item2 || a.Name==pair.Item1 || a.Name==pair.Item2))
            .Select(pair=>new Account(Guid.NewGuid(),pair.Item1,DateOnly.FromDateTime(time.GetLocalNow().DateTime),0,pair.Item2))
            .ToArray();

    public void AddWallets() => Write((next,tx)=>{
        foreach(var wallet in MissingWallets()) InsertAccount(next,tx,wallet);
    });

    public void Add(Account a) => Write((next,tx)=>InsertAccount(next,tx,a));
    private void InsertAccount(Ledger next,SqliteTransaction tx,Account a)
    {
        next.Add(a,DateOnly.FromDateTime(time.GetLocalNow().DateTime));
        var name=next.Accounts[^1].Name;
        Execute(tx,"INSERT INTO accounts VALUES($0,$1,$2,$3,$4,$5,$6,1)",a.Id.ToString(),name,
            name.ToUpperInvariant(),a.Type,Day(a.Start),a.Opening,next.Accounts.Count);
    }

    public void DeleteAccount(Guid id) => Write((next,tx)=>{
        var managed=ReadPlans(tx.Connection!,tx);
        if(managed.Goals.Any(g=>g.Account==id) || managed.Credit.Any(c=>c.Account==id) ||
            managed.Repayments.Any(p=>p.Account==id))
            throw new ArgumentException("请先在财务页解除该账户的目标或还款计划。");
        next.DeleteAccount(id);
        if(Used(tx.Connection!,tx,id))
            Execute(tx,"UPDATE accounts SET sort_order=0,name_key='retired:'||id,version=version+1 WHERE id=$0",id.ToString());
        else
            Execute(tx,"DELETE FROM accounts WHERE id=$0",id.ToString());
        for(int i=0;i<next.Accounts.Count;i++)
            if(next.Accounts[i].Id!=Book.Accounts[i].Id)
                Execute(tx,"UPDATE accounts SET sort_order=$0 WHERE id=$1",i+1,next.Accounts[i].Id.ToString());
    });

    public TimeProvider Clock=>time;
    public string DataFile => file;
    private static bool Used(SqliteConnection db,SqliteTransaction? tx,Guid id) =>
        Scalar(db,tx,"SELECT EXISTS(SELECT 1 FROM entries WHERE account_id=$0)",id.ToString())!=0;
    public bool HasHistory(Guid id)
    {
        using var db=Open(file,SqliteOpenMode.ReadOnly);
        return Used(db,null,id);
    }
    public void ChangeAccount(Account edited) => Write((next,tx)=>{
        var oldType=next.Accounts.FirstOrDefault(a=>a.Id==edited.Id)?.Type;
        if(oldType!=edited.Type && (Finance.IsManaged(oldType??"") || Finance.IsManaged(edited.Type)))
            throw new ArgumentException("借贷及信用账户不可更改类型。");
        next.ChangeAccount(edited,DateOnly.FromDateTime(time.GetLocalNow().DateTime),Used(tx.Connection!,tx,edited.Id));
        var a=next.Accounts.Single(a=>a.Id==edited.Id);
        Execute(tx,"UPDATE accounts SET name=$0,name_key=$1,kind=$2,opening_day=$3,opening_fen=$4,version=version+1 WHERE id=$5",
            a.Name,a.Name.ToUpperInvariant(),a.Type,Day(a.Start),a.Opening,a.Id.ToString());
    });
    public void Move(Guid id,int direction) => Write((next,tx)=>{
        next.Move(id,direction);
        for(int i=0;i<next.Accounts.Count;i++)
            if(next.Accounts[i].Id!=Book.Accounts[i].Id)
                Execute(tx,"UPDATE accounts SET sort_order=$0,version=version+1 WHERE id=$1",i+1,next.Accounts[i].Id.ToString());
    });

    public void Save(Bill bill,Guid request,long expected=0,bool delete=false) =>
        Write((next,tx)=>SaveCore(next,tx,bill,request,expected,delete),request);

    public Bill[] DeletedBills()
    {
        using var db=Open(file,SqliteOpenMode.ReadOnly);
        using var tx=db.BeginTransaction(deferred:true);
        var trash=new List<Bill>();
        if(Read(db,tx,trash).Item2!=revision) throw new ArgumentException("账本已变化，请重新打开。");
        return trash.OrderByDescending(b=>b.UpdatedUtc).ToArray();
    }

    public void RestoreBill(Guid id,long expected) => Write((next,tx)=>{
        var trash=new List<Bill>();
        Read(tx.Connection!,tx,trash);
        var bill=trash.SingleOrDefault(b=>b.Id==id && b.Version==expected)
            ?? throw new ArgumentException("账单已恢复或版本已变化。");
        var utc=time.GetUtcNow().UtcDateTime;
        next.Save(bill with {Version=expected+1,UpdatedUtc=utc},time.GetLocalNow().DateTime);
        // The original entries remain intact on soft delete, including both transfer legs.
        Execute(tx,"UPDATE transactions SET deleted=0,version=version+1,updated_utc=$0 WHERE id=$1",
            utc.ToString("O"),id.ToString());
        Execute(tx,"INSERT INTO receipts VALUES($0,$1,$2,$3,$4)",Guid.NewGuid().ToString(),
            id.ToString(),expected+1,utc.ToString("O"),"restore");
    });

    public void Recategorize(IEnumerable<Bill> selection,string category) => Write((next,tx)=>{
        if(string.IsNullOrWhiteSpace(category) || category=="余额校准") throw new ArgumentException("请选择日常分类。");
        foreach(var item in selection)
        {
            var bill=next.Find(item.Id);
            if(bill==null || bill.Version!=item.Version || bill.Kind==Kind.Transfer || bill.IsAdjustment)
                throw new ArgumentException("仅可修改当前有效的日常收支和退款。");
            if(bill.Category!=category) SaveCore(next,tx,bill with {Category=category},Guid.NewGuid(),item.Version);
        }
    });

    private void SaveCore(Ledger next,SqliteTransaction tx,Bill bill,Guid request,long expected=0,bool delete=false,bool updateExtras=false)
    {
        var utc=time.GetUtcNow().UtcDateTime;
        var id=bill.Id.ToString();
        var old=next.Find(bill.Id);
        if(!updateExtras) bill=bill with {Tags=old?.Tags??"",AttachmentCount=old?.AttachmentCount??0};
        if((old?.Version??0)!=expected || (delete && old==null)) throw new ArgumentException("账单版本已变化。");
        var b=bill with { Version=expected+1,CreatedUtc=old?.CreatedUtc??utc,UpdatedUtc=utc };
        if(delete) next.Delete(bill.Id);
        else next.Save(b,time.GetLocalNow().DateTime);
        if(old!=null)
        {
            using var change=Command(tx.Connection!,tx,"""
                UPDATE transactions SET version=version+1,updated_utc=$0,deleted=$1
                WHERE id=$2 AND version=$3 AND deleted=0
                """,utc.ToString("O"),delete,id,expected);
            if(change.ExecuteNonQuery()!=1) throw new ArgumentException("请刷新账单。");
        }
        if(!delete)
        {
            var kind=b.Kind.ToString().ToLowerInvariant();
            object? category=null;
            if(b.Kind!=Kind.Transfer)
            {
                if(b.IsAdjustment)
                    Execute(tx,"INSERT OR IGNORE INTO categories VALUES($0,$1,$2)","adjust-"+kind,b.Category,kind);
                using var lookup=Command(tx.Connection!,tx,"SELECT id FROM categories WHERE name=$0 AND kind=$1",
                    b.Category,b.Kind==Kind.Income?"income":"expense");
                category=lookup.ExecuteScalar()??throw new ArgumentException("分类与交易类型不匹配。");
            }
            if(old!=null) Execute(tx,"DELETE FROM entries WHERE tx_id=$0",id);
            Execute(tx,old==null?
                "INSERT INTO transactions VALUES($0,$1,$2,$3,$4,$5,$6,$7,$7,1,0)":
                "UPDATE transactions SET kind=$1,amount_fen=$2,day=$3,minute=$4,category_id=$5,note=$6,updated_utc=$7 WHERE id=$0",
                id,kind,b.Fen,Day(b.Day),b.Time?.Ticks/TimeSpan.TicksPerMinute,category,b.Note,utc.ToString("O"));
            void Post(Guid account) => Execute(tx,"INSERT INTO entries VALUES($0,$1,$2)",id,account.ToString(),b.Delta(account));
            Post(b.AccountId);
            if(b.Destination is Guid to) Post(to);
        }
        Execute(tx,"INSERT INTO receipts VALUES($0,$1,$2,$3,$4)",request.ToString(),id,b.Version,
            utc.ToString("O"),delete?"delete":old==null?"create":"edit");
    }
}
