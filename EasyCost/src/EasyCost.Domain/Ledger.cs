using System.Globalization;
using System.Text.RegularExpressions;

namespace EasyCost.Domain;

public enum Kind { Expense, Income, Transfer, Refund }
public record Account(Guid Id, string Name, DateOnly Start, long Opening, string Type = "其他");
public record Bill(Guid Id, Kind Kind, long Fen, Guid AccountId, Guid? Destination,
    DateOnly Day, TimeOnly? Time, string Category, string Note, DateTime CreatedUtc,
    long Version = 1, DateTime UpdatedUtc = default)
{
    public bool IsAdjustment=>Category=="余额校准";
    public string Tags {get; init;}="";
    public int AttachmentCount {get; init;}
    public IEnumerable<string> TagNames=>Tags.Split(' ',StringSplitOptions.RemoveEmptyEntries);
    public static string NormalizeTags(string raw)
    {
        var names=raw.Normalize().Split([' ', '\t','\r','\n',',','，','、','#','＃',';','；'],
            StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(names.Length>10 || names.Any(n=>n.Length>24 || n.Any(char.IsControl)))
            throw new ArgumentException("每笔最多 10 个标签，每个标签最多 24 个字符。");
        return string.Join(" ",names);
    }
    public long Delta(Guid account) => account == AccountId
        ? Kind is Kind.Expense or Kind.Transfer ? -Fen : Fen
        : Destination == account ? Fen : 0;
}

public class Ledger
{
    private readonly Dictionary<Guid, Bill> bills;
    private IReadOnlyList<Bill>? ordered;
    public Ledger() : this(new Dictionary<Guid,Bill>()) { }
    private Ledger(Dictionary<Guid,Bill> items) => bills=items;
    public Bill? Find(Guid id) => bills.GetValueOrDefault(id);
    private readonly List<Account> accounts = new();
    public Ledger Copy()
    {
        var copy = new Ledger(new Dictionary<Guid,Bill>(bills)) { ordered=ordered };
        copy.accounts.AddRange(accounts);
        return copy;
    }
    public IReadOnlyList<Account> Accounts => accounts.AsReadOnly();
    public IReadOnlyList<Bill> Bills => ordered ??= bills.Values.OrderByDescending(b => b.Day)
        .ThenByDescending(b => b.Time).ThenByDescending(b => b.CreatedUtc)
        .ThenByDescending(b=>b.Id).ToList().AsReadOnly();

    public static long ParseFen(string text, bool allowZero = false)
    {
        text = text.Trim();
        if (!Regex.IsMatch(text, @"^[0-9]+(\.[0-9]{1,2})?$") ||
            !decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var yuan)
            || yuan > long.MaxValue / 100m || (!allowZero && yuan == 0))
            throw new ArgumentException("请检查金额。最多两位小数，交易金额须大于零。");
        return (long)(yuan * 100);
    }

    public void Add(Account account, DateOnly today)
    {
        string name = account.Name.Trim().Normalize();
        if (name.Length == 0 || accounts.Any(a => a.Id == account.Id ||
            string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("请输入不重复的账户名称。");
        if (account.Opening < 0 || account.Start > today)
            throw new ArgumentException("请检查期初余额及日期。");
        accounts.Add(account with { Name = name });
    }

    public void ChangeAccount(Account account, DateOnly today, bool hasHistory)
    {
        int index=accounts.FindIndex(a=>a.Id==account.Id);
        if(index<0) throw new ArgumentException("账户不存在。");
        var old=accounts[index];
        if((hasHistory || bills.Values.Any(b=>b.Delta(old.Id)!=0)) &&
            (account.Opening!=old.Opening || account.Start>old.Start))
            throw new ArgumentException("已有流水，只能提前期初日期，不能更改期初余额。");
        var check=new Ledger();
        check.accounts.AddRange(accounts.Where(a=>a.Id!=account.Id));
        check.Add(account,today);
        accounts[index]=check.accounts[^1];
    }

    public void DeleteAccount(Guid id)
    {
        int index=accounts.FindIndex(a=>a.Id==id);
        if(index<0) throw new ArgumentException("账户不存在。");
        if(bills.Values.Any(b=>b.AccountId==id || b.Destination==id))
            throw new ArgumentException("该账户仍有关联流水。请先核对并处理相关账单和转账。");
        accounts.RemoveAt(index);
    }

    public void Move(Guid id,int direction)
    {
        int i=accounts.FindIndex(a=>a.Id==id);
        int j=i+direction;
        if(i<0 || direction is not (-1 or 1) || j<0 || j>=accounts.Count)
            throw new ArgumentException("无法继续移动。");
        (accounts[i],accounts[j])=(accounts[j],accounts[i]);
    }

    public IEnumerable<Bill> Query(DateOnly? start=null, DateOnly? end=null, Guid? account=null,
        Kind? kind=null, string? category=null,string? note=null,string? tag=null)
    {
        if(start>end) throw new ArgumentException("开始日期不能晚于结束日期。");
        return Bills.Where(b=> !(b.Day<start || b.Day>end) &&
            (!account.HasValue || b.Delta(account.Value)!=0) &&
            (kind==null || b.Kind==kind) && (category==null || b.Category==category) &&
            (string.IsNullOrEmpty(tag) || b.TagNames.Contains(tag,StringComparer.OrdinalIgnoreCase)) &&
            (string.IsNullOrWhiteSpace(note) || b.Note.Contains(note.Trim(),StringComparison.OrdinalIgnoreCase)));
    }

    public void Save(Bill bill, DateTime now)
    {
        if (bill.Kind == Kind.Transfer ? bill.Category != "" : string.IsNullOrWhiteSpace(bill.Category))
            throw new ArgumentException("请检查分类。");
        if (!Enum.IsDefined(bill.Kind) || bill.Fen <= 0 ||
            (bill.Kind == Kind.Transfer) != bill.Destination.HasValue ||
            bill.Destination == bill.AccountId)
            throw new ArgumentException("请检查金额和账户，转账需选择两个不同账户。");
        if (bill.Day.ToDateTime(bill.Time ?? TimeOnly.MinValue) > now)
            throw new ArgumentException("交易时间不能晚于现在。");
        foreach (var id in new Guid?[] { bill.AccountId, bill.Destination }.OfType<Guid>())
        {
            var account = accounts.Find(a => a.Id == id) ?? throw new ArgumentException("请选择账户。");
            if (bill.Day < account.Start)
                throw new ArgumentException($"{account.Name} 最早可记到 {account.Start:yyyy-MM-dd}。");
        }
        if (bills.TryGetValue(bill.Id, out var old))
            bill = bill with { CreatedUtc = old.CreatedUtc };
        bills[bill.Id] = bill;
        ordered=null;
    }

    public bool Delete(Guid id)
    {
        if(!bills.Remove(id)) return false;
        ordered=null;
        return true;
    }
    public DateOnly? FirstNegative(Account account,DateOnly from)
    {
        decimal balance=account.Opening;
        foreach(var b in bills.Values)
            if(b.Day<from) balance+=b.Delta(account.Id);
        var days=bills.Values.Where(b=>b.Delta(account.Id)!=0 && b.Day>=from)
            .OrderBy(b=>b.Day).ThenBy(b=>b.Time??TimeOnly.MaxValue).ThenBy(b=>b.CreatedUtc).ThenBy(b=>b.Id)
            .GroupBy(b=>b.Day);
        foreach(var day in days)
        {
            foreach(var item in day)
            {
                balance+=item.Delta(account.Id);
                if(day.Key>=from && item.Time.HasValue && balance<0) return day.Key;
            }
            if(day.Key>=from && balance<0) return day.Key;
        }
        return null;
    }
    public decimal Balance(Account account) => account.Opening + bills.Values.Sum(b => (decimal)b.Delta(account.Id));

    public decimal BalanceAt(Account account,DateOnly through) =>
        account.Opening+bills.Values.Where(b=>b.Day<=through).Sum(b=>(decimal)b.Delta(account.Id));

    public (decimal Expense,decimal Refund,decimal Transfers) Breakdown(DateOnly month)
    {
        decimal expense=0,refund=0,transfers=0;
        foreach(var bill in bills.Values)
        {
            if(bill.IsAdjustment || bill.Day.Year!=month.Year || bill.Day.Month!=month.Month) continue;
            switch(bill.Kind)
            {
                case Kind.Expense: expense+=bill.Fen;break;
                case Kind.Refund: refund+=bill.Fen;break;
                case Kind.Transfer: transfers+=bill.Fen;break;
            }
        }
        return (expense,refund,transfers);
    }

    public (decimal Income, decimal NetExpense) Summary(DateOnly month)
    {
        var rows = bills.Values.Where(b => !b.IsAdjustment && b.Day.Year == month.Year && b.Day.Month == month.Month);
        return (rows.Where(b => b.Kind == Kind.Income).Sum(b => (decimal)b.Fen),
            rows.Sum(b => b.Kind switch { Kind.Expense => (decimal)b.Fen, Kind.Refund => -b.Fen, _ => 0m }));
    }
}
