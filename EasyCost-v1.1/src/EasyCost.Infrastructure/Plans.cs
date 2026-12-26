using EasyCost.Domain;
using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace EasyCost.Infrastructure;

public record Budget(DateOnly Month,string Category,long Fen);
public record StandingOrder(Guid Id,Guid Account,string Name,Kind Kind,long Fen,string Category,DateOnly Start,int Day,bool Automatic)
{
    public DateOnly On(DateOnly month)=>new(month.Year,month.Month,Math.Min(Day,DateTime.DaysInMonth(month.Year,month.Month)));
}
public record Plans(Budget[] Limits,StandingOrder[] Orders);
public sealed partial class LedgerStore
{
    private static Plans ReadPlans(SqliteConnection db,SqliteTransaction? tx)
    {
        if(Scalar(db,tx,"SELECT count(*) FROM sqlite_master WHERE type='table' AND name='settings'")==0) return new([],[]);
        using var cmd=Command(db,tx,"SELECT value_json FROM settings WHERE key='plans'");
        if(cmd.ExecuteScalar() is not string json) return new([],[]);
        var data=JsonSerializer.Deserialize<Plans>(json)??throw new InvalidDataException();
        ValidatePlans(data);
        return data;
    }
    private static void ValidatePlans(Plans data)
    {
        if(data.Limits==null || data.Orders==null ||
           data.Limits.Any(b=>b==null || b.Category==null || b.Month.Day!=1 || b.Fen<=0) ||
           data.Limits.DistinctBy(b=>(b.Month,b.Category)).Count()!=data.Limits.Length ||
           data.Orders.Any(o=>o==null || o.Fen<=0 || o.Day is <1 or >31 || o.Kind is not (Kind.Expense or Kind.Income)
             || string.IsNullOrWhiteSpace(o.Name) || string.IsNullOrWhiteSpace(o.Category) || o.Category=="余额校准") ||
           data.Orders.DistinctBy(o=>o.Id).Count()!=data.Orders.Length) throw new ArgumentException("预算或周期账单格式有误。");
    }
    private static void PutPlans(SqliteTransaction tx,Plans data)
    {
        ValidatePlans(data);
        Execute(tx,"CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY,value_json TEXT NOT NULL)");
        Execute(tx,"INSERT OR REPLACE INTO settings VALUES('plans',$0)",JsonSerializer.Serialize(data));
    }
    public Plans LoadPlans()
    {
        using var db=Open(file,SqliteOpenMode.ReadOnly);
        return ReadPlans(db,null);
    }
    public void SavePlans(Plans data)=>Write((_,tx)=>PutPlans(tx,data));

    public int AddBatch(IEnumerable<Bill> bills,Plans? plans=null)
    {
        int count=0;
        Write((next,tx)=>{
            foreach(var bill in bills)
            {
                if(Scalar(tx.Connection!,tx,"SELECT count(*) FROM transactions WHERE id=$0",bill.Id.ToString())!=0) continue;
                SaveCore(next,tx,bill,Guid.NewGuid());
                count++;
            }
            if(plans!=null) PutPlans(tx,plans);
        });
        return count;
    }

    public Bill[] Due(StandingOrder rule,DateOnly today)
    {
        var due=new List<Bill>();
        if(!Book.Accounts.Any(a=>a.Id==rule.Account)) return [];
        var first=new DateOnly(rule.Start.Year,rule.Start.Month,1);
        for(var month=first;month<=today;month=month.AddMonths(1))
        {
            var day=rule.On(month);
            if(day<rule.Start || day>today) continue;
            due.Add(new Bill(StableId($"{rule.Id:N}/{Day(day)}"),rule.Kind,rule.Fen,rule.Account,null,day,null,rule.Category,rule.Name,default));
        }
        return due.ToArray();
    }
    public static Guid StableId(string value)=>new(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)).AsSpan(0,16));
    public int PostOrders(Plans plans,StandingOrder[] selected,DateOnly today)
    {
        var active=selected.Where(o=>Due(o,today).Length>0).ToHashSet();
        var due=active.SelectMany(o=>Due(o,today)).ToArray();
        if(due.Length==0) return 0;
        var next=plans.Orders.Select(o=>active.Contains(o)
            ?o with {Start=new DateOnly(today.Year,today.Month,1).AddMonths(1)}:o).ToArray();
        return AddBatch(due,plans with {Orders=next});
    }
}
