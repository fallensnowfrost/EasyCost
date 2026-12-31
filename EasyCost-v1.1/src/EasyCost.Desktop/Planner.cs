using EasyCost.Domain;
using EasyCost.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private Plans plans=new([],[]);
    private DateOnly? budgetMonth;
    private DateOnly lastRun;
    private void ShowPlans(object sender,RoutedEventArgs e){budgetMonth=null;Nav.SelectedIndex=4;}

    private bool PlanAction(Action work)
    {
        try {work();return true;}
        catch(Exception ex)
        {
            Prompt.Show(this,ex is ArgumentException?ex.Message:"操作未完成，请检查文件格式、磁盘空间及账本权限。","无法完成");
            return false;
        }
    }

    private void SavePlan(Plans next)
    {
        store.SavePlans(next);
        plans=next;
        RefreshPage();
    }

    private void CheckOrders()
    {
        var today=DateOnly.FromDateTime(Now);
        if(locked || lastRun==today || ActiveSheet!=null) return;
        lastRun=today;
        if(plans.Orders.Length==0 && plans.Limits.Length==0 && plans.Repayments.Length==0 &&
           plans.Credit.Length==0 && plans.Goals.Length==0) return;
        PlanAction(()=>{
            store.PostOrders(plans,plans.Orders.Where(o=>o.Automatic).ToArray(),today);
            if(plans.Orders.Length>0) plans=store.LoadPlans();
            RefreshPage();
        });
    }
    private void UpdatePlans(int page)
    {
        var today=DateOnly.FromDateTime(Now);
        var current=ThisMonth;
        var period=page==4?budgetMonth??current:current;
        if(page!=4 && page!=0){PlanNotice.Visibility=Visibility.Collapsed;return;}
        var limits=plans.Limits.Where(b=>b.Month==period).OrderBy(b=>b.Category).ToArray();
        var spending=new Dictionary<string,decimal>();
        if(limits.Length>0)
            foreach(var bill in book.Bills)
            {
                if(bill.Day.Year!=period.Year || bill.Day.Month!=period.Month || bill.IsAdjustment ||
                   bill.Kind is not (Kind.Expense or Kind.Refund)) continue;
                var value=bill.Kind==Kind.Expense?bill.Fen:-bill.Fen;
                spending[bill.Category]=spending.GetValueOrDefault(bill.Category)+value;
                spending[""]=spending.GetValueOrDefault("")+value;
            }
        var due=plans.Orders.Count(o=>o.On(o.Start)<=today && book.Accounts.Any(a=>a.Id==o.Account));
        var alerts=new List<string>();
        if(due>0) alerts.Add($"{due} 项周期账单待处理");
        int exceeded=limits.Count(b=>spending.GetValueOrDefault(b.Category)>b.Fen);
        if(exceeded>0) alerts.Add($"{exceeded} 项预算已超支");
        PlanNotice.Content=string.Join("    ·    ",alerts);
        PlanNotice.Visibility=ShowWhen(page==0 && alerts.Count>0);
        if(page!=4) return;
        var items=PlanBody.Children;
        items.Clear();
        StackPanel Section(string icon,string title)
        {
            var panel=new StackPanel();
            panel.Children.Add(IconTitle(icon,title,18));
            items.Add(new Border {Child=panel,CornerRadius=new CornerRadius(15),Background=Surface,
                Padding=new Thickness(20),Margin=new Thickness(0,0,6,14)});
            return panel;
        }
        var budgets=Section("wallet",$"{period:yyyy 年 MM 月}  ·  月度预算");
        var buttons=new WrapPanel {Margin=new Thickness(0,10,0,8)};
        budgets.Children.Add(buttons);
        void MovePeriod(int n){budgetMonth=period.AddMonths(n);RefreshPage();}
        buttons.Children.Add(ToolButton("上月",()=>MovePeriod(-1)));
        buttons.Children.Add(ToolButton("本月",()=>{budgetMonth=null;RefreshPage();}));
        var next=ToolButton("下月",()=>MovePeriod(1));
        next.IsEnabled=period<=current;
        buttons.Children.Add(next);
        buttons.Children.Add(ToolButton("设置预算",()=>EditPlan(period),true));
        budgets.Children.Add(CaptionText("总预算与分类预算独立计算，支出扣除退款。每日可用额度包含今天。",13,muted));
        foreach(var b in limits)
        {
            decimal used=spending.GetValueOrDefault(b.Category),left=b.Fen-used;
            var line=new DockPanel {Margin=new Thickness(0,16,0,5)};
            var remove=ToolButton("移除",()=>{
                if(Review(this,"移除预算","只移除这项预算，账单保留。","移除",true))
                    PlanAction(()=>SavePlan(plans with {Limits=plans.Limits.Except([b]).ToArray()}));
            });
            DockPanel.SetDock(remove,Dock.Right);
            line.Children.Add(remove);
            line.Children.Add(CaptionText($"{(b.Category==""?"总预算":b.Category)}    {Money(used)} / {Money(b.Fen)} {currency.Unit}",16,"#223554",true));
            budgets.Children.Add(line);
            var progress=new ProgressBar {Height=6,Value=Math.Clamp((double)(used/b.Fen*100),0,100),Foreground=Ink(left<0?red:green)};
            budgets.Children.Add(progress);
            int days=DateTime.DaysInMonth(period.Year,period.Month)-(period==current?today.Day-1:0);
            var summary=left<0?"超支 "+Money(-left):"剩余 "+Money(left)+(period<current?"":"     每日可用 "+Money(decimal.Floor(left/days)));
            budgets.Children.Add(CaptionText(summary,14,left<0?red:green));
        }
        var orders=Section("calendar","周期账单与还款提醒");
        orders.Children.Add(CaptionText("每月指定日期执行，短月取最后一天。启动或跨日时补记已授权的账单，提醒仅在应用内显示。",13,muted));
        var tools=new WrapPanel {Margin=new Thickness(0,10,0,6)};
        tools.Children.Add(ToolButton("新增周期账单",()=>EditPlan(null),true));
        tools.Children.Add(ToolButton("导入账单",()=>ImportBills(this,new RoutedEventArgs())));
        orders.Children.Add(tools);
        foreach(var o in plans.Orders)
        {
            var line=new DockPanel {Margin=new Thickness(0,10,0,6)};
            var pending=store.Due(o,today);
            var account=book.Accounts.FirstOrDefault(a=>a.Id==o.Account);
            var remove=ToolButton("停止",()=>{
                if(Review(this,"停止周期账单",o.Name+" 停止后已入账记录保留。","停止",true))
                    PlanAction(()=>SavePlan(plans with {Orders=plans.Orders.Except([o]).ToArray()}));
            });
            DockPanel.SetDock(remove,Dock.Right);
            line.Children.Add(remove);
            if(pending.Length>0)
            {
                var post=ToolButton($"入账 {pending.Length} 笔",()=>{
                    if(Review(this,"确认入账",$"{o.Name}  共 {pending.Length} 笔，合计 {Money((decimal)o.Fen*pending.Length)} {currency.Unit}","入账"))
                        PlanAction(()=>{store.PostOrders(plans,[o],today);plans=store.LoadPlans();RefreshPage();});
                },true);
                DockPanel.SetDock(post,Dock.Right);
                line.Children.Add(post);
            }
            var text=new StackPanel();
            text.Children.Add(CaptionText($"{o.Name}    {(o.Kind==Kind.Income?"+":"−")}{Money(o.Fen)}   ·   {account?.Name??"账户已移除"}",15,"#20324C",true));
            text.Children.Add(CaptionText($"每月 {o.Day} 日  ·  {o.Category}  ·  {(o.Automatic?"自动记账":"到期提醒")}  ·  {(pending.Length>0?"待处理":"下次 "+o.On(o.Start).ToString("yyyy-MM-dd"))}",13,pending.Length>0?red:muted));
            line.Children.Add(text);
            orders.Children.Add(line);
        }
    }

    private void EditPlan(DateOnly? period)
    {
        bool order=period==null;
        if(order && book.Accounts.Count==0){Prompt.Show(this,"请先添加账户。");return;}
        var sheet=ToolSheet(order?"新增周期账单":"设置月度预算",out var body);
        void Field(string title,FrameworkElement editor)
        {
            var label=CaptionText(title,13,muted);
            label.Margin=new Thickness(0,8,0,4);
            body.Children.Add(label);
            body.Children.Add(editor);
        }
        var name=new TextBox {MaxLength=40};
        var account=new ComboBox {ItemsSource=book.Accounts,DisplayMemberPath="Name",SelectedIndex=0};
        var kind=new ComboBox {ItemsSource=new[]{"支出","收入"},SelectedIndex=0};
        var day=new ComboBox {ItemsSource=Enumerable.Range(1,31),SelectedIndex=Now.Day-1};
        var category=new ComboBox {ItemsSource=order?CategoryNames(false):CategoryNames(false).Prepend("总预算").ToArray(),SelectedIndex=0};
        var amount=new MoneyBox();
        var auto=new CheckBox {Content="到期自动记账（仅记录，不发起扣款）",Margin=new Thickness(0,12,0,0)};
        if(order)
        {
            Field("名称，例如房租、工资。本金还款请到财务页处理",name);
            Field("账户",account);
            Field("类型",kind);
            kind.SelectionChanged+=(_,_)=>{category.ItemsSource=CategoryNames(kind.SelectedIndex==1);category.SelectedIndex=0;};
            Field("每月日期，从今天起生效",day);
        }
        Field("分类",category);
        Field($"金额（{currency.Unit}）",amount);
        if(order) body.Children.Add(auto);
        else
        {
            void Fill()=>amount.Text=plans.Limits.FirstOrDefault(b=>b.Month==period && b.Category==(category.SelectedIndex==0?"":category.SelectedItem as string)) is {} old
                ?(old.Fen/100m).ToString("F2",System.Globalization.CultureInfo.InvariantCulture):"";
            category.SelectionChanged+=(_,_)=>Fill();
            Fill();
        }
        var save=ToolButton("保存",()=>PlanAction(()=>{
            var fen=Ledger.ParseFen(amount.Text);
            var label=(string)category.SelectedItem;
            if(order)
            {
                if(string.IsNullOrWhiteSpace(name.Text)) throw new ArgumentException("请填写名称。");
                var start=DateOnly.FromDateTime(Now);
                var rule=new StandingOrder(Guid.NewGuid(),((Account)account.SelectedItem).Id,name.Text.Trim(),(Kind)kind.SelectedIndex,fen,label,start,day.SelectedIndex+1,auto.IsChecked==true);
                if(rule.On(start)<start) rule=rule with {Start=ThisMonth.AddMonths(1)};
                SavePlan(plans with {Orders=[..plans.Orders,rule]});
                lastRun=default;
            }
            else
            {
                var limit=new Budget(period!.Value,category.SelectedIndex==0?"":label,fen);
                SavePlan(plans with {Limits=[..plans.Limits.Where(b=>b.Month!=period || b.Category!=limit.Category),limit]});
            }
            sheet.Close(true);
            CheckOrders();
        }),true);
        save.Margin=new Thickness(0,14,0,0);
        body.Children.Add(save);
        sheet.Open();
    }

    private sealed class ImportList : ListBox
    {
        public void SelectNew(int count)=>SetSelectedItems(Items.Cast<string>().Take(count));
    }

    private void ImportBills(object sender,RoutedEventArgs args)
    {
        if(book.Accounts.Count==0){Prompt.Show(this,"请先添加账户。");return;}
        var sheet=ToolSheet("导入微信、支付宝或银行账单",out var body,620);
        body.Children.Add(CaptionText("选择对应账户。支持 CSV 和 XLSX 首个工作表。无方向列时正数为收入、负数为支出，请先核对。",14,muted));
        var account=new ComboBox {ItemsSource=book.Accounts,DisplayMemberPath="Name",SelectedIndex=0,Margin=new Thickness(0,10,0,8)};
        body.Children.Add(account);
        var preview=new StackPanel();
        account.SelectionChanged+=(_,_)=>preview.Children.Clear();
        body.Children.Add(ToolButton("选择文件并预览",()=>PlanAction(()=>{
            var picker=new OpenFileDialog {Filter="账单文件|*.csv;*.xlsx"};
            if(picker.ShowDialog(this)!=true) return;
            preview.Children.Clear();
            var target=(Account)account.SelectedItem;
            var result=Statement.Read(picker.FileName,target,book,Now);
            preview.Children.Add(CaptionText($"新记录 {result.Rows.Length}    待复核 {result.ReviewRows.Length}    重复 {result.Duplicates}    跳过 {result.Ignored}    无效 {result.Invalid}",15,"#244578",true));
            preview.Children.Add(CaptionText($"开户日 {target.Start:yyyy-MM-dd} 之前或未来的记录计为无效。导入历史账单前可在账户页提前期初日期。跳过转账、提现及未完成等记录。按住 Ctrl 可取消选中，只有选中行会导入。",13,muted));
            var candidates=result.Rows.Concat(result.ReviewRows).ToArray();
            if(candidates.Length==0) return;
            if(result.ReviewRows.Length>0)
                preview.Children.Add(CaptionText("待复核记录与已有账单或本文件其他行相似，默认不导入。核对后点击对应行选中。",13,muted));
            var list=new ImportList {Height=235,SelectionMode=SelectionMode.Multiple,ItemsSource=candidates.Select((b,index)=>
                $"{index+1} {(index>=result.Rows.Length?"[待复核] ":"")}{b.Day:yyyy-MM-dd} {b.Time:HH:mm}  {(b.Kind==Kind.Expense?"支出":b.Kind==Kind.Refund?"退款":"收入")} {Money(b.Fen)}   {b.Category}   {b.Note}  {result.TradeNumbers[b.Id]}").ToArray()};
            preview.Children.Add(list);
            list.SelectNew(result.Rows.Length);
            preview.Children.Add(ToolButton("核对并导入",()=>PlanAction(()=>{
                var chosen=list.SelectedItems.Cast<string>().ToHashSet();
                var selected=candidates.Where((_,i)=>chosen.Contains((string)list.Items[i])).ToArray();
                if(selected.Length==0) throw new ArgumentException("请选择记录。");
                decimal Sum(Kind kind)=>selected.Where(b=>b.Kind==kind).Sum(b=>(decimal)b.Fen);
                if(!Review(this,"确认批量入账",$"{target.Name}  ·  {selected.Length} 笔\n收入 {Money(Sum(Kind.Income))}   支出 {Money(Sum(Kind.Expense))}   退款 {Money(Sum(Kind.Refund))}\n写入前会创建独立备份。","导入")) return;
                store.Backup();
                int count=store.AddBatch(selected);
                sheet.Close(true);
                ShowAccount(target.Id);
                Prompt.Show(this,$"已导入 {count} 笔，跳过既有记录 {selected.Length-count} 笔。");
            }),true));
        })));
        body.Children.Add(preview);
        sheet.Open();
    }
}
