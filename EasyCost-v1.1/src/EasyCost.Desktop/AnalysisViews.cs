using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using EasyCost.Domain;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private int statsTab;
    private Guid? statsAccount;
    private string? statsCategory;

    private FrameworkElement StatsControls()
    {
        var panel=new WrapPanel {Margin=new Thickness(0,0,0,5)};
        void Tab(int index,string text,string icon)
        {
            var tab=ToolButton(text,()=>{
                statsTab=index;
                if(index==1) interval=Interval.Day;
                RenderStats();
                StatsPage.ScrollToTop();
            },statsTab==index);
            tab.Tag=icon;
            tab.Margin=new Thickness(0,0,6,6);
            panel.Children.Add(tab);
        }
        Tab(0,"收支","trend");
        Tab(1,"日历","calendar");
        Tab(2,"排行","stats");
        Tab(3,"资产","wallet");
        void Picker(string[] choices,int selected,Action<int> set)
        {
            var picker=new ComboBox {ItemsSource=choices,Width=138,SelectedIndex=selected,Margin=new Thickness(0,0,6,6)};
            picker.SelectionChanged+=(_,_)=>{
                if(picker.SelectedIndex<0) return;
                set(picker.SelectedIndex);
                RenderStats();
            };
            panel.Children.Add(picker);
        }
        var accounts=book.Accounts.ToList();
        Picker(accounts.Select(a=>a.Name).Prepend("全部账户").ToArray(),accounts.FindIndex(a=>a.Id==statsAccount)+1,
            i=>statsAccount=i==0?null:accounts[i-1].Id);
        if(statsTab!=3)
        {
            var names=ByCategory.Items.Cast<string>().Where(n=>n!="余额校准").ToArray();
            Picker(names,Math.Max(0,Array.IndexOf(names,statsCategory)),i=>statsCategory=i==0?null:names[i]);
        }
        if(statsAccount!=null || statsTab!=3 && statsCategory!=null)
        {
            var reset=ToolButton("重置",()=>{statsAccount=null;statsCategory=null;RenderStats();});
            reset.Tag="refresh";
            panel.Children.Add(reset);
        }
        return panel;
    }

    private Button StatsTile(FrameworkElement content,string tint,Action run)
    {
        var button=new Button {Content=content,Style=(Style)FindResource("AccountTile"),Margin=new Thickness(2),
            Background=ThemeBrush(tint),Foreground=Ink("#396BE2"),Padding=new Thickness(8,6,8,6)};
        button.Click+=(_,_)=>run();
        return button;
    }

    private void CalendarGrid(StackPanel panel,IEnumerable<Bill> expenses,DateOnly first,DateOnly today)
    {
        var amounts=expenses.GroupBy(b=>b.Day).ToDictionary(g=>g.Key,g=>g.Sum(b=>(decimal)b.Fen));
        var peak=amounts.Values.DefaultIfEmpty().Max();
        panel.Children.Add(CaptionText($"每日支出原额（{currency.Unit}） ·  颜色越深，支出越高",13,muted));
        var grid=new UniformGrid {Columns=7,Margin=new Thickness(0,10,0,0)};
        var header=new UniformGrid {Columns=7,Margin=grid.Margin};
        foreach(char day in "一二三四五六日")
            header.Children.Add(CaptionText("  周"+day,13,muted));
        panel.Children.Add(header);
        panel.Children.Add(grid);
        for(int i=0;i<((int)first.DayOfWeek+6)%7;i++) grid.Children.Add(new Border());
        for(int i=0;i<DateTime.DaysInMonth(first.Year,first.Month);i++)
        {
            var day=first.AddDays(i);
            var value=amounts.GetValueOrDefault(day);
            var body=new StackPanel();
            body.Children.Add(CaptionText(day==today?"今天":day.Day.ToString(),13,day>today?"#ABB7C9":muted,true));
            body.Children.Add(Figure(value==0?" ":Money(value),16,"#214B92"));
            var tile=StatsTile(body,value==0?"#F6F8FB":value<peak/3?"#EBF3FF":value<peak*2/3?"#D5E7FF":"#B8D6FF",
                ()=>InspectPeriod(day,day));
            tile.IsEnabled=day<=today;
            if(day<=today) tile.ToolTip=$"{day:yyyy-MM-dd}  支出原额 {Money(value)} · 查看当天账单";
            grid.Children.Add(tile);
        }
    }

    private void SpendRanking(StackPanel panel,IEnumerable<Bill> expenses)
    {
        var top=expenses.OrderByDescending(b=>b.Fen).ThenByDescending(b=>b.Day).ThenByDescending(b=>b.Time).Take(10).ToList();
        if(top.Count==0) panel.Children.Add(CaptionText("本期暂无支出",14,muted));
        int rank=0;
        foreach(var bill in top)
        {
            var line=new DockPanel();
            var index=CaptionText((++rank).ToString("00"),16,rank<=3?"#315FC7":muted,true);
            index.Width=38;
            line.Children.Add(index);
            var amount=Figure(currency.Symbol+" "+Money(bill.Fen),17,red);
            amount.MaxWidth=200;
            DockPanel.SetDock(amount,Dock.Right);
            line.Children.Add(amount);
            var name=new StackPanel();
            name.Children.Add(CaptionText(bill.Category+(string.IsNullOrWhiteSpace(bill.Note)?"":"  ·  "+bill.Note),15,"#23395A",true));
            name.Children.Add(CaptionText($"{bill.Day:yyyy-MM-dd}   {NameOf(bill.AccountId)}",13,muted));
            line.Children.Add(name);
            panel.Children.Add(StatsTile(line,"#F6F8FC",()=>InspectPeriod(bill.Day,bill.Day,bill.Category,bill.Id)));
        }
    }

    private void AssetChart(StackPanel panel,Statistics report,Bill[] bills)
    {
        var balances=report.Balances(book.Accounts,bills,statsAccount);
        panel.Children.Add(Figure(currency.Symbol+" "+Money(balances[^1]),28,"#285BC1"));
        panel.Children.Add(CaptionText($"截至 {report.Trend[^1].To:yyyy-MM-dd}  ·  含账户期初余额和校准，账户间转账不改变总资产",13,muted));
        var chart=new Canvas {Height=184,Margin=new Thickness(0,12,0,0)};
        var points=report.Trend.Select((t,i)=>t with {Income=balances[i],Net=balances[i]}).ToArray();
        chart.SizeChanged+=(_,_)=>DrawTrend(chart,points,true);
        panel.Children.Add(chart);
        var rows=new WrapPanel();
        panel.Children.Add(rows);
        foreach(var point in points.Reverse())
        {
            var body=new StackPanel {Width=117};
            body.Children.Add(CaptionText(point.To.ToString("yyyy-MM-dd"),13,muted));
            body.Children.Add(Figure(Money(point.Income),16,"#285BC1"));
            rows.Children.Add(StatsTile(body,"#F1F6FF",()=>InspectPeriod(point.From,point.To)));
        }
    }
}
