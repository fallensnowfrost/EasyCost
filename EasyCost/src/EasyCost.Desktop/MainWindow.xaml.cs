using EasyCost.Domain;
using EasyCost.Infrastructure;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Globalization;

namespace EasyCost.Desktop;

public partial class MainWindow : Window
{
    private readonly LedgerStore store;
    private Ledger book => store.Book;
    private static string Failure(Exception error) => error switch
    {
        ArgumentException => error.Message,
        UnauthorizedAccessException => "无法访问文件，请检查目录权限。",
        InvalidDataException or FormatException => "账本格式或数据校验失败。",
        Microsoft.Data.Sqlite.SqliteException {SqliteErrorCode:5} => "账本正忙，请稍后重试。",
        Microsoft.Data.Sqlite.SqliteException {SqliteErrorCode:13} => "磁盘空间不足。",
        _ => "操作失败，请检查账本、备份文件及磁盘空间。"
    };

    private DateOnly month;
    private Guid? filter;
    private record Row(Bill Bill, string When, string Label, string Flow, string Note, string Amount, string Color)
    {
        public required DailyGroup Group {get;init;}
        public string TimeLabel=>Bill.Time?.ToString("HH:mm")??"—";
        public Visibility NoteVisibility=>ShowWhen(!string.IsNullOrWhiteSpace(Note));
        public string NotePreview=>Note.Trim().Replace('\r',' ').Replace('\n',' ');
        public required string Icon {get;init;}
    }
    private static string Money(decimal fen) => (fen/100).ToString("N2",CultureInfo.InvariantCulture);
    private string NameOf(Guid id) => book.Accounts.First(a=>a.Id==id).Name;

