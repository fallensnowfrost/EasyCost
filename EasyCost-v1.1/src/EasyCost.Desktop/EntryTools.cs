using EasyCost.Domain;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private static Button ToolButton(string title,Action click,bool primary=false)
    {
        var button=new Button {Content=title,Tag=title switch {"计算器"=>"calc","用模板"=>"bills","存为模板"=>"backup","保存分类"=>"tag","删除"=>"remove",_=>null},Padding=new Thickness(10,5,10,5),Background=primary?(Brush)Application.Current.FindResource("AccentBrush"):(Brush)Application.Current.FindResource("SoftBrush"),
            Foreground=primary?Brushes.White:(Brush)Application.Current.FindResource("LinkBrush")};
        button.Click+=(_,_)=>click();
        return button;
    }

    private Sheet ToolSheet(string title,out StackPanel body,double width=420)
    {
        var panel=new DockPanel {Margin=new Thickness(18)};
        var head=new DockPanel();
        DockPanel.SetDock(head,Dock.Top);
        var close=new Button {Content="关闭",IsCancel=true};
        DockPanel.SetDock(close,Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock {Text=title,FontSize=19,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        panel.Children.Add(head);
        body=new StackPanel { Margin=new Thickness(0,8,0,0) };
        panel.Children.Add(new ScrollViewer {Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=510});
        return new Sheet(this,title,panel,width);
    }

    private void SelectBank(Action<string> selected)
    {
        var sheet=ToolSheet("选择银行",out var body,524);
        var grid=new UniformGrid {Columns=2};
        body.Children.Add(grid);
        foreach(var bank in BankMarks.Banks.Keys.Prepend("银行卡"))
        {
            var b=ToolButton("",()=>{selected(bank);sheet.Close(true);});
            b.Content=Glyph.Caption(bank,bank=="银行卡"?"通用银行卡":bank);
            grid.Children.Add(b);
        }
        sheet.ShowDialog();
    }

    internal static decimal Calculate(string expression)
    {
        int i=0;
        decimal Number()
        {
            int start=i;
            while(i<expression.Length && (char.IsAsciiDigit(expression[i]) || expression[i]=='.')) i++;
            string value=expression[start..i];
            if(value.Length==0 || value.EndsWith('.') || !MoneyBox.ValidDraft(value))
                throw new ArgumentException("请补全算式，金额最多两位小数。");
            return decimal.Parse(value,CultureInfo.InvariantCulture);
        }
        decimal Product()
        {
            var n=Number();
            while(i<expression.Length && expression[i] is '×' or '÷' or '*' or '/')
            {
                var op=expression[i++];
                var right=Number();
                n=op is '×' or '*'?n*right:n/right;
            }
            return n;
        }
        var result=Product();
        while(i<expression.Length)
        {
            var sign=expression[i++];
            if(sign is not ('+' or '-')) throw new ArgumentException("只支持加减乘除。");
            result+=sign=='+'?Product():-Product();
        }
        result=Math.Round(result,2,MidpointRounding.AwayFromZero);
        if(result<0 || result>long.MaxValue/100m) throw new ArgumentException("结果超出可填金额范围。");
        return result;
    }

    private void Calculator(MoneyBox target)
    {
        var sheet=ToolSheet("金额计算器",out var body,366);
        var input=new TextBox {Text=target.Text=="0.00"?"":target.Text,MaxLength=100,FontFamily=UiFonts.Amount,
            FontSize=22,TextAlignment=TextAlignment.Right,ToolTip="可输入算式，如 12+18+35"};
        var result=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,8,5,8),Foreground=Brushes.SlateGray};
        body.Children.Add(input);
        body.Children.Add(result);
        decimal? Evaluate()
        {
            try
            {
                var n=Calculate(input.Text);
                result.Text="= "+n.ToString("F2",CultureInfo.InvariantCulture);
                return n;
            }
            catch(ArgumentException ex){result.Text=ex.Message;}
            catch(DivideByZeroException){result.Text="除数不能为零。";}
            catch(OverflowException){result.Text="计算结果过大。";}
            return null;
        }
        var grid=new UniformGrid {Columns=4};
        foreach(var key in new[]{"7","8","9","÷","4","5","6","×","1","2","3","-","0",".","退格","+"})
            grid.Children.Add(ToolButton(key,()=>{
                if(key=="退格"){if(input.Text.Length>0) input.Text=input.Text[..^1];}
                else if(input.Text.Length<input.MaxLength) input.Text+=key;
                input.CaretIndex=input.Text.Length;
            }));
        input.TextChanged+=(_,_)=>Evaluate();
        body.Children.Add(grid);
        var footer=new UniformGrid { Columns=2 };
        footer.Children.Add(ToolButton("清空",input.Clear));
        var apply=ToolButton("填入金额",()=>{
            if(Evaluate() is not decimal n) return;
            target.Text=n.ToString("F2",CultureInfo.InvariantCulture);
            sheet.Close(true);
        },true);
        apply.IsDefault=true;
        footer.Children.Add(apply);
        body.Children.Add(footer);
        result.Text="支持加减乘除，结果四舍五入到分。";
        sheet.Loaded+=(_,_)=>{input.Focus();input.CaretIndex=input.Text.Length;};
        sheet.ShowDialog();
    }

    private void AdjustBalance(Account account)
    {
        var sheet=ToolSheet("校准余额",out var body);
        var before=book.Balance(account);
        body.Children.Add(new TextBlock {Text=$"{account.Name}    当前余额  {currency.Symbol} {Money(before)}\n实际余额（{currency.Unit}）",
            LineHeight=26,TextWrapping=TextWrapping.Wrap});
        var actual=new MoneyBox {FontSize=20,FontFamily=UiFonts.Amount};
        body.Children.Add(actual);
        var negative=new CheckBox {Content="实际余额为负数",Margin=new Thickness(0,8,0,8)};
        body.Children.Add(negative);
        body.Children.Add(new TextBlock {Text="仅调整当前余额，不修改期初金额，不计入日常收支。校准记录可在账单中查看和删除。",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.SlateGray});
        var request=Guid.NewGuid();
        body.Children.Add(ToolButton("核对差额",()=>{
            try
            {
                var after=(decimal)Ledger.ParseFen(actual.Text,true)*(negative.IsChecked==true?-1:1);
                var delta=after-before;
                if(delta==0) throw new ArgumentException("余额一致，无需校准。");
                if(Math.Abs(delta)>long.MaxValue) throw new ArgumentException("差额超出单笔金额范围。");
                var note=$"余额校准  {Money(before)} → {Money(after)}";
                if(!Review(this,"确认校准",$"{account.Name}\n{note}\n差额  {Money(delta)} {currency.Unit}","确认校准")) return;
                var now=Now;
                store.Save(new Bill(Guid.NewGuid(),delta>0?Kind.Income:Kind.Expense,(long)Math.Abs(delta),account.Id,null,
                    DateOnly.FromDateTime(now),new TimeOnly(now.Hour,now.Minute),"余额校准",note,default),request);
                sheet.Close(true);
            }
            catch(Exception ex){Prompt.Show(this,Failure(ex),"校准提示");}
        },true));
        sheet.Loaded+=(_,_)=>actual.Focus();
        if(sheet.ShowDialog()) {RefreshCategories();RefreshPage();}
    }
}
