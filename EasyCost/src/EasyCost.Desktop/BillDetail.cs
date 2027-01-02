using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EasyCost.Domain;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private static Brush Ink(string hex)=>(Brush)new BrushConverter().ConvertFromString(hex)!;
    private static TextBlock CaptionText(string text,double size=14,string color="#20324C",bool bold=false)
        => new() {Text=text,FontSize=size,Foreground=ThemeBrush(color),TextWrapping=TextWrapping.Wrap,
            FontWeight=bold?UiFonts.SemiBold:UiFonts.Normal,VerticalAlignment=VerticalAlignment.Center};
    private static DockPanel IconTitle(string icon,string text,double size=16,string color="#20324C")
    {
        var line=new DockPanel();
        line.Children.Add(new Glyph {Symbol=icon,Width=19,Height=19,Foreground=ThemeBrush(color),Margin=new Thickness(0,0,8,0)});
        line.Children.Add(CaptionText(text,size,color,true));
        return line;
    }
    private static Viewbox Figure(string text,double size,string color)
    {
        var number=CaptionText(text,size,color,true);
        number.FontFamily=UiFonts.Amount;
        number.Typography.NumeralAlignment=FontNumeralAlignment.Tabular;
        return new Viewbox {StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,Child=number};
    }
    internal FrameworkElement SelectedDetail()=>DetailBody((Row)Rows.SelectedItem);
    private FrameworkElement DetailBody(Row row)
    {
        var b=row.Bill;
        var body=new DockPanel {Margin=new Thickness(22,16,22,18)};
        var header=new DockPanel {Margin=new Thickness(0,0,0,14)};
        var close=new Button {Content="关闭",IsCancel=true,Padding=new Thickness(12,4,12,4)};
        DockPanel.SetDock(close,Dock.Right);
        header.Children.Add(close);
        header.Children.Add(IconTitle("detail","账单详情",19));
        DockPanel.SetDock(header,Dock.Top);
        body.Children.Add(header);
        var rows=new StackPanel();
        body.Children.Add(new ScrollViewer {Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var hero=new DockPanel();
        hero.Children.Add(new Glyph {Symbol=row.Icon,Badge=true,Width=48,Height=48,Margin=new Thickness(0,0,14,0)});
        var values=new StackPanel();
        var type=new[]{"支出","收入","转账","退款"}[(int)b.Kind];
        values.Children.Add(CaptionText(b.Kind==Kind.Transfer?row.Label:$"{type}  ·  {b.Category}",15,"#425673",true));
        values.Children.Add(Figure(currency.Symbol+" "+row.Amount,30,row.Color));
        hero.Children.Add(values);
        rows.Children.Add(new Border {Child=hero,Background=ThemeBrush("#F3F7FE"),CornerRadius=new CornerRadius(14),Padding=new Thickness(16),Margin=new Thickness(0,0,0,8)});
        void Field(string icon,string title,string value,bool quiet=false,bool badge=false)
        {
            var line=new DockPanel();
            line.Children.Add(new Glyph {Symbol=icon,Badge=badge,Width=21,Height=21,Foreground=Ink("#627896"),VerticalAlignment=VerticalAlignment.Top});
            var label=CaptionText(title,14,"#64758C");
            label.Margin=new Thickness(9,0,0,0);
            label.Width=78;
            label.VerticalAlignment=VerticalAlignment.Top;
            line.Children.Add(label);
            line.Children.Add(CaptionText(value,quiet?13:15,quiet?"#64758C":"#20324C"));
            rows.Children.Add(new Border {Child=line,BorderBrush=Ink("#EBEFF5"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(4,12,4,12)});
        }
        void Wallet(Guid id,string title)=>Field(BankMarks.For(book.Accounts.First(a=>a.Id==id)),title,NameOf(id),badge:true);
        Wallet(b.AccountId,b.Destination.HasValue?"转出账户":"交易账户");
        if(b.Destination is Guid target) Wallet(target,"转入账户");
        Field("calendar","交易日期",b.Day.ToString("yyyy-MM-dd"));
        if(b.Time is TimeOnly time) Field("clock","交易时间",time.ToString("HH:mm"));
        if(!string.IsNullOrWhiteSpace(b.Note)) Field("edit","备注",b.Note);
        if(b.Tags.Length>0) Field("tag","标签","#"+string.Join("  #",b.TagNames));
        if(b.AttachmentCount>0)
            rows.Children.Add(ToolButton($"查看附件（{b.AttachmentCount}）",()=>PlanAction(()=>ViewBillFiles(b))));
        string Local(DateTime utc)=>TimeZoneInfo.ConvertTimeFromUtc(utc,store.Clock.LocalTimeZone).ToString("yyyy-MM-dd  HH:mm:ss");
        Field("add","创建时间",Local(b.CreatedUtc),true);
        if(b.UpdatedUtc>b.CreatedUtc) Field("refresh","最后修改",Local(b.UpdatedUtc),true);
        return body;
    }
}
