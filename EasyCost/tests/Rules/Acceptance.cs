using EasyCost.Domain;
using EasyCost.Infrastructure;
using Microsoft.Data.Sqlite;

static class Acceptance
{
    sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()=>new(2026,12,14,4,0,0,TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone=>TimeZoneInfo.CreateCustomTimeZone("UTC+8",TimeSpan.FromHours(8),"UTC+8","UTC+8");
    }
    public static void Run()
    {
        var clock=new Clock();
        var start=new DateOnly(2025,1,1);
        var day=new DateOnly(2026,12,10);
        var nov=new DateOnly(2026,11,30);
        var bank=new Account(Guid.NewGuid(),"银行卡",start,500000);
        var wx=new Account(Guid.NewGuid(),"微信",start,50000);
        var ali=new Account(Guid.NewGuid(),"支付宝",start,50000);
        var root=Path.Combine(Path.GetTempPath(),"EC-PRD-"+Guid.NewGuid());
        LedgerStore Fresh(int n)
        {
            var db=new LedgerStore(Path.Combine(root,n.ToString(),"Data","ledger.db"),clock);
            if(n!=4) db.Add(bank);
            db.Add(n==4?wx with {Opening=100000}:wx);
            db.Add(n==4?ali with {Opening=100000}:ali);
            return db;
        }
        Bill Pay(Account a,long fen)=>new(Guid.NewGuid(),Kind.Expense,fen,a.Id,null,day,null,"餐饮","",default);
        Bill Transfer(long fen)=>Pay(bank,fen) with {Kind=Kind.Transfer,Destination=wx.Id,Category=""};
        void Check(int n,bool ok)
        {
            if(!ok) throw new Exception($"PRD {n:00} 未通过");
            Console.WriteLine($"PASS PRD {n:00}");
        }
        var db=Fresh(1);
        db.Save(Transfer(100000),Guid.NewGuid());
        var b=db.Book;
        Check(1,b.Balance(bank)==400000 && b.Balance(wx)==150000 && b.Balance(ali)==50000 &&
            b.Accounts.Sum(b.Balance)==600000 && b.Summary(day)==(0,0) && b.Breakdown(day).Transfers==100000);
        db=Fresh(2);
        db.Save(Pay(bank,2500) with {Note="微信扫码，银行卡扣款"},Guid.NewGuid());
        Check(2,db.Book.Balance(bank)==497500 && db.Book.Balance(wx)==50000 && db.Book.Summary(day)==(0,2500));
        db=Fresh(3);
        db.Save(Pay(wx,5000),Guid.NewGuid());
        b=db.Book;
        Check(3,b.BalanceAt(wx,day.AddDays(-1))==50000 && b.BalanceAt(wx,day)==45000 &&
            b.BalanceAt(wx,day.AddDays(1))==45000 && b.Bills.Single().Day==day &&
            b.Bills.Single().CreatedUtc==clock.GetUtcNow().UtcDateTime);
        db=Fresh(4);
        db.Save(Pay(wx,10000) with {Day=day.AddDays(-9)},Guid.NewGuid());
        var old=db.Book.Bills.Single();
        db.Save(old with {AccountId=ali.Id,Fen=15000,Day=nov},Guid.NewGuid(),1);
        b=new LedgerStore(db.DataFile).Book;
        Check(4,b.Balance(b.Accounts[0])==100000 && b.Balance(b.Accounts[1])==85000 && b.Accounts.Sum(b.Balance)==185000 &&
            b.Summary(nov)==(0,15000) && b.Summary(day)==(0,0) &&
            b.Bills.Single().Id==old.Id && b.Bills.Single().CreatedUtc==old.CreatedUtc);
        db=Fresh(5);
        var t=Transfer(100000);
        db.Save(t,Guid.NewGuid());
        db.Save(t with {Fen=60000,Destination=ali.Id},Guid.NewGuid(),1);
        b=db.Book;
        Check(5,b.Balance(bank)==440000 && b.Balance(wx)==50000 && b.Balance(ali)==110000 &&
            b.Accounts.Sum(b.Balance)==600000 && b.Breakdown(day).Transfers==60000);
        db=Fresh(6);
        t=Transfer(30000);
        db.Save(t,Guid.NewGuid());
        var before=db.Book;
        db.Save(t,Guid.NewGuid(),1,true);
        b=db.Book;
        Check(6,b.Balance(bank)-before.Balance(bank)==30000 && b.Balance(wx)-before.Balance(wx)==-30000 &&
            b.Breakdown(day).Transfers-before.Breakdown(day).Transfers==-30000);
        db=Fresh(7);
        t=Pay(wx,8000);
        db.Save(t,Guid.NewGuid());
        before=db.Book;
        db.Save(t with {Kind=Kind.Income,Category="工资"},Guid.NewGuid(),1);
        Check(7,db.Book.Balance(wx)-before.Balance(wx)==16000 && db.Book.Summary(day)==(8000,0));
        db=Fresh(8);
        db.Save(Pay(wx,10000) with {Day=nov},Guid.NewGuid());
        db.Save(Pay(wx,3000) with {Kind=Kind.Refund},Guid.NewGuid());
        Check(8,db.Book.Summary(nov)==(0,10000) && db.Book.Summary(day)==(0,-3000));
        db=Fresh(9);
        int rejected=0;
        foreach(var value in new[]{"0","1.234"})
            try {Ledger.ParseFen(value);} catch(ArgumentException){rejected++;}
        foreach(var invalid in new[]{Transfer(100) with {Destination=bank.Id},Pay(bank,100) with {Day=day.AddDays(5)},
            Pay(bank,100) with {Day=start.AddDays(-1)}})
            try {db.Save(invalid,Guid.NewGuid());} catch(ArgumentException){rejected++;}
        Check(9,rejected==5 && !db.Book.Bills.Any());
        db=Fresh(10);
        var request=Guid.NewGuid();
        t=Transfer(100000);
        db.Save(t,request);
        db.Save(t,request);
        Check(10,db.Book.Bills.Count==1 && db.Book.Balance(bank)==400000);
        db=Fresh(12);
        var backup=db.Backup();
        db.Save(Pay(wx,123),Guid.NewGuid());
        db.Restore(backup,(_,_)=>true);
        var snapshot=db.LastBackup!;
        Check(12,db.Book.Bills.Count==0 && db.Restore(snapshot,(_,_)=>true) && db.Book.Bills.Single().Fen==123);
        db=Fresh(13);
        db.Save(Pay(bank,123),Guid.NewGuid());
        var broken=Path.Combine(root,"bad.db");
        File.WriteAllText(broken,"bad");
        try {db.Restore(broken,(_,_)=>true);throw new Exception("损坏备份未阻止");}
        catch(SqliteException){Check(13,new LedgerStore(db.DataFile).Book.Bills.Single().Fen==123);}
        db=Fresh(14);
        foreach(string amount in new[]{"0.10","0.20"}) db.Save(Pay(bank,Ledger.ParseFen(amount)),Guid.NewGuid());
        b=new LedgerStore(db.DataFile).Book;
        Check(14,b.Summary(day)==(0,30) && b.Balance(bank)==499970 && b.Balance(bank)==db.Book.Balance(bank));
    }
}
