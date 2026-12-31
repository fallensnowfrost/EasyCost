using EasyCost.Domain;
using EasyCost.Infrastructure;

static class FinanceChecks
{
    public static void Run(Action<bool,string> check,Action<Action,string> reject)
    {
        var root=Path.Combine(Path.GetTempPath(),"EasyCost-finance-"+Guid.NewGuid());
        var path=Path.Combine(root,"Data","ledger.db");
        var store=new LedgerStore(path);
        var day=new DateOnly(2024,1,1);
        var due=new DateOnly(2024,1,31);
        Account New(string type)=>new(Guid.NewGuid(),type,day,0,type);
        var cash=New("现金") with {Opening=100000};
        var card=New("信用卡");
        var loan=New("借入");
        var lent=New("借出");
        var plan=New("分期");
        store.Add(cash);
        void Open(Account a,long fen)=>store.OpenFinance(a,fen,50000,31,cash.Id,3,due,"购物");
        Open(card,2000);
        Open(loan,30000);
        Open(lent,10000);
        var totals=Finance.Totals(Finance.Balances(store.Book,day).Values);
        check(totals==new Position(130000,32000) && totals.Net==98000 && store.Book.Summary(day)==(0,0),
            "信用期初、借入借出本金不计收支");
        store.Save(new(Guid.NewGuid(),Kind.Expense,1234,card.Id,null,day,null,"餐饮","",default),Guid.NewGuid());
        var request=Guid.NewGuid();
        store.PayPrincipal(card.Id,cash.Id,1234,day,request);
        store.PayPrincipal(card.Id,cash.Id,1234,day,request);
        check(store.Book.Balance(card)==-2000 && store.Book.Summary(day)==(0,1234),"刷卡只计一次支出，还款防重");
        store.PayPrincipal(loan.Id,cash.Id,10000,day,Guid.NewGuid());
        store.PayPrincipal(lent.Id,cash.Id,4000,day,Guid.NewGuid());
        check(store.Book.Balance(loan)==-20000 && store.Book.Balance(lent)==6000 &&
            store.Book.Balance(cash)==112766,"归还及收回部分本金");
        reject(()=>store.PayPrincipal(lent.Id,cash.Id,6001,day,Guid.NewGuid()),"拒绝超额收回");
        reject(()=>Open(plan,2),"拒绝每期不足一分的分期");
        check(store.Book.Accounts.Count==4 && store.LoadPlans().Repayments.Length==2,"无效计划原子回滚");
        Open(plan,10001);
        var p=store.LoadPlans().Repayments.Single(x=>x.Account==plan.Id);
        var dates=p.Schedule(10001).ToArray();
        check(dates.Select(x=>x.Principal).SequenceEqual(new long[]{3334,3334,3333}) &&
            dates[1].Due==new DateOnly(2024,2,29) && dates[2].Due.Day==31,"分期尾差和跨月月底");
        store.PayPrincipal(plan.Id,cash.Id,4000,day,Guid.NewGuid());
        check(p.Schedule(store.Book.Balance(plan)).Select(x=>x.Unpaid).SequenceEqual(new decimal[]{0,2668,3333}),
            "提前还款抵扣后续本金");
        var annual=Statistics.Calculate(store.Book.Bills,day,day.AddYears(1),Interval.Month);
        check(annual.Net==11235 && annual.Income==0 && annual.Trend.Length==12 &&
            Finance.Totals(Finance.Balances(store.Book,day).Values).Net==86765,"年度结余和净资产独立核对");
        var goal=new SavingsGoal(cash.Id,"旅行",150000,day.AddYears(1));
        store.SavePlans(store.LoadPlans() with {Goals=[goal]});
        reject(()=>store.SavePlans(store.LoadPlans() with {Goals=[goal,goal]}),"拒绝储蓄账户重复绑定");
        var backup=store.Backup();
        store.SavePlans(new([],[]));
        store.Restore(backup,(_,_)=>true);
        var reopened=new LedgerStore(path);
        var data=reopened.LoadPlans();
        check(data.Goals.Single()==goal && data.Credit.Single().Account==card.Id &&
            data.Repayments.Contains(p) && reopened.Book.Balance(plan)==-6001,"财务计划备份恢复、重开");
        var payment=reopened.Book.Bills.Single(b=>b.Destination==plan.Id);
        reopened.Save(payment,Guid.NewGuid(),payment.Version,true);
        check(p.Schedule(reopened.Book.Balance(plan)).Sum(x=>x.Unpaid)==10001,"删除还款后分期进度回退");
        check(Finance.Reminder(31,new DateOnly(2025,2,1)).Day==28,"短月信用提醒");
    }
}