    private void MinimizeApp(object sender,RoutedEventArgs e)=>SystemCommands.MinimizeWindow(this);
    private void CloseApp(object sender,RoutedEventArgs e)=>Close();
    private void ToggleSize(object sender,RoutedEventArgs e)
    {
        if(WindowState==WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    public MainWindow(LedgerStore store)
    {
        this.store=store;
        InitializeComponent();
        InitRegion();
        StateChanged+=(_,_)=>SizeIcon.Data=System.Windows.Media.Geometry.Parse(WindowState==WindowState.Maximized
            ?"M1,4 H9 V12 H1 Z M4,4 V1 H12 V9 H9":"M1,1 H11 V11 H1 Z");
        AppVersion.Text=$"简账 EasyCost    {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
        Loaded+=(_,_)=>InitShortcuts();
        store.AllowUnprotectedWrite=()=>{
            UpdateBackupStatus();
            var owner=this;
            return Prompt.Show(owner,store.BackupProblem+"\n本次没有可用的自动备份。仍要继续本次写入吗？",
                "自动备份失败",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
        };
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeChanged+=(_,_)=>AdaptWidth(ActualWidth);
        ByKind.ItemsSource=new[]{"全部类型","支出","收入","转账","退款"};
        library=store.LoadTools();
        RefreshCategories();
        InitPlus();
        Nav.SelectedIndex=0;
        RefreshPage();
    }

    internal void AdaptWidth(double width)
    {
        bool narrow=width<1000;
        Rail.Width=narrow?64:184;
        Nav.Tag=narrow?"compact":"wide";
        Brand.Visibility=English.Visibility=ShowWhen(!narrow && (ActualHeight==0 || ActualHeight>=650));
        QuickAdd.Content=narrow?"":"记一笔";

    }

    private void RefreshBalances()
    {
        Total.Text = Money(book.Accounts.Sum(book.Balance));
        Cards.Children.Clear();
        AddAccountCards();
        PreviousMonth.IsEnabled=month>DateOnly.MinValue;
        NextMonth.IsEnabled=month<ThisMonth;
        Month.Content = month.ToString("yyyy 年 MM 月");
        var (income,net) = book.Summary(month);
        var (expense,refund,transfers)=book.Breakdown(month);
        IncomeTotal.Text=Money(income);
        NetTotal.Text=Money(net);
        SurplusTotal.Text=Money(income-net);
        ExpenseTotal.Text=Money(expense);
        RefundTotal.Text=Money(refund);
        TransferTotal.Text=Money(transfers);
    }

    private const int PageSize=100;
    private List<Bill> results=new();
    private int pageIndex;
    private int TotalPages=>Math.Max(1,(results.Count+PageSize-1)/PageSize);
    private void PageBack(object sender,RoutedEventArgs args)=>RenderPage(pageIndex-1);
    private void PageForward(object sender,RoutedEventArgs args)=>RenderPage(pageIndex+1);
    private void JumpPage(object sender,System.Windows.Input.KeyEventArgs e)
    {
        if(e.Key!=System.Windows.Input.Key.Enter) return;
        e.Handled=true;
        if(int.TryParse(PageNumber.Text,out var n) && n>=1 && n<=TotalPages) RenderPage(n-1);
        else PageNumber.Text=(pageIndex+1).ToString();
    }

    private void RefreshPage(Guid? focus=null,bool keepPage=false)
    {
        UpdateBackupStatus();
        if(SwitchPage()) { results.Clear();return; }
        if(!AllBills) RefreshBalances();
        var matches=AllBills ? MatchingBills()
            : book.Bills.Where(b=>b.Day.Year==month.Year && b.Day.Month==month.Month);
        results=matches.ToList();
        daily=DailyTotals(results);
        int index=focus.HasValue?results.FindIndex(b=>b.Id==focus):-1;
        RenderPage(index>=0?index/PageSize:keepPage?pageIndex:0,focus);
    }

    private void RenderPage(int page,Guid? focus=null)
    {
        pageIndex=Math.Clamp(page,0,TotalPages-1);
        Pager.Visibility=ShowWhen(TotalPages>1);
        BackPage.IsEnabled=pageIndex>0;
        ForwardPage.IsEnabled=pageIndex+1<TotalPages;
        PageNumber.Text=(pageIndex+1).ToString();
        PagesTotal.Text=$"/ {TotalPages}";
        int offset=pageIndex*PageSize;
        DateOnly? continuation=offset>0 && results[offset-1].Day==results[offset].Day?results[offset].Day:null;
        var rows = results.Skip(offset).Take(PageSize).Select(b=>
        {
            var flow = NameOf(b.AccountId);
            if (b.Destination is Guid dest) flow += " → " + NameOf(dest);
            var (label,sign,color) = b.Kind switch
            {
                Kind.Expense => (b.Category,"−","#BC3838"),
                Kind.Income => (b.Category,"+","#137353"),
                Kind.Refund => ("退款 · "+b.Category,"+","#137353"),
                _ => (filter==null?"转账":filter==b.AccountId?"转出":"转入","","#1856B8")
            };
            return new Row(b,b.Day.ToString("yyyy-MM-dd")+"   "+(b.Time?.ToString("HH:mm")??"时间未填"),
                label,flow,BillSubtitle(b),sign+Money(b.Fen),darkMode?ThemeBrush(color).ToString():color) {
                    Icon=b.Kind==Kind.Refund?"退款":library.Categories.FirstOrDefault(c=>c.Name==b.Category) is {} custom
                        ? $"custom:{custom.Icon}:{custom.Color}" : label,
                    Group=continuation==b.Day ? daily[b.Day] with { Caption=daily[b.Day].Caption+" · 续" } : daily[b.Day]
                };
        }).ToList();
        // Explicitly reserve the widest formatted value before WPF virtualizes the rows.
        var face=new System.Windows.Media.Typeface(UiFonts.Amount,Rows.FontStyle,UiFonts.SemiBold,Rows.FontStretch);
        double ppd=System.Windows.Media.VisualTreeHelper.GetDpi(Rows).PixelsPerDip;
        double required=rows.Select(r=>new System.Windows.Media.FormattedText(r.Amount,
            CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,16,
            System.Windows.Media.Brushes.Black,ppd).WidthIncludingTrailingWhitespace).DefaultIfEmpty(0).Max();
        var amounts=Rows.Columns[^1];
        amounts.MinWidth=Math.Max(150,Math.Ceiling(required)+32);
        amounts.Width=new DataGridLength(amounts.MinWidth);
        var view=new System.Windows.Data.ListCollectionView(rows);
        view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(Row.Group)));
        Rows.ItemsSource=view;
        var selected=rows.FirstOrDefault(r=>r.Bill.Id==focus);
        Rows.SelectedItem=selected;
        if(selected!=null) Rows.ScrollIntoView(selected);
        CountLabel.Text=$"共 {results.Count} 笔";
        Empty.Visibility = rows.Count==0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Content = book.Accounts.Count==0 ? "添加第一个账户" : AllBills && book.Bills.Any() ? "没有匹配账单，清空筛选" : AllBills?"还没有账单，记一笔":"本月还没有账单，记一笔";
    }

    private void ShowActions(object sender,SelectionChangedEventArgs args)
    {
        RowActions.Visibility=ShowWhen(Rows.SelectedItem is Row);
        CopySelected.IsEnabled=Rows.SelectedItem is Row {Bill.IsAdjustment:false};
    }

    private void CopyBill(object sender,RoutedEventArgs args)
    {
        if(Rows.SelectedItem is Row {Bill.IsAdjustment:false} row) OpenEditor(false,duplicate:row.Bill);
    }

    private void CurrentMonth(object sender,RoutedEventArgs args)
    {
        var today=DateOnly.FromDateTime(Now.Date);
        month=today.AddDays(1-today.Day);
        RefreshPage();
    }

    private void Licenses(object sender,RoutedEventArgs args)
    {
        using var source=typeof(MainWindow).Assembly.GetManifestResourceStream("EasyCost.Notices")!;
        using var reader=new StreamReader(source);
        using var license=typeof(MainWindow).Assembly.GetManifestResourceStream("EasyCost.License")!;
        using var terms=new StreamReader(license);
        Review(this,"软件许可","简账 EasyCost · GPL-3.0-only（仅限自有代码）\n"+
            "源码与声明 https://github.com/fallensnowfrost/EasyCost\n\n"+
            terms.ReadToEnd()+"\n\n第三方许可\n"+reader.ReadToEnd(),null);
    }

    private void Prev(object s,RoutedEventArgs e) { if(month>DateOnly.MinValue) month=month.AddMonths(-1); RefreshPage(); }
    private void Next(object s,RoutedEventArgs e) { if(month<ThisMonth) month=month.AddMonths(1); RefreshPage(); }
    private void NewAccount(object s,RoutedEventArgs e) => OpenEditor(true);
    private void NewBill(object s,RoutedEventArgs e) => OpenEditor(book.Accounts.Count==0);
    private void Edit(object s,RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Row row) return;
        if(row.Bill.IsAdjustment){Prompt.Show(this,"校准记录不可直接编辑。如需修正，请在账户页重新校准或删除这条记录。","余额校准");return;}
        OpenEditor(false,row.Bill);
    }
    private void Delete(object s,RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Row row) return;
        if (!Review(this,"删除账单",Preview(row.Bill,null,out _)+"\n整本恢复也会影响其他交易。","确认删除",true)) return;
        try { store.Save(row.Bill,Guid.NewGuid(),row.Bill.Version,true); }
        catch(Exception ex) { Prompt.Show(this,Failure(ex),"删除失败"); return; }
        RefreshPage(keepPage:true);
    }

    private void OpenEditor(bool account, Bill? old=null, Account? editing=null,Bill? duplicate=null)
    {
        if(ActiveSheet!=null) return;
        Sheet dialog;
        try {dialog=BuildEditor(account,old,editing,duplicate);}
        catch(Exception ex){Prompt.Show(this,Failure(ex));return;}
        dialog.Saved=()=>RefreshPage(dialog.Tag as Guid?,keepPage:true);
        dialog.Open();
    }

    internal static string? WalletName(string? type)=>type switch {"微信零钱"=>"微信","支付宝余额"=>"支付宝",_=>null};
    internal Sheet BuildEditor(bool account,Bill? old=null,Account? editing=null,Bill? duplicate=null)
    {
        var seed=old??duplicate;
        var form=new StackPanel {Margin=new Thickness(22,6,22,8)};
        var layout=new DockPanel();
        var footer=new StackPanel {Margin=new Thickness(18,0,18,12)};
        DockPanel.SetDock(footer,Dock.Bottom);
        layout.Children.Add(footer);
        layout.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var dialog=new Sheet(this,editing!=null?"编辑账户":account?"添加账户":duplicate!=null?"复制账单":old==null?"记一笔":"编辑账单",layout,440,true);
        if(duplicate!=null) form.Children.Add(CaptionText("已填入原账单内容。日期设为今天，不复制附件。保存后新增一笔。",13,muted));
        TextBlock Field(string title, Control control)
        {
            var caption = new TextBlock { Text=title, Margin=new Thickness(0,10,0,4) };
            form.Children.Add(caption);
            control.MinHeight=38;
            control.VerticalContentAlignment=VerticalAlignment.Center;
            form.Children.Add(control);
            return caption;
        }
        var name=new TextBox { Text=editing?.Name??"" };
        var kind=new ComboBox { ItemsSource=new[]{"支出","收入","转账","退款"},SelectedIndex=(int)(seed?.Kind??Kind.Expense) };
        var accountType=new ComboBox { ItemsSource=new[]{"银行卡","微信零钱","支付宝余额","现金","其他"},SelectedIndex=0 };
        if(editing!=null && Finance.IsManaged(editing.Type))
        {
            accountType.ItemsSource=new[]{"银行卡",editing.Type};
            accountType.IsEnabled=false;
        }
        string bank=editing==null?"银行卡":BankMarks.For(editing);
        if(!BankMarks.Banks.ContainsKey(bank)) bank="银行卡";
        if(editing!=null) accountType.SelectedItem=BankMarks.Banks.ContainsKey(editing.Type)?"银行卡":editing.Type;
        if(account)
        {
            var caption=Field("账户名称",name);
            Field("账户类型",accountType);
            var choose=new Button {Background=System.Windows.Media.Brushes.AliceBlue,Margin=new Thickness(0,4,0,0)};
            form.Children.Add(choose);
            void Hint()
            {
                bool card=accountType.SelectedIndex==0;
                choose.Visibility=ShowWhen(card);
                choose.Content=Glyph.Caption(bank,bank=="银行卡"?"选择银行 · 通用银行卡":bank);
                var fallback=card && bank!="银行卡"?bank:WalletName(accountType.SelectedItem as string);
                caption.Text=fallback==null?"账户名称":$"账户名称（留空默认使用“{fallback}”）";
            }
            choose.Click+=(_,_)=>SelectBank(selected=>{bank=selected;Hint();});
            accountType.SelectionChanged+=(_,_)=>Hint();
            Hint();
        }
        else Field("交易类型",kind);
        var amount=new MoneyBox { Text=seed!=null?(seed.Fen/100m).ToString("F2",CultureInfo.InvariantCulture):account?"0.00":"", FontSize=20, FontFamily=UiFonts.Amount };
        bool locked=editing!=null && store.HasHistory(editing.Id);
        if(editing!=null) amount.Text=(editing.Opening/100m).ToString("F2",CultureInfo.InvariantCulture);
        amount.IsReadOnly=locked;
        Field(locked?"期初余额（已有流水，金额已锁定）":account?$"期初余额（{currency.Unit}）":$"金额（{currency.Unit}）",amount);
        var tools=new WrapPanel {Margin=new Thickness(-4,1,0,0)};
        if(!locked) tools.Children.Add(ToolButton("计算器",()=>Calculator(amount)));
        form.Children.Add(tools);
        var date=new WheelPicker { Now=()=>Now, Latest=locked?editing!.Start.ToDateTime(TimeOnly.MinValue):Now.Date, SelectedDate=editing?.Start.ToDateTime(TimeOnly.MinValue)??old?.Day.ToDateTime(TimeOnly.MinValue)??Now.Date };
        Field(account?"期初日期":"交易日期",date);
        var time=new WheelPicker { Now=()=>Now,Clock=true, Optional=true, Hint="时间未填", SelectedDate=old==null?Now:old.Time is TimeOnly t?Now.Date.Add(t.ToTimeSpan()):null};
        var note=new TextBox { Text=seed?.Note??"" };
        var tags=new TextBox {Text=seed?.Tags??"",Name="BillTags"};
        var files=old==null?new List<BillFile>():store.FilesFor(old).ToList();
        int changes=0;
        ComboBox Picker(Guid? selected) => new() { ItemsSource=book.Accounts, DisplayMemberPath="Name",SelectedValuePath="Id",
            SelectedValue=selected??book.Accounts.FirstOrDefault()?.Id };
        var source=Picker(seed?.AccountId??filter);
        var target=Picker(seed?.Destination??book.Accounts.FirstOrDefault(a=>a.Id!=(Guid?)source.SelectedValue)?.Id);
        var category=new ComboBox();
        if(!account)
        {
            var dates=new System.Windows.Controls.Primitives.UniformGrid {Columns=3,Margin=new Thickness(-4,2,-4,0)};
            foreach(var (label,offset) in new[]{("今天",0),("昨天",-1),("前天",-2)})
            {
                var preset=new Button {Content=label,Padding=new Thickness(6,4,6,4),MinHeight=30,
                    Background=System.Windows.Media.Brushes.AliceBlue};
                preset.Click+=(_,_)=>date.SelectedDate=Now.Date.AddDays(offset);
                dates.Children.Add(preset);
            }
            form.Children.Add(dates);
            Field("交易时间（选填）",time);
            var from=Field("账户",source);
            var to=Field("转入账户",target);
            var cat=Field("分类",category);
            Field("备注",note);
            Field("标签（用空格或逗号分隔）",tags);
            AddFileEditor(form,tags,files,()=>changes++);
            void Switch()
            {
                bool transfer=kind.SelectedIndex==2;
                from.Text=transfer?"转出账户":"账户";
                to.Visibility=target.Visibility=transfer?Visibility.Visible:Visibility.Collapsed;
                cat.Visibility=category.Visibility=transfer?Visibility.Collapsed:Visibility.Visible;
                category.ItemsSource=CategoryNames(kind.SelectedIndex==1,seed?.Category);
                category.SelectedIndex=0;
            }
            Switch();
            if(seed!=null && seed.Kind!=Kind.Transfer) category.SelectedItem=seed.Category;
            kind.SelectionChanged+=(_,_)=>Switch();
            var create=ToolButton("＋ 分类",()=>{
                var added=NewCategory(kind.SelectedIndex==1);
                if(added!=null){Switch();category.SelectedItem=added;}
            });
            tools.Children.Add(create);
            create.Visibility=cat.Visibility;
            kind.SelectionChanged+=(_,_)=>create.Visibility=cat.Visibility;
            if(old==null) tools.Children.Add(ToolButton("用模板",()=>Presets(item=>{
                kind.SelectedIndex=(int)item.Kind;
                source.SelectedValue=item.Account;
                if(item.Destination!=null) target.SelectedValue=item.Destination;
                if(item.Kind!=Kind.Transfer) category.SelectedItem=item.Category;
                amount.Text=(item.Fen/100m).ToString("F2",CultureInfo.InvariantCulture);
                date.SelectedDate=Now.Date;
                time.SelectedDate=Now;
                note.Text=item.Note;
            })));
            tools.Children.Add(ToolButton("存为模板",()=>{
                try
                {
                    var fen=Ledger.ParseFen(amount.Text);
                    if(source.SelectedValue is not Guid id) throw new ArgumentException("请先选择账户。");
                    bool transfer=kind.SelectedIndex==2;
                    if(transfer && (target.SelectedValue is not Guid dest || dest==id)) throw new ArgumentException("请选择两个不同账户。");
                    SavePreset(new("",(Kind)kind.SelectedIndex,fen,id,transfer?(Guid?)target.SelectedValue:null,
                        transfer?"":(string)category.SelectedItem,note.Text));
                }
                catch(Exception ex){Prompt.Show(this,Failure(ex),"模板提示");}
            }));
        }
        var error=new TextBlock { Foreground=System.Windows.Media.Brushes.Firebrick, TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,4) };
        footer.Children.Add(error);
        var submit=new Button { Content="保存", IsDefault=true,Background=System.Windows.Media.Brushes.RoyalBlue,Foreground=System.Windows.Media.Brushes.White };
        var buttons=new System.Windows.Controls.Primitives.UniformGrid {Columns=2};
        var cancel=new Button {Content="取消",IsCancel=true};
        buttons.Children.Add(cancel);
        buttons.Children.Add(submit);
        footer.Children.Add(buttons);
        dialog.PreviewKeyDown+=(_,e)=>{
            if(Match(e)!="save") return;
            e.Handled=true;
            submit.Focus();
            submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        var request=Guid.NewGuid();
        submit.Click+=(_,_)=>{
            if(!submit.IsEnabled) return;
            submit.IsEnabled=false;
            submit.Content="正在保存…";
            try
            {
                long fen=Ledger.ParseFen(amount.Text,account);
                var day=DateOnly.FromDateTime(date.SelectedDate??throw new ArgumentException("请选择日期。"));
                if(account)
                {
                    var typeName=accountType.SelectedIndex==0?bank:(string)accountType.SelectedItem;
                    var wallet=WalletName(typeName);
                    var accountName=string.IsNullOrWhiteSpace(name.Text)?wallet??(BankMarks.Banks.ContainsKey(typeName)?typeName:""):name.Text.Trim();
                    if(editing==null && wallet!=null && book.Accounts.Any(a=>a.Type==typeName || a.Name==wallet || a.Name==typeName))
                    {
                        if(book.Accounts.Any(a=>a.Name==accountName))
                        {
                            Prompt.Show(this,$"已有名为“{accountName}”的账户。要添加另一个{wallet}账户，请填写不同的名称。","账户已存在");
                            name.Focus();
                            return;
                        }
                        if(!Review(this,"已有同类账户",$"已存在{wallet}账户。仍要新增“{accountName}”吗？","继续添加")) return;
                    }
                    var item=new Account(editing?.Id??Guid.NewGuid(),accountName,day,fen,typeName);
                    if(editing==null) store.Add(item);
                    else
                    {
                        if(locked && day<editing.Start && Prompt.Show(this,
                            "请确认原期初金额同样适用于新日期。如果已包含待补交易，请勿重复入账。确认提前？",
                            "提前期初日期",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
                        store.ChangeAccount(item);
                    }
                }
                else
                {
                    TimeOnly? minute=time.SelectedDate is DateTime picked ? new TimeOnly(picked.Hour,picked.Minute) : null;
                    var type=(Kind)kind.SelectedIndex;
                    if(source.SelectedValue is not Guid id) throw new ArgumentException("请选择账户。");
                    var bill=new Bill(old?.Id??Guid.NewGuid(),type,fen,id,type==Kind.Transfer?(Guid?)target.SelectedValue:null,
                        day,minute,type==Kind.Transfer?"":(string)category.SelectedItem,note.Text,old?.CreatedUtc??store.Clock.GetUtcNow().UtcDateTime);
                    string preview=Preview(old,bill,out bool negative);
                    if(old!=null || type==Kind.Refund || negative)
                    {
                        if(type==Kind.Refund) preview+="\n请核对原消费和退款金额。";
                        if(!Review(this,"余额预览",preview,"确认保存")) return;
                    }
                    store.SaveWithFiles(bill,request,old?.Version??0,tags.Text,files);
                    dialog.Tag=bill.Id;
                    if(!AllBills)
                    {
                        month=day.AddDays(1-day.Day);
                        Nav.SelectedIndex=0;
                    }
                    else if(!MatchingBills().Any(b=>b.Id==bill.Id) &&
                        Prompt.Show(this,"已保存，当前筛选条件下不可见。清空筛选查看？","保存成功",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                    {
                        filter=null;
                        ResetSearch();
                    }
                }
                dialog.Close(true);
            }
            catch(Exception ex) { error.Text=Failure(ex); }
            finally { submit.IsEnabled=true;submit.Content="保存"; }
        };
        string[] Values() => [name.Text,bank,accountType.SelectedIndex.ToString(),kind.SelectedIndex.ToString(),amount.Text,date.SelectedDate?.ToString("yyyy-MM-dd")??"",time.SelectedDate?.ToString("HH:mm")??"",
            source.SelectedIndex.ToString(),target.SelectedIndex.ToString(),category.SelectedIndex.ToString(),note.Text,tags.Text,changes.ToString()];
        var initial=Values();
        dialog.AllowCancel=()=>initial.SequenceEqual(Values()) ||
            Prompt.Show(this,"放弃尚未保存的修改？","简账",MessageBoxButton.YesNo,
                MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        dialog.Loaded+=(_,_)=>(account?name:amount).Focus();
        return dialog;
    }
}
