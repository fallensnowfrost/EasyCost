using EasyCost.Domain;
using EasyCost.Infrastructure;
using Microsoft.Data.Sqlite;
using System.Security.Cryptography;

// Compiled twice, once against the pinned previous release and once against the candidate.
if(args.Length!=2 || args[0] is not ("seed" or "verify")) throw new ArgumentException("seed|verify <fixture-directory>");
string root=Path.GetFullPath(args[1]);
Directory.CreateDirectory(root);
var start=new DateOnly(2024,1,1);
var cash=new Account(Guid.Parse("6c24d4c8-996b-4bed-ace4-b3ba39411df1"),"测试现金",start,30000,"现金");
var bank=new Account(Guid.Parse("73182f6f-f142-48f7-98a2-53afa09dd128"),"测试银行卡",start,70000,"银行卡");
var bill=new Bill(Guid.Parse("53785a99-1dfa-459c-b422-a7d4e25481df"),Kind.Expense,1234,cash.Id,null,start,null,"餐饮","迁移样本",default);
var file=new BillFile("样本.pdf","%PDF-1.4\n%%EOF"u8.ToArray());
var goal=new SavingsGoal(bank.Id,"迁移目标",90000,start.AddYears(2));
var request=Guid.Parse("c41f1ec7-7a71-40f5-9cdc-bcc69dea4386");
string Digest(string name)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(name)));
void Require(bool ok,string label)
{
    if(!ok) throw new Exception(label);
    Console.WriteLine($"PASS {label}");
}

foreach(string mode in new[]{"plain","encrypted"})
{
    var path=Path.Combine(root,mode,"Data","ledger.db");
    string? password=mode=="plain"?null:"EasyCost-fixture-only";
    var snapshot=Path.Combine(root,mode+"-before.db");
    if(args[0]=="seed")
    {
        if(File.Exists(path)) throw new IOException("Refusing to replace existing fixture.");
        var old=new LedgerStore(path);
        old.Add(cash);
        old.Add(bank);
        old.SaveWithFiles(bill,request,0,"出差 报销",[file]);
        old.Save(new(Guid.NewGuid(),Kind.Transfer,2000,cash.Id,bank.Id,start,null,"","跨账户",default),Guid.NewGuid());
        var deleted=bill with {Id=Guid.NewGuid(),Note="已删除样本"};
        old.Save(deleted,Guid.NewGuid());
        old.Save(deleted,Guid.NewGuid(),1,true);
        old.SavePlans(new([],[]){Goals=[goal]});
        if(password!=null) old.Protect(password);
        File.Copy(old.Backup(),snapshot);
        continue;
    }
    var before=Digest(path);
    var store=new LedgerStore(path,password:password);
    Require(before==Digest(path) && store.Protected==(password!=null),mode+" 无损打开旧账本");
    void Check(LedgerStore db)
    {
        Require(db.Book.Bills.Count==2 && db.Book.Balance(cash)==26766 && db.Book.Balance(bank)==72000 &&
            db.Book.Summary(start)==(0,1234),mode+" 双边转账、余额和净支出");
        var b=db.Book.Find(bill.Id)!;
        Require(b.Tags=="出差 报销" && db.FilesFor(b).Single().Data.SequenceEqual(file.Data) &&
            db.DeletedBills().Single().Note=="已删除样本" && db.LoadPlans().Goals.Single()==goal,mode+" 标签、凭证、回收站、储蓄目标");
    }
    Check(store);
    store.Save(bill,request);
    Check(store);
    var saved=store.Book.Find(bill.Id)!;
    store.SaveWithFiles(saved with {Fen=4321},Guid.NewGuid(),saved.Version,"复查",[file]);
    var updated=new LedgerStore(path,password:password);
    Require(updated.Book.Find(bill.Id) is {Version:2,Fen:4321,Tags:"复查"} && updated.Book.Balance(cash)==23679,mode+" 升级后写入和重开");
    var current=updated.Backup();
    Require(updated.Restore(snapshot,(_,_)=>true,password:password),mode+" 恢复旧版快照");
    Check(new LedgerStore(path,password:password));
    Require(updated.Restore(current,(_,_)=>true,password:password) &&
        new LedgerStore(path,password:password).Book.Find(bill.Id)?.Fen==4321,mode+" 恢复新版快照");
}
if(args[0]=="verify")
{
    var future=Path.Combine(root,"future.db");
    File.Copy(Path.Combine(root,"plain-before.db"),future);
    using(var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=future,Pooling=false}.ToString()))
    {
        db.Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="PRAGMA user_version=999";
        cmd.ExecuteNonQuery();
    }
    string hash=Digest(future);
    try { _=new LedgerStore(future);throw new Exception("接受了未知数据库版本"); }
    catch(InvalidDataException){Require(hash==Digest(future),"拒绝未来版本且保持原文件不变");}
}
