using EasyCost.Domain;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private static void FinanceField(StackPanel panel,string label,FrameworkElement field)
    {
        var title=CaptionText(label,13,muted);
        title.Margin=new Thickness(0,9,0,4);
        panel.Children.Add(title);
        panel.Children.Add(field);
    }

    private ComboBox CashSelector()=>new() {ItemsSource=book.Accounts.Where(a=>!Finance.IsManaged(a.Type)).ToArray(),
        DisplayMemberPath="Name",SelectedIndex=0};

    private static DateOnly RequiredDay(DatePicker picker)=>picker.SelectedDate is DateTime d
        ?DateOnly.FromDateTime(d):throw new ArgumentException("请选择日期。");

    private static string InputAmount(decimal fen)=>(fen/100m).ToString("F2",CultureInfo.InvariantCulture);

    private static ComboBox ReminderPicker(int day)=>new(){ItemsSource=Enumerable.Range(1,31),SelectedIndex=day-1};

    private void NewFinance(string mode)
    {
        bool credit=Finance.IsCredit(mode),purchase=mode=="分期";
        var cash=CashSelector();
        if(!credit && !purchase && cash.Items.Count==0){Prompt.Show(this,"请先在账户页添加收付款账户。");return;}
        var sheet=ToolSheet(credit?"新增信用账户":purchase?"分期消费":"借入或借出",out var body,480);
        var type=new ComboBox {ItemsSource=credit?new[]{"信用卡","花呗","白条"}:purchase?new[]{"分期"}:new[]{"借入","借出"},SelectedIndex=0};
        var name=new TextBox {MaxLength=40};
        var limit=new MoneyBox();
        var reminder=ReminderPicker(10);
        var amount=new MoneyBox {Text=credit?"0":""};
        var date=new DatePicker {DisplayDateEnd=Now.Date,SelectedDate=Now.Date};
        var first=new DatePicker {SelectedDate=Now.Date.AddMonths(1)};
        var terms=new ComboBox {ItemsSource=Enumerable.Range(1,360),SelectedIndex=purchase?11:0};
        var category=new ComboBox {ItemsSource=CategoryNames(false),SelectedIndex=0};
        if(!purchase) FinanceField(body,"类型",type);
        FinanceField(body,credit?"账户名称":purchase?"商品名称（单独建立分期账户）":"借贷名称（建议写明对方）",name);
        if(credit)
        {
            FinanceField(body,"信用额度",limit);
            FinanceField(body,"每月核对日（短月取月末）",reminder);
        }
        else if(purchase) FinanceField(body,"消费分类",category);
        else FinanceField(body,"借入时收款、借出时付款的账户",cash);
        FinanceField(body,(credit?"已有欠款":purchase?"消费总额":"本金")+$"（{currency.Unit}）",amount);
        FinanceField(body,credit?"起始日期":"发生日期",date);
        if(!credit)
        {
            FinanceField(body,"期数（每月一期，一次还清选 1）",terms);
            FinanceField(body,"首期日期",first);
        }
        body.Children.Add(CaptionText(credit?"初始欠款不计支出。额度仅用于提示，消费请使用「记一笔」。":
            "等本金分期，短月取月末。利息及手续费请另记支出。仅记录账务，不自动扣款。",13,muted));
        body.Children.Add(ToolButton("核对并创建",()=>PlanAction(()=>{
            var key=(string)type.SelectedItem;
            string label=name.Text.Trim();
            if(label.Length==0) throw new ArgumentException("请输入名称。");
            long fen=Ledger.ParseFen(amount.Text,credit);
            long ceiling=credit?Ledger.ParseFen(limit.Text):0;
            var day=RequiredDay(date);
            var due=credit?day:RequiredDay(first);
            var source=cash.SelectedItem as Account;
            var item=new Account(Guid.NewGuid(),label,day,0,key);
            var effect=credit?$"初始欠款 {Money(fen)}，额度 {Money(ceiling)}":
                purchase?$"购买时一次记支出 {Money(fen)}，还本金时不重复记支出":
                $"{source?.Name}  {(key=="借入"?"+":"−")}{Money(fen)}，本金不计入收支";
            if(!credit) effect+=$"\n共 {terms.SelectedItem} 期，首期 {due:yyyy-MM-dd}";
            if(!Review(this,"确认新建",$"{label} · {key} · {day:yyyy-MM-dd}\n{effect}","创建")) return;
            store.OpenFinance(item,fen,ceiling,reminder.SelectedIndex+1,source?.Id,
                terms.SelectedIndex+1,due,(string)category.SelectedItem);
            plans=store.LoadPlans();
            sheet.Close(true);
            RefreshPage();
        }),true));
        sheet.Open();
    }

    private void CreditEditor(Account account,CreditLine? existing)
    {
        var sheet=ToolSheet("信用额度与核对日",out var body);
        var limit=new MoneyBox {Text=existing==null?"":InputAmount(existing.Limit)};
        var reminder=ReminderPicker(existing?.ReminderDay??10);
        FinanceField(body,account.Name+" · 信用额度",limit);
        FinanceField(body,"每月核对日",reminder);
        body.Children.Add(ToolButton("保存",()=>PlanAction(()=>{
            var line=new CreditLine(account.Id,Ledger.ParseFen(limit.Text),reminder.SelectedIndex+1);
            SavePlan(plans with {Credit=[..plans.Credit.Where(c=>c.Account!=account.Id),line]});
            sheet.Close(true);
        }),true));
        sheet.Open();
    }

    private void PayEditor(Account account,decimal outstanding)
    {
        var cash=CashSelector();
        if(cash.Items.Count==0){Prompt.Show(this,"请先添加收付款账户。");return;}
        bool collect=account.Type=="借出";
        var sheet=ToolSheet(collect?"收回借款":"偿还本金",out var body);
        var schedule=plans.Repayments.FirstOrDefault(p=>p.Account==account.Id);
        var today=DateOnly.FromDateTime(Now);
        var pending=schedule?.Schedule(outstanding).Where(p=>p.Unpaid>0).ToArray()??[];
        var due=pending.Where(p=>p.Due<=today).Sum(p=>p.Unpaid);
        var amount=new MoneyBox {Text=InputAmount(due>0?due:pending.FirstOrDefault()?.Unpaid??outstanding)};
        var date=new DatePicker {DisplayDateEnd=Now.Date,SelectedDate=Now.Date};
        body.Children.Add(CaptionText($"{account.Name}   ·   未结 {Money(outstanding)} {currency.Unit}",16,"#244578",true));
        FinanceField(body,collect?"收款账户":"付款账户",cash);
        FinanceField(body,"本次本金（可部分或提前结清）",amount);
        FinanceField(body,"实际日期",date);
        body.Children.Add(CaptionText("生成一笔转账。已在账单中录入的还款无需再次登记。",13,muted));
        var request=Guid.NewGuid();
        body.Children.Add(ToolButton("核对转账",()=>PlanAction(()=>{
            var fen=Ledger.ParseFen(amount.Text);
            var day=RequiredDay(date);
            var other=(Account)cash.SelectedItem;
            var flow=collect?$"{account.Name} → {other.Name}":$"{other.Name} → {account.Name}";
            var warning=!collect && book.Balance(other)<fen?"\n付款后账户余额将为负，请核对。":"";
            if(fen>outstanding) throw new ArgumentException("金额超过未结本金。");
            if(!Review(this,"确认转账",$"{day:yyyy-MM-dd}    {flow}\n本次 {Money(fen)}，剩余 {Money(outstanding-fen)}{warning}","记账")) return;
            store.PayPrincipal(account.Id,other.Id,fen,day,request);
            sheet.Close(true);
            RefreshPage();
        }),true));
        sheet.Open();
    }

    private void GoalEditor(SavingsGoal? old)
    {
        var options=book.Accounts.Where(a=>!Finance.IsManaged(a.Type) &&
            !plans.Goals.Any(g=>g.Account==a.Id && g!=old)).ToArray();
        if(options.Length==0 && old==null){Prompt.Show(this,"请先在账户页添加一个尚未绑定目标的储蓄账户。");return;}
        var sheet=ToolSheet("储蓄目标",out var body);
        var name=new TextBox {Text=old?.Name??"",MaxLength=40};
        var account=new ComboBox {ItemsSource=options,DisplayMemberPath="Name",
            SelectedIndex=old==null?0:Array.FindIndex(options,a=>a.Id==old.Account)};
        var amount=new MoneyBox {Text=old==null?"":InputAmount(old.Target)};
        var deadline=new DatePicker {SelectedDate=old?.Deadline.ToDateTime(TimeOnly.MinValue)??Now.Date.AddYears(1)};
        FinanceField(body,"目标名称",name);
        FinanceField(body,"专用账户（按全部正余额计算）",account);
        FinanceField(body,"目标金额",amount);
        FinanceField(body,"目标日期",deadline);
        var others=plans.Goals.Where(g=>g!=old);
        body.Children.Add(ToolButton("保存",()=>PlanAction(()=>{
            if(account.SelectedItem is not Account a || string.IsNullOrWhiteSpace(name.Text))
                throw new ArgumentException("请输入名称并选择专用账户。");
            var goal=new SavingsGoal(a.Id,name.Text.Trim(),Ledger.ParseFen(amount.Text),RequiredDay(deadline));
            SavePlan(plans with {Goals=[..others,goal]});
            sheet.Close(true);
        }),true));
        if(old!=null) body.Children.Add(ToolButton("移除目标",()=>PlanAction(()=>{
            if(!Review(this,"移除目标","只移除目标，保留账户、余额和流水。","移除",true)) return;
            SavePlan(plans with {Goals=others.ToArray()});
            sheet.Close(true);
        })));
        sheet.Open();
    }
}
