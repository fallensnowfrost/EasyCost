using EasyCost.Domain;
using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace EasyCost.Infrastructure;

public record CategoryOption(string Name,bool Income,string Icon,int Color,bool Hidden=false);
public record BillPreset(string Name,Kind Kind,long Fen,Guid Account,Guid? Destination,string Category,string Note);
public record LedgerTools(CategoryOption[] Categories,BillPreset[] Templates);

public sealed partial class LedgerStore
{
    private static LedgerTools ReadTools(SqliteConnection db,SqliteTransaction? tx)
    {
        if(Scalar(db,tx,"SELECT count(*) FROM sqlite_master WHERE type='table' AND name='settings'")==0)
            return new([],[]);
        using var cmd=Command(db,tx,"SELECT value_json FROM settings WHERE key='ledger-tools'");
        if(cmd.ExecuteScalar() is not string json) return new([],[]);
        try
        {
            var tools=JsonSerializer.Deserialize<LedgerTools>(json)??throw new InvalidDataException();
            Validate(tools);
            return tools;
        }
        catch(JsonException ex){throw new InvalidDataException("分类或模板格式错误",ex);}
    }

    private static void Validate(LedgerTools tools)
    {
        if(tools.Categories==null || tools.Templates==null ||
           tools.Categories.Any(c=>c==null || string.IsNullOrWhiteSpace(c.Name) || c.Name.Length>20 ||
              c.Name is "余额校准" or "全部分类" || string.IsNullOrEmpty(c.Icon) || c.Icon.Contains(':') || c.Color is <0 or >5) ||
           tools.Templates.Any(t=>t==null || string.IsNullOrWhiteSpace(t.Name) || t.Name.Length>30 || t.Fen<=0 ||
              !Enum.IsDefined(t.Kind) || t.Note==null || t.Category==null || t.Category=="余额校准" ||
              (t.Kind==Kind.Transfer)!=t.Destination.HasValue || t.Destination==t.Account ||
              (t.Kind==Kind.Transfer)!=(t.Category=="")) ||
           tools.Categories.Select(c=>c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=tools.Categories.Length ||
           tools.Templates.Select(t=>t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=tools.Templates.Length)
            throw new ArgumentException("请检查分类或模板名称、金额和类型，名称不能重复。");
    }

    private static void PutTools(SqliteTransaction tx,LedgerTools tools)
    {
        Validate(tools);
        Execute(tx,"CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY,value_json TEXT NOT NULL)");
        Execute(tx,"INSERT OR REPLACE INTO settings VALUES('ledger-tools',$0)",JsonSerializer.Serialize(tools));
    }

    public LedgerTools LoadTools()
    {
        using var db=Open(file,SqliteOpenMode.ReadOnly);
        return ReadTools(db,null);
    }

    public void SaveTools(LedgerTools tools)=>Write((_,tx)=>{
        PutTools(tx,tools);
        foreach(var c in tools.Categories)
            Execute(tx,"INSERT OR IGNORE INTO categories(id,name,kind) VALUES($0,$1,$2)",
                Guid.NewGuid().ToString(),c.Name,c.Income?"income":"expense");
    });
}
