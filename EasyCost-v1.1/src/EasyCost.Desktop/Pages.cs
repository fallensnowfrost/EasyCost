using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.IO;
using EasyCost.Domain;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private DateOnly? start,end;
    private Kind? kindFilter;
    private string? categoryFilter,keyword,tagFilter;
    private IEnumerable<Bill> MatchingBills()=>book.Query(start,end,filter,kindFilter,categoryFilter,keyword,tagFilter);
    private bool AllBills => Nav.SelectedIndex==1;
    private static Visibility ShowWhen(bool value)=>value?Visibility.Visible:Visibility.Collapsed;
    private void Navigate(object sender,SelectionChangedEventArgs args)
    {
        if(!IsInitialized || Nav.SelectedIndex<0) return;
        filter=null;
        ResetSearch();
        RefreshPage();
        Enter(PageBody);
    }
    private void ResetSearch()
    {
        start=end=null;
        kindFilter=null;
        keyword=categoryFilter=tagFilter=null;
        ByTag.SelectedIndex=0;
        Start.SelectedDate=End.SelectedDate=null;
        Keyword.Clear();
        ByKind.SelectedIndex=ByCategory.SelectedIndex=0;
    }
    private void ClearSearch(object sender,RoutedEventArgs args)
    {
        filter=null;
        ResetSearch();
        RefreshPage();
    }
    private void EmptyAction(object sender,RoutedEventArgs args)
    {
        if(AllBills && book.Bills.Any()) ClearSearch(sender,args);
        else NewBill(sender,args);
    }
    private void SearchKey(object sender,KeyEventArgs args)
    {
        if(args.Key==Key.Enter) Search(sender,args);
    }
    private void Search(object sender,RoutedEventArgs args)
    {
        if(Start.SelectedDate>End.SelectedDate)
        {
            Prompt.Show(this,"开始日期不能晚于结束日期。");
            return;
        }
        start=Start.SelectedDate is DateTime a?DateOnly.FromDateTime(a):null;
        end=End.SelectedDate is DateTime b?DateOnly.FromDateTime(b):null;
        filter=ByAccount.SelectedIndex>0?book.Accounts[ByAccount.SelectedIndex-1].Id:null;
        kindFilter=ByKind.SelectedIndex>0?(Kind)(ByKind.SelectedIndex-1):null;
        categoryFilter=ByCategory.SelectedIndex>0?ByCategory.Text:null;
        keyword=Keyword.Text;
        tagFilter=ByTag.SelectedIndex>0?ByTag.SelectedItem as string:null;
        RefreshPage();
    }
    private void ShowAccount(Guid id)
    {
        Nav.SelectedIndex=1;
        ResetSearch();
        filter=id;
        RefreshPage();
    }
    private bool SwitchPage()
    {
        int page=Nav.SelectedIndex;
        Heading.Text=new[]{"首页","账单","统计","账户","计划","设置","财务"}[page];
        FinancePage.Visibility=ShowWhen(page==6);
        FinanceNotice.Visibility=Visibility.Collapsed;
        if(page==0 && (plans.Credit.Length>0 || plans.Repayments.Length>0)) UpdateFinanceNotice();
        if(page==6) RenderFinance();
        StatsPage.Visibility=ShowWhen(page==2);
        AccountsPage.Visibility=ShowWhen(page==3);
        SettingsPage.Visibility=ShowWhen(page==5);
        PlanPage.Visibility=ShowWhen(page==4);
        BillToolsButton.Visibility=ImportButton.Visibility=ShowWhen(page==1);
        UpdatePlans(page);
        LedgerPanel.Visibility=ShowWhen(page<2);
        Balances.Visibility=Period.Visibility=ShowWhen(page==0);
        Filters.Visibility=ShowWhen(AllBills);
        if(page==5) UpdateBackupStatus();
        if(page==3) RenderAccounts();
        if(page==2) RenderStats();
        if(AllBills)
        {
            var names=book.Accounts.Select(a=>a.Name).Prepend("全部账户").ToList();
            ByAccount.ItemsSource=names;
            ByAccount.SelectedIndex=book.Accounts.ToList().FindIndex(a=>a.Id==filter)+1;
            var tags=book.Bills.Where(b=>b.Tags.Length>0).SelectMany(b=>b.TagNames)
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
            if(tagFilter!=null && !tags.Contains(tagFilter,StringComparer.OrdinalIgnoreCase)) tags.Add(tagFilter);
            ByTag.ItemsSource=tags.Prepend("全部标签").ToArray();
            ByTag.SelectedIndex=tags.FindIndex(t=>t.Equals(tagFilter,StringComparison.OrdinalIgnoreCase))+1;
        }
        return page>=2;
    }

    private void RenderAccounts()
    {
        AccountList.Children.Clear();
        var missing=store.MissingWallets();
        if(missing.Length>0)
        {
            var addWallets=new Button { Content="添加预设账户 · "+string.Join("、",missing.Select(a=>a.Name)),
                HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,12) };
            addWallets.Click+=(_,_)=>{
                try { store.AddWallets(); RefreshPage(); }
                catch(Exception ex) { Prompt.Show(this,Failure(ex)); }
            };
            AccountList.Children.Add(addWallets);
        }
        if(book.Accounts.Count==0)
        {
            var add=new Button { Content="添加第一个账户" };
            add.Click+=NewAccount;
            AccountList.Children.Add(add);
        }
        foreach(var a in book.Accounts)
        {
            var group=new StackPanel();
            var actions=new WrapPanel();
            void ActionButton(string title,Action run,bool enabled=true)
            {
                var button=new Button { Content=title,IsEnabled=enabled,Padding=new Thickness(9,6,9,6),Tag=title switch {"查看流水"=>"bills","编辑账户"=>"edit","上移"=>"up","下移"=>"down","删除账户"=>"remove",_=>"calc"} };
                button.Click+=(_,_)=>{
                    try { run(); }
                    catch(Exception ex) { Prompt.Show(this,Failure(ex)); }
                };
                actions.Children.Add(button);
            }
            ActionButton("查看流水",()=>ShowAccount(a.Id));
            ActionButton("编辑账户",()=>OpenEditor(true,editing:a));
            ActionButton("上移",()=>{store.Move(a.Id,-1);RenderAccounts();},a!=book.Accounts[0]);
            ActionButton("下移",()=>{store.Move(a.Id,1);RenderAccounts();},a!=book.Accounts[^1]);
            ActionButton("删除账户",()=>DeleteAccount(a));
            ((Button)actions.Children[^1]).Foreground=Brushes.Firebrick;
            ActionButton("校准余额",()=>AdjustBalance(a));
            ActionButton("历史余额",()=>HistoryBalance(a));
            var title=Glyph.Caption(BankMarks.For(a),$"{a.Name}     {currency.Symbol} {Money(book.Balance(a))}");
            var label=(TextBlock)title.Children[1];
            label.FontSize=18;
            label.FontWeight=UiFonts.SemiBold;
            group.Children.Add(title);
            group.Children.Add(new TextBlock {Text=$"{a.Type}     {a.Start:yyyy-MM-dd} 起    期初 {currency.Symbol} {Money(a.Opening)}",
                Foreground=Brushes.SlateGray,Margin=new Thickness(0,6,0,6)});
            group.Children.Add(actions);
            AccountList.Children.Add(new Border { Background=Surface,CornerRadius=new CornerRadius(12),
                Padding=new Thickness(18),Margin=new Thickness(0,0,0,12),Child=group });
        }
    }

    private void DeleteAccount(Account account)
    {
        int count=book.Bills.Count(b=>b.AccountId==account.Id || b.Destination==account.Id);
        if(count!=0)
        {
            if(Review(this,"账户仍有流水",$"“{account.Name}”关联了 {count} 笔账单。请先核对并处理相关流水，再删除账户。","查看流水"))
                ShowAccount(account.Id);
            return;
        }
        var total=book.Accounts.Sum(book.Balance);
        var balance=book.Balance(account);
        if(!Review(this,"删除账户",$"确认删除“{account.Name}”？\n账户余额  {currency.Symbol} {Money(balance)}\n总余额  {currency.Symbol} {Money(total)} → {currency.Symbol} {Money(total-balance)}\n此操作不会转移余额。重新添加账户不会恢复原余额。","确认删除",true)) return;
        store.DeleteAccount(account.Id);
        if(filter==account.Id) filter=null;
        RefreshPage();
    }

    private string Preview(Bill? original,Bill? replacement,out bool negative)
    {
        var next=book.Copy();
        if(replacement!=null) next.Save(replacement,Now);
        else next.Delete(original!.Id);
        var affected=new[]{original,replacement}.OfType<Bill>().ToArray();
        var lines=new List<string>();
        string Describe(Bill b)=>$"{b.Day:yyyy-MM-dd} {b.Time?.ToString("HH:mm")??"时间未填"}  "+
            (b.Kind==Kind.Transfer?$"{NameOf(b.AccountId)} → {NameOf(b.Destination!.Value)}":
                $"{NameOf(b.AccountId)} {new[]{"支出","收入","转账","退款"}[(int)b.Kind]} · {b.Category}")+
            $"  {Money(b.Fen)} {currency.Unit}  {b.Note}";
        if(original!=null) lines.Add("原账  "+Describe(original));
        if(replacement!=null) lines.Add("新账  "+Describe(replacement));
        negative=false;
        foreach(var a in book.Accounts.Where(a=>affected.Any(b=>b.Delta(a.Id)!=0)))
        {
            lines.Add($"{a.Name}    {Money(book.Balance(a))} → {Money(next.Balance(a))}");
            if(!Finance.IsDebt(a.Type) && next.FirstNegative(a,affected.Min(b=>b.Day)) is DateOnly date)
            {
                negative=true;
                lines.Add($"{a.Name} 在 {date:yyyy-MM-dd} 出现负余额，请检查是否漏记收入。");
            }
        }
        foreach(var date in affected.Select(b=>b.Day.AddDays(1-b.Day.Day)).Distinct().Order())
        {
            var before=book.Summary(date);
            var after=next.Summary(date);
            if(before==after) continue;
            lines.Add($"{date:yyyy-MM}    收入 {Money(before.Income)} → {Money(after.Income)}"+
                $"    支出净额 {Money(before.NetExpense)} → {Money(after.NetExpense)}");
        }
        return string.Join("\n",lines);
    }

    internal static DockPanel ReviewBody(string text,string? action,bool danger,string title="简账",string cancel="取消")
    {
        var panel=new DockPanel {Margin=new Thickness(20)};
        var bar=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Margin=new Thickness(0,10,0,0)};
        DockPanel.SetDock(bar,Dock.Bottom);
        bar.Children.Add(new Button { Content=action==null?"关闭":cancel,Background=Brushes.AliceBlue,IsCancel=true,IsDefault=true });
        if(action!=null)
        {
            var ok=new Button { Content=action,Background=danger?Brushes.Firebrick:Brushes.RoyalBlue,Foreground=Brushes.White };
            ok.Click+=(_,_)=>{
                if(Window.GetWindow(panel) is MainWindow owner) owner.ActiveSheet?.Close(true);
                else Window.GetWindow(panel)!.DialogResult=true;
            };
            bar.Children.Add(ok);
        }
        panel.Children.Add(bar);
        var heading=Prompt.Heading(title,danger);
        DockPanel.SetDock(heading,Dock.Top);
        panel.Children.Add(heading);
        panel.Children.Add(new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Content=new TextBlock {Text=text,Foreground=Brushes.DarkSlateGray,TextWrapping=TextWrapping.Wrap,LineHeight=26}});
        return panel;
    }

    internal Func<string,string,bool>? ConfirmPreview { get; set; }
    private bool Review(Window owner,string title,string text,string? action,bool danger=false)
    {
        if(action!=null && ConfirmPreview!=null) return ConfirmPreview(title,text);
        return Prompt.Review(owner,title,text,action,danger);
    }

    private void Details(object sender,RoutedEventArgs args)
    {
        if(Rows.SelectedItem is not Row row) return;
        new Sheet(this,"账单详情",DetailBody(row),466).ShowDialog();
    }
}
