using EasyCost.Domain;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private int? reportYear;
    private void ShowFinance(object sender,RoutedEventArgs e)=>Nav.SelectedIndex=6;

    private void UpdateFinanceNotice()
    {
        var today=DateOnly.FromDateTime(Now);
        var balances=Finance.Balances(book,today);
        int review=plans.Credit.Count(c=>balances.GetValueOrDefault(c.Account)<0 &&
            Finance.Reminder(c.ReminderDay,today)==today);
        int due=0;
        foreach(var plan in plans.Repayments)
        {
            var a=book.Accounts.FirstOrDefault(a=>a.Id==plan.Account);
            if(a==null) continue;
            decimal amount=Finance.Outstanding(a,balances.GetValueOrDefault(a.Id));
            if(plan.Schedule(amount).Any(p=>p.Unpaid>0 && p.Due<=today)) due++;
        }
        if(review+due==0) return;
        var alerts=new List<string>();
        if(review>0) alerts.Add($"今日核对 {review} 个信用账户");
        if(due>0) alerts.Add($"{due} 项借贷或分期已到期");
        FinanceNotice.Content=string.Join("   ·   ",alerts)+"    查看财务";
        FinanceNotice.Visibility=Visibility.Visible;
    }

    private void RenderFinance()
    {
        var today=DateOnly.FromDateTime(Now);
        var balances=Finance.Balances(book,today);
        var position=Finance.Totals(balances.Values);
        FinanceBody.Children.Clear();
        StackPanel Card(string icon,string title)
        {
            var panel=new StackPanel();
            panel.Children.Add(IconTitle(icon,title,18));
            FinanceBody.Children.Add(new Border {Child=panel,Background=Surface,CornerRadius=new CornerRadius(14),
                Padding=new Thickness(20),Margin=new Thickness(0,0,6,14)});
            return panel;
        }
        var top=Card("wallet",$"资产负债    ·    {today:yyyy-MM-dd}    ·    {currency.Unit}");
        var values=new UniformGrid {Columns=3,Margin=new Thickness(0,16,0,14)};
        void Metric(string label,decimal amount,string color)
        {
            var panel=new StackPanel {Margin=new Thickness(0,0,12,0)};
            panel.Children.Add(CaptionText(label,13,muted));
            panel.Children.Add(Figure(Money(amount),24,color));
            values.Children.Add(panel);
        }
        Metric("总资产",position.Assets,green);
        Metric("总负债",position.Liabilities,red);
        Metric("净资产",position.Net,"#244578");
        top.Children.Add(values);
        top.Children.Add(CaptionText("正余额计入资产，负余额计入负债。应收借款包含在资产内，信用额度不算资产。",13,muted));
        var tools=new WrapPanel {Margin=new Thickness(0,10,0,0)};
        tools.Children.Add(ToolButton("新增信用账户",()=>NewFinance("信用卡"),true));
        tools.Children.Add(ToolButton("借入或借出",()=>NewFinance("借入")));
        tools.Children.Add(ToolButton("分期消费",()=>NewFinance("分期")));
        tools.Children.Add(ToolButton("新增储蓄目标",()=>GoalEditor(null)));
        tools.Children.Add(ToolButton("年度报告",()=>AnnualReport(today)));
        top.Children.Add(tools);

        var debt=Card("card","信用账户与借贷");
        var managed=book.Accounts.Where(a=>Finance.IsManaged(a.Type)).ToArray();
        if(managed.Length==0) debt.Children.Add(CaptionText("添加信用卡、花呗或白条后，在「记一笔」里选择对应账户记录消费。",14,muted));
        foreach(var a in managed)
        {
            var balance=balances.GetValueOrDefault(a.Id);
            decimal amount=Finance.Outstanding(a,balance);
            var line=plans.Credit.FirstOrDefault(c=>c.Account==a.Id);
            var plan=plans.Repayments.FirstOrDefault(p=>p.Account==a.Id);
            bool collect=a.Type=="借出";
            string status=amount>0?(collect?"待收":"待还")+" "+Money(amount):
                balance==0?"已结清":collect?"已超收 "+Money(-balance):"多付 "+Money(balance);
            var row=new DockPanel {Margin=new Thickness(0,16,0,2)};
            var actions=new WrapPanel();
            void AddAction(string label,Action run)=>actions.Children.Add(ToolButton(label,run));
            if(amount>0) AddAction(collect?"收款":"还款",()=>PayEditor(a,amount));
            if(plan!=null) AddAction("期次",()=>PaymentDetails(a,plan,amount,today));
            if(Finance.IsCredit(a.Type)) AddAction("额度",()=>CreditEditor(a,line));
            AddAction("流水",()=>ShowAccount(a.Id));
            if(balance==0 && (line!=null || plan!=null))
                AddAction("解除",()=>{
                    if(Review(this,"解除计划",$"停止「{a.Name}」的额度或期次跟踪，保留账户和全部流水。","解除",true))
                        PlanAction(()=>SavePlan(plans with {Credit=plans.Credit.Where(c=>c.Account!=a.Id).ToArray(),
                            Repayments=plans.Repayments.Where(p=>p.Account!=a.Id).ToArray()}));
                });
            DockPanel.SetDock(actions,Dock.Right);
            row.Children.Add(actions);
            row.Children.Add(CaptionText($"{a.Name}   ·   {a.Type}    {status}",15,"#20324C",true));
            debt.Children.Add(row);
            if(line!=null)
            {
                var available=line.Limit-amount;
                var reminder=Finance.Reminder(line.ReminderDay,today);
                string info=available<0?"已超额 "+Money(-available):"可用 "+Money(available);
                debt.Children.Add(CaptionText($"额度 {Money(line.Limit)}    {info}    下次核对 {reminder:yyyy-MM-dd}",13,available<0?red:muted));
            }
            if(plan!=null)
            {
                var pending=plan.Schedule(amount).Where(x=>x.Unpaid>0).ToArray();
                decimal due=pending.Where(x=>x.Due<=today).Sum(x=>x.Unpaid);
                var next=due>0?"已到期 "+Money(due):pending.FirstOrDefault() is {} p?$"下期 {p.Due:yyyy-MM-dd}   {Money(p.Unpaid)}":"已结清";
                debt.Children.Add(CaptionText($"已结 {plan.Months-pending.Length}/{plan.Months} 期    {next}"+
                    (amount>plan.Principal?"    余额超出原计划，请核对流水":""),13,due>0 || amount>plan.Principal?red:muted));
            }
        }
        var goals=Card("calendar","储蓄目标");
        if(plans.Goals.Length==0) goals.Children.Add(CaptionText("为目标绑定一个专用账户。向该账户转账即可更新进度。",14,muted));
        foreach(var goal in plans.Goals)
        {
            var account=book.Accounts.FirstOrDefault(a=>a.Id==goal.Account);
            decimal saved=Math.Max(0,balances.GetValueOrDefault(goal.Account));
            decimal gap=Math.Max(0,goal.Target-saved);
            var row=new DockPanel {Margin=new Thickness(0,14,0,6)};
            var edit=ToolButton("管理",()=>GoalEditor(goal));
            DockPanel.SetDock(edit,Dock.Right);
            row.Children.Add(edit);
            row.Children.Add(CaptionText($"{goal.Name}   ·   {account?.Name??"账户不可用"}     {Money(saved)} / {Money(goal.Target)}",15,"#20324C",true));
            goals.Children.Add(row);
            double progress=Math.Clamp((double)(saved/goal.Target*100),0,100);
            goals.Children.Add(new ProgressBar {Height=7,Value=progress,Foreground=Ink(green)});
            int days=goal.Deadline.DayNumber-today.DayNumber+1;
            string tip=gap==0?"已达成":days<1?"已到期，尚差 "+Money(gap):$"尚差 {Money(gap)}，每天需存 {Money(decimal.Ceiling(gap/days))}";
            goals.Children.Add(CaptionText($"{progress:0.#}%    {goal.Deadline:yyyy-MM-dd} 到期    {tip}",13,gap>0 && days<1?red:muted));
        }
    }

    private void PaymentDetails(Account a,RepaymentPlan plan,decimal amount,DateOnly today)
    {
        var sheet=ToolSheet(a.Name+" · 本金明细",out var body,540);
        body.Children.Add(CaptionText("按未结余额从第一期依次抵扣。利息和手续费另记支出。",13,muted));
        foreach(var p in plan.Schedule(amount))
            body.Children.Add(CaptionText($"{p.Due:yyyy-MM-dd}     本金 {Money(p.Principal)}     "+
                (p.Unpaid==0?"已结清":"未结 "+Money(p.Unpaid)),15,p.Unpaid>0 && p.Due<=today?red:muted));
        sheet.Open();
    }

    private void AnnualReport(DateOnly today)
    {
        var sheet=ToolSheet("年度财务报告",out var body,630);
        int earliest=book.Accounts.Select(a=>a.Start.Year).DefaultIfEmpty(today.Year).Min();
        var years=Enumerable.Range(Math.Min(today.Year,earliest),Math.Max(1,today.Year-earliest+1)).Reverse().ToArray();
        var year=new ComboBox {ItemsSource=years,SelectedItem=years.Contains(reportYear??0)?reportYear:today.Year,Width=120,HorizontalAlignment=HorizontalAlignment.Left};
        body.Children.Add(year);
        var report=new StackPanel();
        body.Children.Add(report);
        void Draw()
        {
            if(year.SelectedItem is not int y) return;
            reportYear=y;
            var stats=Statistics.Calculate(book.Bills,new DateOnly(y,1,1),today,Interval.Month);
            var end=stats.Trend[^1].To;
            var total=Finance.Totals(Finance.Balances(book,end).Values);
            report.Children.Clear();
            string rate=stats.SavingsRate is decimal ratio?ratio.ToString("P1"):"无收入";
            report.Children.Add(CaptionText($"截至 {end:yyyy-MM-dd}    净资产 {Money(total.Net)}    储蓄率 {rate}",16,"#244578",true));
            void Row(string label,string income,string expense,string surplus,bool bold=false)
            {
                var cells=new UniformGrid {Columns=4,Margin=new Thickness(0,5,0,0)};
                foreach(string value in new[]{label,income,expense,surplus}) cells.Children.Add(CaptionText(value,14,bold?"#244578":muted,bold));
                report.Children.Add(cells);
            }
            Row(currency.Unit,"收入","净支出","结余",true);
            foreach(var m in stats.Trend) Row(m.From.Month+" 月",Money(m.Income),Money(m.Net),Money(m.Income-m.Net));
            Row("合计",Money(stats.Income),Money(stats.Net),Money(stats.Surplus),true);
            report.Children.Add(CaptionText($"已扣退款 {Money(stats.Refund)}。借还本金、转账及校准不计收支。",13,muted));
            if(stats.Categories.Length>0)
                report.Children.Add(CaptionText("支出原额前五    "+string.Join("    ",stats.Categories.Take(5).Select(c=>$"{c.Name} {Money(c.Expense)}")),14,muted));
        }
        year.SelectionChanged+=(_,_)=>Draw();
        Draw();
        sheet.Open();
    }
}
