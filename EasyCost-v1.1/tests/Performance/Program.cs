using EasyCost.Domain;
using EasyCost.Infrastructure;
using Microsoft.Data.Sqlite;
using System.Diagnostics;

static class Program
{
[STAThread]
static void Main(string[] args)
{
if(args.Contains("--sync"))
{
    var clock=new EasyCost.Desktop.RegionClock();
    bool synced=clock.Sync().GetAwaiter().GetResult();
    Console.WriteLine($"Sync={synced}, UTC={clock.GetUtcNow():O}, system={DateTimeOffset.UtcNow:O}");
    Environment.ExitCode=synced?0:1;
    return;
}
if(args.Contains("--wallet-ui")) { DpiChecks.WalletUi();return; }
if(args.Contains("--dpi")) { DpiChecks.Run();return; }
if(args.Contains("--shortcuts")) { ShortcutChecks.Run();return; }
var path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"EasyCostBench-"+Guid.NewGuid(),"Data","ledger.db");
_ = new LedgerStore(path);
var bank=new Account(Guid.Parse("11111111-1111-1111-1111-111111111111"),"银行卡",new(2020,1,1),100000000);
var cash=bank with { Id=Guid.Parse("22222222-2222-2222-2222-222222222222"),Name="现金",Opening=0 };
using(var db=new SqliteConnection(new SqliteConnectionStringBuilder {DataSource=path,Pooling=false,ForeignKeys=true}.ToString()))
{
    db.Open();
    using var tx=db.BeginTransaction();
    using var sql=db.CreateCommand();
    sql.Transaction=tx;
    sql.CommandText="""
        INSERT INTO accounts VALUES($bank,'银行卡','银行卡','其他','2020-01-01',100000000,1,1),
          ($cash,'现金','现金','其他','2020-01-01',0,2,1);
        WITH RECURSIVE seq(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM seq WHERE n<50000)
        INSERT INTO transactions
        SELECT printf('%032x',n),CASE n%5 WHEN 0 THEN 'income' WHEN 1 THEN 'transfer' WHEN 2 THEN 'refund' ELSE 'expense' END,
          100,date('2021-01-01','+'||(n%1000)||' days'),CASE WHEN n%7!=0 THEN n%1440 END,
          CASE n%5 WHEN 0 THEN 'salary' WHEN 1 THEN NULL ELSE 'food' END,
          CASE WHEN n%3=0 THEN '测试午餐' ELSE '其他' END,
          $utc,$utc,1,0 FROM seq;
        INSERT INTO entries SELECT id,$bank,CASE WHEN kind IN ('expense','transfer') THEN -100 ELSE 100 END FROM transactions;
        INSERT INTO entries SELECT id,$cash,100 FROM transactions WHERE kind='transfer';
        INSERT INTO receipts SELECT id,id,1,created_utc,'create' FROM transactions;
        """;
    sql.Parameters.AddWithValue("$bank",bank.Id.ToString());
    sql.Parameters.AddWithValue("$cash",cash.Id.ToString());
    sql.Parameters.AddWithValue("$utc",DateTime.UtcNow.ToString("O"));
    sql.ExecuteNonQuery();
    tx.Commit();
}
void Verify(bool ok) { if(!ok) throw new Exception("性能样本核算失败"); }
var timer=Stopwatch.StartNew();
var store=new LedgerStore(path);
Console.WriteLine($"打开并校验 {timer.Elapsed.TotalMilliseconds:F1} ms");
Verify(store.Book.Balance(bank)==99000000 && store.Book.Balance(cash)==1000000);
var start=new DateOnly(2021,1,1);
var expected=Enumerable.Range(1,50000).Count(n=>n%1000<=89 && n%5>=3 && n%3==0);
void Measure(string label,int count,Action run)
{
    var samples=new List<double>();
    for(int i=0;i<count;i++)
    {
        timer.Restart();
        run();
        samples.Add(timer.Elapsed.TotalMilliseconds);
    }
    samples.Sort();
    Console.WriteLine($"{label} ×{count} 中位 {samples[count/2]:F1} ms 最大 {samples[^1]:F1} ms");
    if(samples[^1]>=1000) Environment.ExitCode=1;
}
Measure("枚举全部",7,()=>Verify(store.Book.Query().ToArray().Length==50000));
Measure("组合筛选",11,()=>Verify(store.Book.Query(start,start.AddDays(89),bank.Id,Kind.Expense,"餐饮","午餐").ToArray().Length==expected));
void Save()
{
    var bill=new Bill(Guid.NewGuid(),Kind.Expense,15,bank.Id,null,DateOnly.FromDateTime(DateTime.Today),null,"餐饮","",DateTime.UtcNow);
    var next=store.Book.Copy();
    next.Save(bill,DateTime.Now);
    Verify(next.FirstNegative(bank,bill.Day)==null);
    Verify(next.Balance(bank)==store.Book.Balance(bank)-15);
    store.Save(bill,Guid.NewGuid());
    Verify(store.Book.Query().First().Id==bill.Id);
}
Measure("当日首笔含备份",1,Save);
Measure("常规预览保存并读取首行",11,Save);
var reopened=new LedgerStore(path);
Verify(reopened.Book.Balance(bank)==99000000-12*15 && reopened.Book.Balance(cash)==1000000 && reopened.Book.Bills.Count()==50012);
Console.WriteLine($"PASS 筛选 {expected} 笔，重开 50012 笔，合计 999998.20 元");
DesktopChecks.Run(reopened);
}
}
