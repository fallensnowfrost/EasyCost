namespace EasyCost.Domain;

public enum Interval { Day, Month, Year }
public record PeriodTotal(DateOnly From,DateOnly To,decimal Income,decimal Net);
public record CategoryTotal(string Name,decimal Expense);
public record Statistics(PeriodTotal[] Trend,CategoryTotal[] Categories,decimal Refund,int Count)
{
    public decimal Income=>Trend.Sum(t=>t.Income);
    public decimal Net=>Trend.Sum(t=>t.Net);
    public decimal Gross=>Net+Refund;
    public decimal Surplus=>Income-Net;
    public decimal? SavingsRate=>Income==0?null:Surplus/Income;

    public Statistics? Previous(IEnumerable<Bill> bills,Interval interval)
    {
        int months=interval switch {Interval.Day=>1,Interval.Month=>12,_=>60};
        var from=Trend[0].From;
        if((from.Year-1)*12+from.Month<=months) return null;
        var through=Trend[^1].To;
        var priorEnd=through.AddMonths(-months);
        // Complete periods include the entire preceding period, even for February.
        if(through.AddDays(1)==from.AddMonths(months)) priorEnd=from.AddDays(-1);
        return Calculate(bills,priorEnd,priorEnd,interval);
    }

    public decimal[] Balances(IEnumerable<Account> accounts,IEnumerable<Bill> bills,Guid? account)
    {
        var events=new SortedDictionary<DateOnly,decimal>();
        void Add(DateOnly day,decimal value)
        {
            if(day<=Trend[^1].To && value!=0) events[day]=events.GetValueOrDefault(day)+value;
        }
        foreach(var a in accounts)
            if(account==null || account==a.Id) Add(a.Start,a.Opening);
        foreach(var b in bills)
            Add(b.Day,account is Guid id?b.Delta(id):b.Kind==Kind.Transfer?0:b.Delta(b.AccountId));
        using var changes=events.GetEnumerator();
        bool more=changes.MoveNext();
        decimal balance=0;
        var amounts=new decimal[Trend.Length];
        for(int i=0;i<Trend.Length;i++)
        {
            while(more && changes.Current.Key<=Trend[i].To)
            {
                balance+=changes.Current.Value;
                more=changes.MoveNext();
            }
            amounts[i]=balance;
        }
        return amounts;
    }

    // Anchor is any day in the last month or year shown.
    public static Statistics Calculate(IEnumerable<Bill> bills,DateOnly anchor,DateOnly today,Interval interval)
    {
        if(anchor>today) anchor=today;
        var first=interval switch {
            Interval.Day=>new DateOnly(anchor.Year,anchor.Month,1),
            Interval.Month=>new DateOnly(anchor.Year,1,1),
            _=>new DateOnly(Math.Max(1,anchor.Year-4),1,1)
        };
        int Index(DateOnly day)=>interval switch {
            Interval.Day=>day.Day-1, Interval.Month=>day.Month-1, _=>day.Year-first.Year
        };
        var buckets=new List<PeriodTotal>();
        for(var from=first;from<=today && from.Year<=anchor.Year && (interval!=Interval.Day || from.Month==anchor.Month);)
        {
            var next=interval switch {
                Interval.Day=>from.AddDays(1), Interval.Month=>from.AddMonths(1), _=>from.AddYears(1)
            };
            buckets.Add(new(from,next>today?today:next.AddDays(-1),0,0));
            from=next;
        }
        var trend=buckets.ToArray();
        var categories=new Dictionary<string,decimal>();
        decimal refund=0;
        int count=0;
        foreach(var bill in bills)
        {
            if(bill.IsAdjustment || bill.Kind==Kind.Transfer || bill.Day<first || bill.Day>trend[^1].To) continue;
            var i=Index(bill.Day);
            var bucket=trend[i];
            count++;
            if(bill.Kind==Kind.Income) trend[i]=bucket with {Income=bucket.Income+bill.Fen};
            else
            {
                bool returned=bill.Kind==Kind.Refund;
                trend[i]=bucket with {Net=bucket.Net+(returned?-bill.Fen:bill.Fen)};
                if(returned) refund+=bill.Fen;
                else categories[bill.Category]=categories.GetValueOrDefault(bill.Category)+bill.Fen;
            }
        }
        return new(trend,categories.Select(c=>new CategoryTotal(c.Key,c.Value))
            .OrderByDescending(c=>c.Expense).ThenBy(c=>c.Name,StringComparer.Ordinal).ToArray(),refund,count);
    }
}
