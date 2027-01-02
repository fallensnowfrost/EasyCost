namespace EasyCost.Domain;

public record CreditLine(Guid Account,long Limit,int ReminderDay);
public record SavingsGoal(Guid Account,string Name,long Target,DateOnly Deadline);
public record Payment(DateOnly Due,long Principal,decimal Unpaid);
public record RepaymentPlan(Guid Account,long Principal,int Months,DateOnly FirstDue)
{
    // Anchor each payment to the original day so February does not shift March.
    public IEnumerable<Payment> Schedule(decimal balance)
    {
        decimal paid=Math.Clamp(Principal-Math.Abs(balance),0m,Principal);
        for(int i=0;i<Months;i++)
        {
            long amount=Principal/Months+(i<Principal%Months?1:0);
            decimal applied=Math.Min(paid,amount);
            paid-=applied;
            yield return new(FirstDue.AddMonths(i),amount,amount-applied);
        }
    }
}

public record Position(decimal Assets,decimal Liabilities)
{
    public decimal Net=>Assets-Liabilities;
}

public static class Finance
{
    public static bool IsCredit(string type)=>type is "信用卡" or "花呗" or "白条";
    public static bool IsDebt(string type)=>IsCredit(type) || type is "借入" or "分期";
    public static bool IsManaged(string type)=>IsDebt(type) || type=="借出";
    public static decimal Outstanding(Account account,decimal balance)=>
        Math.Max(0m,account.Type=="借出"?balance:-balance);

    public static Dictionary<Guid,decimal> Balances(Ledger book,DateOnly through)
    {
        var values=book.Accounts.Where(a=>a.Start<=through).ToDictionary(a=>a.Id,a=>(decimal)a.Opening);
        foreach(var b in book.Bills)
        {
            if(b.Day>through) continue;
            values[b.AccountId]+=b.Delta(b.AccountId);
            if(b.Destination is Guid id) values[id]+=b.Fen;
        }
        return values;
    }

    public static Position Totals(IEnumerable<decimal> balances)
    {
        decimal assets=0,debts=0;
        foreach(var value in balances)
            if(value<0) debts-=value; else assets+=value;
        return new(assets,debts);
    }

    public static DateOnly Reminder(int day,DateOnly today)
    {
        var month=new DateOnly(today.Year,today.Month,1);
        if(today.Day>day) month=month.AddMonths(1);
        return month.AddDays(Math.Min(day,DateTime.DaysInMonth(month.Year,month.Month))-1);
    }
}
