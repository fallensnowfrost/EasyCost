using EasyCost.Domain;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    internal record DailyGroup(string Caption,string Summary);
    private Dictionary<DateOnly,DailyGroup> daily=new();

    internal static Dictionary<DateOnly,DailyGroup> DailyTotals(IEnumerable<Bill> matches)
    {
        var culture=CultureInfo.GetCultureInfo("zh-CN");
        return matches.GroupBy(b=>b.Day).ToDictionary(group=>group.Key,group=>{
            decimal income=0,net=0;
            foreach(var b in group)
            {
                if(b.IsAdjustment) continue;
                switch(b.Kind)
                {
                    case Kind.Income: income+=b.Fen;break;
                    case Kind.Expense: net+=b.Fen;break;
                    case Kind.Refund: net-=b.Fen;break;
                }
            }
            var date=group.Key.ToString("yyyy年M月d日  ddd",culture);
            return new DailyGroup(date,$"收入  {Money(income)}     支出净额  {Money(net)}");
        });
    }

    private void ScrollAccounts(object sender,MouseWheelEventArgs e)
    {
        var scroller=(ScrollViewer)sender;
        if(scroller.ScrollableWidth<=0) return;
        scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset-e.Delta);
        e.Handled=true;
    }

    private void AddAccountCards()
    {
        if(book.Accounts.Count==0)
        {
            var add=new Button { Content="添加第一个账户", Tag="wallet", Margin=new Thickness(0) };
            add.Click+=NewAccount;
            Cards.Children.Add(add);
            return;
        }
        foreach(var account in book.Accounts)
        {
            var (fill,ink)=account.Type switch {
                "微信零钱"=>("#E0F5EC","#086844"),
                "支付宝余额"=>("#DFEFFF","#1056A5"),
                "银行卡"=>("#E9E9FF","#4349A1"),
                "现金"=>("#FFF1D9","#85501C"),
                _=>("#E9EFF6","#364D69")
            };
            var title=Glyph.Caption(BankMarks.For(account),account.Name);
            var label=(TextBlock)title.Children[1];
            label.MaxWidth=128;
            label.TextTrimming=TextTrimming.CharacterEllipsis;
            var stack=new StackPanel { MinWidth=148 };
            stack.Children.Add(title);
            var balance=Money(book.Balance(account));
            var value=new TextBlock { Text=balance,FontFamily=UiFonts.Amount,FontSize=21,FontWeight=FontWeights.SemiBold,
                Margin=new Thickness(3,2,0,0) };
            value.Typography.NumeralAlignment=FontNumeralAlignment.Tabular;
            stack.Children.Add(new Viewbox {Child=value,HorizontalAlignment=HorizontalAlignment.Left,
                MaxWidth=230,StretchDirection=StretchDirection.DownOnly});
            var button=new Button {
                Content=stack, Style=(Style)FindResource("AccountTile"), Background=(Brush)new BrushConverter().ConvertFromString(fill)!,
                Foreground=(Brush)new BrushConverter().ConvertFromString(ink)!,
                Padding=new Thickness(14,8,14,8),Margin=new Thickness(0,0,9,0),Cursor=Cursors.Hand
            };
            System.Windows.Automation.AutomationProperties.SetName(button,account.Name+" "+balance);
            button.Click+=(_,_)=>ShowAccount(account.Id);
            Cards.Children.Add(button);
        }
    }

    private void OpenAllBills(object sender,RoutedEventArgs e)
    {
        Nav.SelectedIndex=1;
        ClearSearch(sender,e);
    }

    internal static void Enter(FrameworkElement target,bool slide=false)
    {
        if(!Animations || !SystemParameters.ClientAreaAnimation || !target.IsVisible || PresentationSource.FromVisual(target)==null) return;
        var duration=TimeSpan.FromMilliseconds(slide?190:140);
        target.BeginAnimation(OpacityProperty,new DoubleAnimation(.5,1,duration){FillBehavior=FillBehavior.Stop});
        if(!slide) return;
        var translate=new TranslateTransform();
        target.RenderTransform=translate;
        translate.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(92,0,duration){
            EasingFunction=new CubicEase {EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop });
    }
}
