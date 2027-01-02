using EasyCost.Domain;
using EasyCost.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private LedgerTools library=new([],[]);
    private static readonly string[] Expenses=["餐饮","交通","购物","居住","其他支出"];
    private static readonly string[] Incomes=["工资","其他收入"];
    private static readonly string[] Symbols=["food","travel","shop","home","salary","wallet","cash","card","other"];
    private string[] CategoryNames(bool income,string? keep=null)
    {
        var names=library.Categories.Where(c=>c.Income==income && (!c.Hidden || c.Name==keep)).Select(c=>c.Name);
        return (income?Incomes:Expenses).Concat(names).ToArray();
    }
    private void RefreshCategories()
    {
        var selected=ByCategory.SelectedItem as string;
        var names=Expenses.Concat(Incomes).Concat(library.Categories.Select(c=>c.Name)).Append("余额校准").Prepend("全部分类").ToArray();
        ByCategory.ItemsSource=names;
        ByCategory.SelectedItem=selected!=null && names.Contains(selected)?selected:names[0];
    }
    private bool ChangeLibrary(LedgerTools next)
    {
        try
        {
            store.SaveTools(next);
            library=next;
            RefreshCategories();
            UpdateBackupStatus();
            return true;
        }
        catch(Exception ex){Prompt.Show(this,Failure(ex),"保存失败");return false;}
    }

    private string? NewCategory(bool income)
    {
        var sheet=ToolSheet(income?"新增收入分类":"新增支出分类",out var body);
        var name=new TextBox {MaxLength=20};
        body.Children.Add(new TextBlock {Text="分类名称（最多 20 字）"});
        body.Children.Add(name);
        var icons=new ComboBox {ItemsSource=new[]{"餐饮","交通","购物","居住","工作","钱包","现金","银行卡","其他"},SelectedIndex=5};
        var colors=new ComboBox {ItemsSource=new[]{"蓝色","绿色","橙色","粉色","紫色","灰色"},SelectedIndex=0};
        body.Children.Add(new TextBlock { Text="图标和颜色",Margin=new Thickness(0,14,0,4)});
        body.Children.Add(icons);
        body.Children.Add(colors);
        var preview=new Glyph {Width=52,Height=52,Badge=true,Margin=new Thickness(8)};
        body.Children.Add(preview);
        void Draw()=>preview.Symbol=$"custom:{Symbols[icons.SelectedIndex]}:{colors.SelectedIndex}";
        icons.SelectionChanged+=(_,_)=>Draw();
        colors.SelectionChanged+=(_,_)=>Draw();
        Draw();
        var save=ToolButton("保存分类",()=>{
            var label=name.Text.Trim().Normalize();
            if(label.Length==0 || ByCategory.Items.Contains(label) || label is "退款" or "转账" or "转入" or "转出")
            {
                Prompt.Show(this,"请输入新的分类名称，已停用的分类可在分类管理中重新启用。","检查分类");
                return;
            }
            var item=new CategoryOption(label,income,Symbols[icons.SelectedIndex],colors.SelectedIndex);
            if(ChangeLibrary(library with { Categories=[..library.Categories,item] })) sheet.Close(true);
        },true);
        body.Children.Add(save);
        sheet.Loaded+=(_,_)=>name.Focus();
        return sheet.ShowDialog()?name.Text.Trim().Normalize():null;
    }

    private void ManageCategories(object sender,RoutedEventArgs e)
    {
        var sheet=ToolSheet("自定义分类",out var body,488);
        void Render()
        {
            body.Children.Clear();
            foreach(bool income in new[]{false,true})
            {
                body.Children.Add(ToolButton(income?"＋ 新增收入分类":"＋ 新增支出分类",()=>{NewCategory(income);Render();}));
                var list=library.Categories.Where(c=>c.Income==income).ToList();
                foreach(var item in list)
                {
                    var line=new DockPanel();
                    var actions=new StackPanel {Orientation=Orientation.Horizontal};
                    DockPanel.SetDock(actions,Dock.Right);
                    line.Children.Add(actions);
                    void Update(CategoryOption[] items)
                    {
                        if(ChangeLibrary(library with {Categories=items})) Render();
                    }
                    void Move(int step)
                    {
                        var items=library.Categories.ToArray();
                        int a=Array.IndexOf(items,item), b=Array.IndexOf(items,list[list.IndexOf(item)+step]);
                        (items[a],items[b])=(items[b],items[a]);
                        Update(items);
                    }
                    if(item!=list[0]) actions.Children.Add(ToolButton("上移",()=>Move(-1)));
                    if(item!=list[^1]) actions.Children.Add(ToolButton("下移",()=>Move(1)));
                    actions.Children.Add(ToolButton(item.Hidden?"启用":"停用",()=>Update(library.Categories.Select(c=>c==item?c with { Hidden=!c.Hidden }:c).ToArray())));
                    var title=Glyph.Caption($"custom:{item.Icon}:{item.Color}",item.Name);
                    ((TextBlock)title.Children[1]).MaxWidth=165;
                    ((TextBlock)title.Children[1]).TextTrimming=TextTrimming.CharacterEllipsis;
                    line.Children.Add(title);
                    body.Children.Add(line);
                }
            }
            body.Children.Add(new TextBlock {Text="停用后不再出现在新账单中，历史记录和筛选仍会保留。",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.SlateGray});
        }
        Render();
        sheet.ShowDialog();
    }

    private void SavePreset(BillPreset draft)
    {
        var sheet=ToolSheet("保存为模板",out var body);
        var name=new TextBox {MaxLength=30};
        body.Children.Add(new TextBlock {Text="模板名称"});
        body.Children.Add(name);
        body.Children.Add(new TextBlock {Text="保存交易类型、账户、金额、分类及备注。使用时以当天为准，需再次确认保存才会记账。",Margin=new Thickness(0,12,0,8),TextWrapping=TextWrapping.Wrap});
        body.Children.Add(ToolButton("保存模板",()=>{
            var title=name.Text.Trim();
            if(title.Length==0){Prompt.Show(this,"请填写模板名称。");return;}
            var others=library.Templates.Where(t=>!t.Name.Equals(title,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(others.Length!=library.Templates.Length && !Review(this,"覆盖模板",$"确认替换“{title}”？","替换")) return;
            if(ChangeLibrary(library with {Templates=[..others,draft with {Name=title}]})) sheet.Close(true);
        },true));
        sheet.Loaded+=(_,_)=>name.Focus();
        sheet.ShowDialog();
    }

    private void ManageTemplates(object sender,RoutedEventArgs e)=>Presets(null);
    private void Presets(Action<BillPreset>? apply)
    {
        var sheet=ToolSheet("记账模板",out var body,460);
        void Render()
        {
            body.Children.Clear();
            if(library.Templates.Length==0) body.Children.Add(new TextBlock {Text="在“记一笔”中填写常用信息，点击“存为模板”即可创建。",TextWrapping=TextWrapping.Wrap});
            foreach(var item in library.Templates)
            {
                var account=book.Accounts.FirstOrDefault(a=>a.Id==item.Account);
                var valid=account!=null && (!item.Destination.HasValue || book.Accounts.Any(a=>a.Id==item.Destination)) &&
                    (item.Kind==Kind.Transfer || CategoryNames(item.Kind==Kind.Income).Contains(item.Category));
                var line=new DockPanel();
                var del=ToolButton("删除",()=>{
                    if(Review(this,"删除模板",$"删除“{item.Name}”？已保存账单不受影响。","删除",true) &&
                        ChangeLibrary(library with {Templates=library.Templates.Where(t=>t!=item).ToArray()})) Render();
                });
                DockPanel.SetDock(del,Dock.Right);
                line.Children.Add(del);
                if(apply!=null && valid)
                {
                    var use=ToolButton("使用",()=>{apply(item);sheet.Close(true);},true);
                    DockPanel.SetDock(use,Dock.Right);
                    line.Children.Add(use);
                }
                var detail=valid?$"{account!.Name} · {(item.Kind==Kind.Transfer?"转账":item.Category)} · {Money(item.Fen)}":"账户或分类不可用";
                line.Children.Add(new TextBlock {Text=item.Name+"\n"+detail,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2,6,0,6)});
                body.Children.Add(line);
            }
        }
        Render();
        sheet.ShowDialog();
    }
}
