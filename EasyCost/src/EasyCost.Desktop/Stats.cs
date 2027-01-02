using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using EasyCost.Domain;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private Interval interval;
    private DateOnly statsDay;
    private DateOnly? statsMonth;
    private const string green="#098260",red="#CB454F",muted="#61748C";

    private void InspectPeriod(DateOnly from,DateOnly through,string? category=null,Guid? focus=null)
    {
        Nav.SelectedIndex=1;
        filter=statsAccount;
        if(statsTab!=3 && category==null && statsCategory!=null)
        {
            categoryFilter=statsCategory;
            ByCategory.SelectedItem=statsCategory;
        }
        start=from;
        end=through;
        Start.SelectedDate=from.ToDateTime(TimeOnly.MinValue);
        End.SelectedDate=through.ToDateTime(TimeOnly.MinValue);
        if(category!=null)
        {
            categoryFilter=category;
            ByCategory.SelectedItem=category;
            kindFilter=Kind.Expense;
            ByKind.SelectedIndex=1;
        }
        RefreshPage(focus);
    }

    private void RenderStats()
    {
        var today=statsDay=DateOnly.FromDateTime(Now);
        var current=new DateOnly(today.Year,today.Month,1);
        if(statsMonth>=current) statsMonth=null;
        var anchor=statsMonth??current;
        if(statsAccount!=null && !book.Accounts.Any(a=>a.Id==statsAccount)) statsAccount=null;
        if(statsCategory!=null && !ByCategory.Items.Contains(statsCategory)) statsCategory=null;
        var bills=book.Query(account:statsAccount,category:statsTab==3?null:statsCategory).ToArray();
        var report=Statistics.Calculate(bills,anchor,today,interval);
        var first=report.Trend[0].From;
        var last=report.Trend[^1].To;
        var items=StatsBody.Children;
        items.Clear();
        items.Add(StatsControls());
        var bar=new WrapPanel {Margin=new Thickness(0,0,0,8)};
        items.Add(bar);
        Button Add(string name,Action run,bool active=false,string? icon=null)
        {
            var button=ToolButton(name,run,active);
            button.Tag=icon;
            button.Margin=new Thickness(0,0,6,4);
            bar.Children.Add(button);
            return button;
        }
        if(statsTab!=1) foreach(var choice in Enum.GetValues<Interval>())
            Add(new[]{"按日","按月","按年"}[(int)choice],()=>{interval=choice;RenderStats();},choice==interval);
        int months=interval switch {Interval.Day=>1,Interval.Month=>12,_=>60};
        Add("上一期",()=>{statsMonth=anchor.AddMonths(-months);RenderStats();},false,"left").IsEnabled=anchor.Year>1+months/12 || months==1 && anchor.Month>1;
        var period=CaptionText(interval switch {Interval.Day=>$"{anchor:yyyy 年 MM 月}",Interval.Month=>$"{anchor.Year} 年",_=>$"{first.Year} – {last.Year} 年"},16,"#20324C",true);
        period.Margin=new Thickness(8,0,14,4);
        bar.Children.Add(period);
        Add("下一期",()=>{statsMonth=anchor.AddMonths(months);RenderStats();},false,"right").IsEnabled=last<today;
        if(last<today) Add("回到当前",()=>{statsMonth=null;RenderStats();},false,"calendar");

        if(statsTab==3)
        {
            AssetChart(Section("wallet","资产趋势"),report,bills);
            return;
        }
        var previous=report.Previous(bills,interval);
        var cards=new UniformGrid {Rows=1,Margin=new Thickness(-5,0,-5,0)};
        items.Add(cards);
        void Metric(string icon,string name,string value,string color,string tint,decimal? change,bool rate=false)
        {
            var box=new StackPanel();
            box.Children.Add(IconTitle(icon,name,14,color));
            var amount=Figure(value,24,color);
            amount.Margin=new Thickness(0,5,0,0);
            box.Children.Add(amount);
            string diff=change is decimal delta
                ?(delta>0?"＋":delta<0?"−":"")+(rate?(Math.Abs(delta)*100).ToString("0.0")+" 个百分点":Money(Math.Abs(delta)))
                :"—";
            var comparison=CaptionText("环比  "+diff,12,muted);
            comparison.Margin=new Thickness(0,4,0,0);
            if(previous!=null) comparison.ToolTip=$"对比 {previous.Trend[0].From:yyyy-MM-dd} 至 {previous.Trend[^1].To:yyyy-MM-dd}";
            box.Children.Add(comparison);
            cards.Children.Add(new Border {Child=box,Background=ThemeBrush(tint),Padding=new Thickness(14,12,14,12),Margin=new Thickness(5,0,5,0),CornerRadius=new CornerRadius(14)});
        }
        string Cash(decimal fen)=>currency.Symbol+" "+Money(fen);
        Metric("income","收入",Cash(report.Income),green,"#E2F6EF",report.Income-previous?.Income);
        Metric("expense","净支出",Cash(report.Net),red,"#FDEBEC",report.Net-previous?.Net);
        Metric("wallet","结余",Cash(report.Surplus),"#255ECB","#E6EFFF",report.Surplus-previous?.Surplus);
        Metric("rate","储蓄率",report.SavingsRate?.ToString("0.0%")??"—","#7348B8","#F0EBFE",report.SavingsRate-previous?.SavingsRate,true);
        StackPanel Section(string icon,string heading)
        {
            var panel=new StackPanel();
            panel.Children.Add(IconTitle(icon,heading));
            items.Add(new Border {Background=Surface,CornerRadius=new CornerRadius(16),Padding=new Thickness(18,14,18,14),Margin=new Thickness(0,12,0,0),Child=panel});
            return panel;
        }
        var expenses=bills.Where(b=>b.Day>=first && b.Day<=last && b.Kind==Kind.Expense && !b.IsAdjustment);
        if(statsTab==1) { CalendarGrid(Section("calendar","消费日历"),expenses,first,today);return; }
        if(statsTab==2) { SpendRanking(Section("stats","单笔支出前十"),expenses);return; }
        var trend=Section("trend","收支趋势");
        var legend=new WrapPanel {Margin=new Thickness(0,6,0,0)};
        legend.Children.Add(CaptionText("●  收入      ",13,green));
        legend.Children.Add(CaptionText("●  净支出      ",13,red));
        legend.Children.Add(CaptionText($"已扣退款 {Cash(report.Refund)}，不含转账和余额校准",13,muted));
        trend.Children.Add(legend);
        if(report.Count==0)
        {
            trend.Children.Add(new TextBlock {Text="本期暂无收支记录",Margin=new Thickness(0,56,0,56),HorizontalAlignment=HorizontalAlignment.Center,Foreground=Ink(muted)});
            return;
        }
        var chart=new Canvas {Height=184,Margin=new Thickness(0,6,0,0)};
        chart.SizeChanged+=(_,_)=>DrawTrend(chart,report.Trend);
        trend.Children.Add(chart);
        var breakdown=Section("pie","支出分类");
        if(report.Gross==0) {breakdown.Children.Add(CaptionText("本期暂无支出",14,muted));return;}
        var content=new DockPanel {Margin=new Thickness(0,10,0,0)};
        breakdown.Children.Add(content);
        var ring=new Grid {Width=158,Height=158,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(14,0,36,0)};
        content.Children.Add(ring);
        var center=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Width=100};
        var title=CaptionText("支出原额",13,muted);
        title.HorizontalAlignment=HorizontalAlignment.Center;
        center.Children.Add(title);
        var total=Figure(Cash(report.Gross),17,"#20324C");
        total.HorizontalAlignment=HorizontalAlignment.Center;
        center.Children.Add(total);
        ring.Children.Add(center);
        var list=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
        content.Children.Add(list);
        string[] palette=["#396FE4","#21AF95","#F0A341","#9568DF","#EE7184","#47A9DB","#64748B"];
        double angle=0;
        int n=0;
        Point At(double a)=>new(79+66*Math.Sin(a),79-66*Math.Cos(a));
        foreach(var part in report.Categories)
        {
            var color=Ink(palette[n++%palette.Length]);
            double ratio=(double)(part.Expense/report.Gross);
            double next=angle+ratio*Math.Tau;
            var path=new PathFigure {StartPoint=At(angle)};
            path.Segments.Add(new ArcSegment(At(next),new Size(66,66),0,ratio>.5,SweepDirection.Clockwise,true));
            var arc=new Path {Data=report.Categories.Length==1?new EllipseGeometry(new Point(79,79),66,66):new PathGeometry([path]),
                Stroke=color,StrokeThickness=22,Cursor=Cursors.Hand,ToolTip=$"{part.Name}  {Cash(part.Expense)}  {ratio:0.0%}"};
            arc.MouseLeftButtonUp+=(_,_)=>InspectPeriod(first,last,part.Name);
            ring.Children.Add(arc);
            angle=next;
            var line=new DockPanel();
            line.Children.Add(new Ellipse {Fill=color,Width=10,Height=10,Margin=new Thickness(0,0,10,0)});
            var percent=CaptionText($"{ratio:0.0%}",14,muted);
            percent.TextAlignment=TextAlignment.Right;
            percent.Width=76;
            DockPanel.SetDock(percent,Dock.Right);
            line.Children.Add(percent);
            var amount=Figure(Cash(part.Expense),16,"#20324C");
            amount.HorizontalAlignment=HorizontalAlignment.Right;
            amount.MaxWidth=170;
            DockPanel.SetDock(amount,Dock.Right);
            line.Children.Add(amount);
            line.Children.Add(CaptionText(part.Name,15));
            var button=new Button {Style=(Style)FindResource("AccountTile"),Content=line,Padding=new Thickness(10,7,10,7),
                Background=ThemeBrush("#F7F9FC"),Foreground=color,Margin=new Thickness(0,2,0,2),ToolTip=arc.ToolTip};
            button.Click+=(_,_)=>InspectPeriod(first,last,part.Name);
            list.Children.Add(button);
        }
    }

    private void DrawTrend(Canvas chart,PeriodTotal[] data,bool assets=false)
    {
        chart.Children.Clear();
        if(chart.ActualWidth<200) return;
        var high=Math.Max(0,data.Max(t=>Math.Max(t.Income,t.Net)));
        var low=Math.Min(0,data.Min(t=>t.Net));
        if(high==low) high+=100;
        var rough=(high-low)/4;
        var unit=(decimal)Math.Pow(10,Math.Max(0,Math.Floor(Math.Log10((double)rough))));
        var step=unit*(rough<=unit?1:rough<=2*unit?2:rough<=5*unit?5:10);
        high=Math.Ceiling(high/step)*step;
        low=Math.Floor(low/step)*step;
        var gutter=Math.Max(54,Money(Math.Max(-low,high)).Length*8+15);
        var width=(chart.ActualWidth-gutter-10)/data.Length;
        double X(int index)=>gutter+(index+.5)*width;
        double Y(decimal value)=>12+138*(double)((high-value)/(high-low));
        void Place(UIElement item,double x,double y)
        {
            Canvas.SetLeft(item,x);
            Canvas.SetTop(item,y);
            chart.Children.Add(item);
        }
        for(decimal level=low;level<=high;level+=step)
        {
            var label=CaptionText(Money(level),12,muted);
            label.Width=gutter-10;
            label.TextAlignment=TextAlignment.Right;
            Place(label,0,Y(level)-9);
            Place(new Line {X2=width*data.Length,Stroke=Ink(level==0?"#BACCE1":"#E4EAF3")},gutter,Y(level));
        }
        
        void Series(string color,Func<PeriodTotal,decimal> value)
        {
            var stroke=Ink(color);
            var line=new Polyline {Stroke=stroke,StrokeThickness=2.4,StrokeLineJoin=PenLineJoin.Round};
            chart.Children.Add(line);
            for(int i=0;i<data.Length;i++)
            {
                var y=Y(value(data[i]));
                line.Points.Add(new Point(X(i),y));
                Place(new Ellipse {Width=8,Height=8,Stroke=stroke,StrokeThickness=2,Fill=Brushes.White},X(i)-4,y-4);
            }
        }
        if(assets) Series("#3265D6",t=>t.Income);
        else
        {
            Series(green,t=>t.Income);
            Series(red,t=>t.Net);
        }
        for(int i=0;i<data.Length;i++)
        {
            var t=data[i];
            if(i%Math.Max(1,(int)Math.Ceiling(38/width))==0)
            {
                var label=CaptionText(t.From.ToString(interval switch {Interval.Day=>"dd日",Interval.Month=>"MM月",_=>"yyyy"}),12,muted);
                label.Width=46;
                label.TextAlignment=TextAlignment.Center;
                Place(label,X(i)-23,158);
            }
            var hit=new Border {Width=width,Height=182,Background=Brushes.Transparent,Cursor=Cursors.Hand,
                ToolTip=assets?$"{t.To:yyyy-MM-dd}  余额 {Money(t.Income)}":$"{t.From:yyyy-MM-dd} 至 {t.To:yyyy-MM-dd}\n收入  {Money(t.Income)}    净支出  {Money(t.Net)}\n点击查看该时段账单"};
            hit.MouseEnter+=(_,_)=>hit.Background=ThemeBrush("#103873DD");
            hit.MouseLeave+=(_,_)=>hit.Background=Brushes.Transparent;
            hit.MouseLeftButtonUp+=(_,_)=>InspectPeriod(t.From,t.To);
            Place(hit,gutter+i*width,0);
        }
    }
}
