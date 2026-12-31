using EasyCost.Domain;
using EasyCost.Infrastructure;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private void HistoryBalance(Account account)
    {
        var sheet=ToolSheet("历史余额",out var body);
        var date=new DatePicker {DisplayDateStart=account.Start.ToDateTime(TimeOnly.MinValue),
            DisplayDateEnd=Now.Date,SelectedDate=Now.Date,Margin=new Thickness(0,12,0,14)};
        var result=new TextBlock {FontSize=20,TextWrapping=TextWrapping.Wrap};
        void Update()=>result.Text=date.SelectedDate is DateTime d
            ? $"{d:yyyy-MM-dd} 日终   {currency.Symbol} {Money(book.BalanceAt(account,DateOnly.FromDateTime(d)))}"
            : "请选择日期";
        date.SelectedDateChanged+=(_,_)=>Update();
        body.Children.Add(CaptionText(account.Name+" · 包含当日全部流水和余额校准",14,muted));
        body.Children.Add(date);
        body.Children.Add(result);
        Update();
        sheet.Open();
    }

    private string BillSummary(Bill b)
    {
        string AccountLabel(Guid id)=>book.Accounts.FirstOrDefault(a=>a.Id==id)?.Name??"已删除账户";
        var flow=b.Destination is Guid to ? $"转账 {AccountLabel(b.AccountId)} → {AccountLabel(to)}"
            : $"{AccountLabel(b.AccountId)} {BillExport.KindLabel(b)} {b.Category}";
        return $"{b.Day:yyyy-MM-dd} {b.Time:HH:mm}   {flow}   {Money(b.Fen)}   {b.Note}";
    }

    private void OpenBillTools(object sender,RoutedEventArgs e)
    {
        var matches=book.Query(start,end,filter,kindFilter,categoryFilter,keyword).ToArray();
        var sheet=ToolSheet("账单工具",out var body,510);
        body.Children.Add(CaptionText($"当前已应用的筛选共 {matches.Length} 笔，包含所有分页。导出的文件未加密，请妥善保存。",14,muted));
        var actions=new WrapPanel {Margin=new Thickness(0,12,0,12)};
        body.Children.Add(actions);
        void Action(string label,System.Action run,bool enabled)
        {
            var button=ToolButton(label,()=>PlanAction(run));
            button.IsEnabled=enabled;
            actions.Children.Add(button);
        }
        Action("导出 Excel",()=>Export(true),matches.Length>0);
        Action("导出 CSV",()=>Export(false),matches.Length>0);
        Action("批量改分类",()=>{sheet.Close();EditCategories(matches);},matches.Any(b=>!b.IsAdjustment && b.Kind!=Kind.Transfer));
        body.Children.Add(CaptionText("回收站包含全部已删除账单，不受上方筛选限制。",14,muted));
        body.Children.Add(ToolButton("打开回收站",()=>PlanAction(()=>{sheet.Close();OpenTrash();})));
        sheet.Open();

        void Export(bool excel)
        {
            var ext=excel?"xlsx":"csv";
            var picker=new SaveFileDialog {FileName=$"简账-{Now:yyyyMMdd-HHmmss}.{ext}",
                Filter=excel?"Excel 工作簿|*.xlsx":"CSV 文件|*.csv",DefaultExt="."+ext};
            if(picker.ShowDialog(this)!=true) return;
            BillExport.Save(picker.FileName,book,matches,excel);
            Prompt.Show(this,$"已导出 {matches.Length} 笔账单。");
        }
    }

    private void OpenTrash()
    {
        var deleted=store.DeletedBills();
        var sheet=ToolSheet($"回收站 · {deleted.Length} 笔",out var body,620);
        body.Children.Add(CaptionText(deleted.Length==0?"暂无已删除账单。":"按删除时间倒序排列。原账户已删除时无法恢复。",14,muted));
        if(deleted.Length>0)
        {
            var list=new ListBox {ItemsSource=deleted.Select(BillSummary).ToArray(),Height=300};
            body.Children.Add(list);
            var restore=ToolButton("恢复所选账单",()=>PlanAction(()=>{
                if(list.SelectedIndex<0) return;
                var bill=deleted[list.SelectedIndex];
                if(!Review(this,"确认恢复",BillSummary(bill)+"\n将重新计入账户余额及统计。","恢复")) return;
                store.RestoreBill(bill.Id,bill.Version);
                sheet.Close(true);
                RefreshPage();
                Prompt.Show(this,"已恢复账单，当前筛选可能不包含该记录。");
            }),true);
            restore.IsEnabled=false;
            list.SelectionChanged+=(_,_)=>restore.IsEnabled=list.SelectedIndex>=0;
            body.Children.Add(restore);
        }
        sheet.Open();
    }

    private void EditCategories(Bill[] matches)
    {
        var sheet=ToolSheet("批量改分类",out var body,620);
        var group=new ComboBox {ItemsSource=new[]{"支出与退款","收入"},SelectedIndex=0};
        var category=new ComboBox {Margin=new Thickness(0,8,0,8)};
        var list=new ListBox {SelectionMode=SelectionMode.Multiple,Height=245};
        Bill[] options=[];
        void Update()
        {
            bool income=group.SelectedIndex==1;
            options=matches.Where(b=>b.Kind!=Kind.Transfer && !b.IsAdjustment && (b.Kind==Kind.Income)==income).ToArray();
            category.ItemsSource=CategoryNames(income);
            category.SelectedIndex=0;
            list.ItemsSource=options.Select((b,i)=>$"{i+1}   {BillSummary(b)}").ToArray();
        }
        group.SelectionChanged+=(_,_)=>Update();
        Update();
        body.Children.Add(CaptionText("选择收支类型及目标分类，点击要修改的账单。转账和校准不参与。",14,muted));
        body.Children.Add(group);
        body.Children.Add(category);
        body.Children.Add(list);
        var buttons=new WrapPanel();
        buttons.Children.Add(ToolButton("全选",list.SelectAll));
        buttons.Children.Add(ToolButton("清空选择",list.UnselectAll));
        var save=ToolButton("确认修改",()=>PlanAction(()=>{
            var selected=list.SelectedItems.Cast<string>().ToHashSet();
            var chosen=options.Where((b,i)=>selected.Contains((string)list.Items[i]) && b.Category!=category.Text).ToArray();
            if(chosen.Length==0) throw new ArgumentException("请选择需要更改分类的账单。");
            if(!Review(this,"确认批量修改",$"将 {chosen.Length} 笔账单改为「{category.Text}」。修改前会创建备份。","修改")) return;
            store.Backup();
            store.Recategorize(chosen,category.Text);
            sheet.Close(true);
            RefreshPage();
        }),true);
        buttons.Children.Add(save);
        body.Children.Add(buttons);
        sheet.Open();
    }
}
