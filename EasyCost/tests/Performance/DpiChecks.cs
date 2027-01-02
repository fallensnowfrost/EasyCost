using EasyCost.Desktop;
using EasyCost.Infrastructure;
using EasyCost.Domain;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Documents;
using System.Windows.Threading;
using System.Windows.Media.Imaging;

static class DpiChecks
{
    static IEnumerable<T> All<T>(DependencyObject root) where T:DependencyObject
    {
        if(root is T item) yield return item;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var child in All<T>(VisualTreeHelper.GetChild(root,i))) yield return child;
    }

    static void Render(FrameworkElement element,string name,int scale,int width,int height,params string[] expected)
    {
        var dpi=scale/100d;
        var root=new Border {Background=name.EndsWith("-preview")?new SolidColorBrush(Color.FromRgb(245,246,248)):Brushes.White,UseLayoutRounding=true,Child=element};
        TextElement.SetFontFamily(root,UiFonts.Body);
        TextElement.SetFontWeight(root,UiFonts.Normal);
        TextElement.SetFontSize(root,14);
        VisualTreeHelper.SetRootDpi(root,new DpiScale(dpi,dpi));
        root.Measure(new Size(width,height));
        root.Arrange(new Rect(0,0,width,height));
        root.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(()=>{},DispatcherPriority.ContextIdle);
        root.UpdateLayout();

        foreach(var text in All<TextBlock>(root).Where(t=>t.ActualWidth>0 && !string.IsNullOrWhiteSpace(t.Text)))
            if(!text.FontFamily.Equals(UiFonts.Body))
                throw new Exception($"{name} 文本未使用 MiSans: {text.Text[..Math.Min(20,text.Text.Length)]} ({text.FontFamily})");
        foreach(var control in All<Control>(root).Where(c=>c.ActualWidth>0 && c is TextBox or PasswordBox or ComboBox or Button or DatePicker))
            if(!control.FontFamily.Equals(UiFonts.Body))
                throw new Exception($"{name} 控件未使用 MiSans: {control.GetType().Name} {control.Name} ({control.FontFamily})");
        var bitmap=new RenderTargetBitmap((int)(width*dpi),(int)(height*dpi),96*dpi,96*dpi,PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory("artifacts/qa");
        using(var stream=File.Create($"artifacts/qa/{name}-{scale}.png")) encoder.Save(stream);
        foreach(string label in expected)
        {
            var text=All<TextBlock>(root).FirstOrDefault(x=>x.Text==label && x.ActualWidth>0);
            if(text==null) throw new Exception($"{name} 缺少 {label}");
            var origin=text.TranslatePoint(new Point(),root);
            var needed=new FormattedText(label,text.Language.GetSpecificCulture(),FlowDirection.LeftToRight,
                new Typeface(text.FontFamily,text.FontStyle,text.FontWeight,text.FontStretch),text.FontSize,Brushes.Black,dpi);
            for(DependencyObject? parent=text;parent!=null;parent=VisualTreeHelper.GetParent(parent))
            {
                if(parent is DataGridCell cell && cell.ActualWidth<needed.Width+5)
                    throw new Exception($"单元格裁切 {label} {cell.ActualWidth} / {needed.Width}");
            }
            if(origin.X<0 || origin.Y<0 || origin.X+text.ActualWidth>width+1 ||
                origin.Y+text.ActualHeight>height+1 || text.ActualWidth+2<needed.Width)
                throw new Exception($"{name} {label} 被裁切 {origin} {text.RenderSize} {needed.Width}");
        }
        Console.WriteLine($"PASS {name} {scale}% {bitmap.PixelWidth}×{bitmap.PixelHeight}");
    }
    private static void CheckBillTools(DateOnly day)
    {
        var db=new LedgerStore(Path.Combine(Path.GetTempPath(),"EC-bill-ui-"+Guid.NewGuid(),"Data","ledger.db"));
        var account=new Account(Guid.NewGuid(),"日常账户",day.AddDays(-1),200000,"银行卡");
        db.Add(account);
        var bill=new Bill(Guid.NewGuid(),Kind.Expense,3850,account.Id,null,account.Start,null,"餐饮","工作午餐",default);
        var image=new BillFile("餐费小票.png",Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
        db.SaveWithFiles(bill,Guid.NewGuid(),0,"差旅 报销",[image]);
        db.Save(bill with {Id=Guid.NewGuid(),Note="早餐"},Guid.NewGuid());
        var w=new MainWindow(db);
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Press(string name)=>Click((Button)w.FindName(name));
        ((ListBox)w.FindName("Nav")).SelectedIndex=1;
        ((ComboBox)w.FindName("ByTag")).SelectedItem="差旅";
        Press("RunSearch");
        var grid=(DataGrid)w.FindName("Rows");
        if(grid.Items.Count!=1) throw new Exception("界面标签筛选错误");
        grid.SelectedIndex=0;
        var view=(FrameworkElement)w.Content;
        w.Content=null;
        Render(view,"tagged-bills",100,1140,800,"复制","隐藏账本","附件 1   #差旅  #报销   工作午餐");
        void Layout(FrameworkElement panel)
        {
            panel.Measure(new Size(440,720));
            panel.Arrange(new Rect(0,0,440,720));
            panel.UpdateLayout();
        }
        var detail=w.SelectedDetail();
        Layout(detail);
        Click(All<Button>(detail).Single(b=>b.Content as string=="查看附件（1）"));
        var filePanel=(FrameworkElement)w.ActiveSheet!.Content;
        Layout(filePanel);
        Click(All<Button>(filePanel).Single(b=>b.Content as string=="预览"));
        if(w.ActiveSheet?.Title!="图片预览") throw new Exception("图片预览未打开");
        w.ActiveSheet.Close();
        w.ActiveSheet!.Close();
        Press("CopySelected");
        var editor=w.ActiveSheet??throw new Exception("未打开复制账单");
        var fields=(FrameworkElement)editor.Content;
        Layout(fields);
        var labels=All<TextBox>(fields).Single(t=>t.Name=="BillTags");
        if(labels.Text!="差旅 报销" || db.Book.Bills.Count!=2) throw new Exception("复制草稿标签或保存时机错误");
        labels.Text="差旅 通勤";
        Press("PrivacyToggle");
        if(((Grid)w.FindName("PrivacyCover")).Visibility!=Visibility.Visible ||
            ((Grid)w.FindName("Layers")).Visibility!=Visibility.Hidden ||
            ((DockPanel)w.FindName("Workspace")).Visibility!=Visibility.Hidden) throw new Exception("隐私遮挡失败");
        Press("RevealBook");
        if(w.ActiveSheet!=editor || labels.Text!="差旅 通勤") throw new Exception("隐藏后草稿丢失");
        Click(All<Button>(fields).Single(b=>b.Content as string=="保存"));
        var book=new LedgerStore(db.DataFile).Book;
        var copy=book.Bills.Single(b=>b.Day==day);
        if(copy.Id==bill.Id || copy.Note!=bill.Note || copy.Fen!=bill.Fen || copy.Tags!="差旅 通勤" ||
            copy.AttachmentCount!=0 || book.Find(bill.Id) is not {Tags:"差旅 报销",AttachmentCount:1})
            throw new Exception("复制结果错误");
        w.Close();
        Console.WriteLine("PASS 账单标签、附件预览、复制与隐私遮挡");
    }

    private static void CheckCancellation(LedgerStore db)
    {
        var old=db.Book.Bills.Single();
        var account=db.Book.Accounts.Single();
        var balance=db.Book.Balance(account);
        var w=new MainWindow(db);
        var prompts=new List<(string Title,string Text)>();
        w.ConfirmPreview=(title,text)=>{ prompts.Add((title,text));return false; };
        var edit=w.BuildEditor(false,old);
        var fields=(FrameworkElement)edit.Content;
        fields.Measure(new Size(440,650));
        fields.Arrange(new Rect(0,0,440,650));
        fields.UpdateLayout();
        var amount=All<TextBox>(fields).Single(t=>t.FontSize==20);
        amount.Text="99.99";
        All<Button>(fields).Single(b=>b.Content as string=="保存").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(prompts.Count!=1 || prompts[0].Title!="余额预览" || !prompts[0].Text.Contains("99.99") ||
            amount.Text!="99.99" || edit.Tag!=null) throw new Exception("取消编辑未保留草稿");
        edit.Close();
        var rows=(DataGrid)w.FindName("Rows");
        rows.SelectedIndex=0;
        ((Button)w.FindName("DeleteSelected")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var result=new LedgerStore(db.DataFile).Book;
        if(prompts.Count!=2 || prompts[1].Title!="删除账单" || result.Bills.Single()!=old ||
            result.Balance(account)!=balance || db.Book.Bills.Single()!=old)
            throw new Exception("取消后账单或余额已变化");
        Console.WriteLine("PASS PRD 11 取消金额修改、取消删除，重开后记录及余额未变");
        w.Close();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr hwnd,IntPtr region);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool PtInRegion(IntPtr region,int x,int y);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

    internal static void WalletUi()
    {
        var app=new App(testMode:true){ ShutdownMode=ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var store=new LedgerStore(Path.Combine(Path.GetTempPath(),"EC-wallet-ui-"+Guid.NewGuid(),"Data","ledger.db"));
        var owner=new MainWindow(store);
        owner.Width=1100;
        owner.Height=800;
        owner.Show();
        void Idle()=>owner.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        Idle();
        var handle=new System.Windows.Interop.WindowInteropHelper(owner).Handle;
        var region=CreateRectRgn(0,0,1,1);
        try
        {
            int shape=GetWindowRgn(handle,region);
            Console.WriteLine($"Window region {shape}");
            if(shape!=3 || PtInRegion(region,0,0) || !PtInRegion(region,30,30)) throw new Exception("缺少窗口圆角");
        }
        finally {DeleteObject(region);}
        void Click(Sheet dialog,string label)=>All<Button>(dialog).First(b=>b.Content as string==label)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void TryAdd(int type,string name,string? warning)
        {
            ((Button)owner.FindName("AddAccount")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Idle();
            var edit=owner.ActiveSheet!;
            if(edit.Title!="添加账户" || app.Windows.Count!=1) throw new Exception("账户未在主窗内打开");
            Console.WriteLine("add "+type+" "+warning);
            {
                All<ComboBox>(edit).Single().SelectedIndex=type;
                var field=All<TextBox>(edit).First(b=>b is not MoneyBox);
                field.Text=name;
                if(warning!=null) edit.Dispatcher.InvokeAsync(()=>{
                    var prompt=owner.ActiveSheet!;
                    if(owner.OwnedWindows.Count!=0 || prompt.Title!=warning) throw new Exception(prompt.Title);
                    if(warning=="账户已存在") prompt.Close(); else Click(prompt,"继续添加");
                },DispatcherPriority.ApplicationIdle);
                Click(edit,"保存");
                if(owner.ActiveSheet==edit)
                {
                    edit.Dispatcher.InvokeAsync(()=>Click(owner.ActiveSheet!,"放弃修改"),DispatcherPriority.ApplicationIdle);
                    edit.Close();
                }
            }
            Idle();
            if(owner.ActiveSheet!=null) throw new Exception("未关闭 "+owner.ActiveSheet.Title);
        }
        TryAdd(1,"",null);
        TryAdd(2,"",null);
        TryAdd(1,"","账户已存在");
        TryAdd(2,"旅行","已有同类账户");
        if(!store.Book.Accounts.Select(a=>a.Name).SequenceEqual(new[]{"微信","支付宝","旅行"})) throw new Exception("钱包新增失败");
        var add=(Button)owner.FindName("QuickAdd");
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Idle();
        var bill=owner.ActiveSheet!;
        if(bill.Title!="记一笔" || app.Windows.Count!=1) throw new Exception("记账未在主窗内打开");
        var bitmap=new RenderTargetBitmap((int)owner.ActualWidth,(int)owner.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(owner);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var file=File.Create("artifacts/qa/drawer-100.png")) png.Save(file);
        Console.WriteLine("date");
        var picker=All<WheelPicker>(bill).First();
        owner.Dispatcher.InvokeAsync(()=>{
            if(owner.ActiveSheet?.Title!="选择日期" || app.Windows.Count!=1) throw new Exception("日期选择出现新窗");
            Click(owner.ActiveSheet,"确定");
        },DispatcherPriority.ApplicationIdle);
        ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(picker)
            .GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)!).Invoke();
        Idle();
        if(owner.ActiveSheet!=bill) throw new Exception("日期未返回编辑器");
        All<ComboBox>(bill).First().SelectedIndex=1;
        All<MoneyBox>(bill).Single().Text="6.50";
        Console.WriteLine("save");
        Click(bill,"保存");
        Idle();
        if(owner.ActiveSheet!=null || store.Book.Bills.Single().Fen!=650) throw new Exception("记账保存失败");
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Idle();
        Click(owner.ActiveSheet!,"取消");
        Idle();
        if(owner.ActiveSheet!=null || app.Windows.Count!=1) throw new Exception("取消未返回主页面");
        var cards=(System.Windows.Controls.Primitives.UniformGrid)owner.FindName("Cards");
        if(cards.Children.Count!=3) throw new Exception("账户卡片未更新");
        ((Button)cards.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Idle();
        var rows=(DataGrid)owner.FindName("Rows");
        if(rows.Items.Count!=1 || ((ListBox)owner.FindName("Nav")).SelectedIndex!=1) throw new Exception("卡片未打开流水");
        rows.SelectedIndex=0;
        Idle();
        if(!((StackPanel)owner.FindName("RowActions")).IsVisible) throw new Exception("操作未显示");
        void Respond(string expected,Action<Sheet> response)=>owner.Dispatcher.InvokeAsync(()=>{
            if(owner.ActiveSheet?.Title!=expected) throw new Exception("预期 "+expected+" 实际 "+owner.ActiveSheet?.Title);
            response(owner.ActiveSheet);
        },DispatcherPriority.ApplicationIdle);
        ((Button)owner.FindName("AddAccount")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Idle();
        var bankEdit=owner.ActiveSheet!;
        Respond("选择银行",sheet=>All<Button>(sheet).Single(b=>b.Content is StackPanel && All<TextBlock>(b).Any(t=>t.Text=="中国建设银行"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        All<Button>(bankEdit).Single(b=>b.Content is StackPanel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click(bankEdit,"保存");
        Idle();
        if(store.Book.Accounts.Last().Name!="中国建设银行") throw new Exception("选银行失败");
        Console.WriteLine("PASS 选择银行及空名保存");
        var nav=(ListBox)owner.FindName("Nav");
        nav.SelectedIndex=0;
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Idle();
        var entry=owner.ActiveSheet!;
        Respond("金额计算器",sheet=>{
            All<TextBox>(sheet).Single().Text="1+2*2";
            Click(sheet,"填入金额");
        });
        Click(entry,"计算器");
        if(All<MoneyBox>(entry).Single().Text!="5.00") throw new Exception("金额未填入");
        Respond("新增支出分类",sheet=>{
            All<TextBox>(sheet).Single().Text="咖啡";
            Click(sheet,"保存分类");
        });
        Click(entry,"＋ 分类");
        Respond("保存为模板",sheet=>{
            All<TextBox>(sheet).Single().Text="早咖啡";
            Click(sheet,"保存模板");
        });
        Click(entry,"存为模板");
        All<MoneyBox>(entry).Single().Text="";
        Respond("记账模板",sheet=>Click(sheet,"使用"));
        Click(entry,"用模板");
        if(store.Book.Bills.Count!=1 || All<MoneyBox>(entry).Single().Text!="5.00") throw new Exception("模板应用错误");
        Click(entry,"保存");
        Idle();
        if(!store.Book.Bills.Any(b=>b.Category=="咖啡" && b.Fen==500)) throw new Exception("自定义分类未入账");
        Console.WriteLine("PASS 金额计算、分类新增、存为模板、模板套用及保存");
        nav.SelectedIndex=3;
        Idle();
        Respond("校准余额",sheet=>{
            All<MoneyBox>(sheet).Single().Text="20.50";
            Respond("确认校准",confirm=>Click(confirm,"确认校准"));
            Click(sheet,"核对差额");
        });
        All<Button>(owner).First(b=>b.Content as string=="校准余额").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Idle();
        if(store.Book.Balance(store.Book.Accounts[0])!=2050 || store.Book.Bills.Count!=3) throw new Exception("余额校准失败");
        Console.WriteLine("PASS 余额校准及调整流水");
        nav.SelectedIndex=4;
        Idle();
        void OpenPlan(string text)
        {
            All<Button>(owner).Single(b=>b.Content as string==text).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Idle();
        }
        OpenPlan("设置预算");
        All<MoneyBox>(owner.ActiveSheet!).Single().Text="2000";
        Click(owner.ActiveSheet!,"保存");
        Idle();
        if(store.LoadPlans().Limits.Single().Fen!=200000) throw new Exception("预算保存失败");
        OpenPlan("新增周期账单");
        All<TextBox>(owner.ActiveSheet!).First(t=>t.MaxLength==40).Text="固定订阅";
        All<MoneyBox>(owner.ActiveSheet!).Single().Text="5.50";
        All<CheckBox>(owner.ActiveSheet!).Single().IsChecked=true;
        Click(owner.ActiveSheet!,"保存");
        Idle();
        if(store.Book.Bills.Count(b=>b.Note=="固定订阅")!=1) throw new Exception("自动记账失败");
        Console.WriteLine("PASS 真实窗口保存预算、创建周期规则与当日自动记账");
        owner.Close();
        Console.WriteLine("PASS 账户卡片、筛选流水、选中操作");
        Console.WriteLine("PASS 钱包空名称、重名提示、放弃修改、同类确认后新增");
    }

    public static void Run()
    {
        var app=new App(testMode:true) {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.DispatcherUnhandledException+=(_,e)=>{Console.WriteLine(e.Exception);Environment.Exit(3);};
        app.InitializeComponent();
        foreach(var (weight,style) in new[]{(UiFonts.Normal,"regular"),(UiFonts.Medium,"medium"),
            (UiFonts.SemiBold,"semibold"),(UiFonts.Bold,"bold")})
        {
            var face=new Typeface(UiFonts.Body,FontStyles.Normal,weight,FontStretches.Normal);
            if(!face.TryGetGlyphTypeface(out var font) || !font.FamilyNames.Values.Contains("MiSans") ||
                font.FontUri.Scheme!="pack" || !font.FontUri.AbsolutePath.EndsWith($"misans-{style}.ttf",StringComparison.OrdinalIgnoreCase)
                || "简账￥金额0123456789".Any(c=>!font.CharacterToGlyphMap.ContainsKey(c)))
                throw new Exception($"未从应用资源加载 MiSans {weight} {font?.FontUri}");
            Console.WriteLine($"PASS MiSans {weight} {font.FontUri}");
        }
        var db=new LedgerStore(Path.Combine(Path.GetTempPath(),"EC-DPI-"+Guid.NewGuid(),"Data","ledger.db"));
        var day=DateOnly.FromDateTime(DateTime.Today);
        var bank=new Account(Guid.NewGuid(),"测试银行卡 · 1234",day,9000000000000000000,"银行卡");
        db.Add(bank);
        db.Save(new Bill(Guid.NewGuid(),Kind.Expense,1234567890123456,bank.Id,null,day,null,"餐饮",
            new string('长',500),default),Guid.NewGuid());
        CheckCancellation(db);
        CheckBillTools(day);
        var icons=new System.Windows.Controls.Primitives.UniformGrid {Columns=4,Background=Brushes.White};
        foreach(var code in BankMarks.Banks.Keys)
        {
            if(app.TryFindResource("bank."+code) is not Drawing drawing || drawing.Bounds.IsEmpty)
                throw new Exception("银行资源缺失 "+code);
            var row=Glyph.Caption(code,code);
            row.Margin=new Thickness(8);
            ((Glyph)row.Children[0]).Width=((Glyph)row.Children[0]).Height=46;
            icons.Children.Add(row);
        }
        Render(icons,"banks",100,860,350,"中国工商银行","中国建设银行","招商银行");
        if(MainWindow.Calculate("12+18+35")!=65 || MainWindow.Calculate("20-3×4+1÷8")!=8.13m)
            throw new Exception("金额计算失败");
        try {MainWindow.Calculate("2/0");throw new Exception("除数校验失败");}catch(DivideByZeroException){}
        if(BankMarks.For(bank with {Name="工行 · 8787"})!="中国工商银行") throw new Exception("银行识别");
        Console.WriteLine("PASS 银行矢量资源、简称、金额计算优先级、除零、舍入");
        var demo=new LedgerStore(Path.Combine(Path.GetTempPath(),"EC-list-"+Guid.NewGuid(),"Data","ledger.db"),seedWallets:true);
        var wallet=demo.Book.Accounts[0];
        var ali=demo.Book.Accounts[1];
        demo.ChangeAccount(wallet with {Start=day.AddDays(-1)});
        demo.ChangeAccount(ali with {Start=day.AddDays(-1)});
        void Example(Kind kind,long money,Account account,string category,string note,Guid? destination=null)
        {
            var minutes=(int)DateTime.Now.TimeOfDay.TotalMinutes;
            TimeOnly? stamp=minutes<10 || category=="交通"?null:TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(Math.Min(minutes,category switch {
                "工资"=>485,"餐饮"=>754,"购物"=>645,_=>539})));
            demo.Save(new Bill(Guid.NewGuid(),kind,money,account.Id,destination,day.Day>1 && kind is (Kind.Transfer or Kind.Income)?day.AddDays(-1):day,stamp,category,note,default),Guid.NewGuid());
        }
        Example(Kind.Income,1250000,ali,"工资","");
        Example(Kind.Transfer,150000,ali,"","",wallet.Id);
        Example(Kind.Expense,2600,wallet,"交通","地铁月票");
        Example(Kind.Expense,38900,ali,"购物","");
        Example(Kind.Expense,3650,wallet,"餐饮","午餐");
        foreach(bool billsPage in new[]{false,true})
        {
            var example=new MainWindow(demo);
            var nav=(ListBox)example.FindName("Nav");
            if(nav.Items.Cast<ListBoxItem>().Any(x=>x.ToolTip!=null)) throw new Exception("重复导航提示");
            if(billsPage) nav.SelectedIndex=1;
            var view=(FrameworkElement)example.Content;
            example.Content=null;
            Render(view,billsPage?"bills-preview":"home-preview",100,1240,850,"午餐","地铁月票","−36.50","+12,500.00");
            var table=All<DataGrid>(view).Single();
            if(table.Items.Groups?.Count!=(day.Day>1?2:1)) throw new Exception("日期分组错误");
            if(All<ScrollViewer>(table).First().ScrollableWidth>0) throw new Exception("意外横向滚动");
            var actions=All<StackPanel>(view).Single(x=>x.Name=="RowActions");
            if(actions.Visibility!=Visibility.Collapsed) throw new Exception("未选中时显示操作");
            table.SelectedIndex=0;
            if(billsPage) Render(Prompt.Frame(example.SelectedDetail()),"detail-preview",100,466,510,"账单详情","交易日期");
            view.UpdateLayout();
            if(actions.Visibility!=Visibility.Visible) throw new Exception("选中账单后未显示操作");
            if(table.Columns.Count!=4 || table.Columns.Any(c=>c.Header as string=="备注")) throw new Exception("多余备注列");
            var cells=All<TextBlock>(table).Where(t=>t.Text is "−36.50" or "−389.00" or "+12,500.00" or "1,500.00" or "−26.00").ToArray();
            var edges=cells.Select(t=>t.TranslatePoint(new Point(t.ActualWidth,0),table).X).ToArray();
            if(cells.Length!=5 || edges.Max()-edges.Min()>1 || cells.Any(t=>t.Typography.NumeralAlignment!=FontNumeralAlignment.Tabular))
                throw new Exception("金额未对齐");
            example.Close();
        }
        var stats=new MainWindow(demo);
        ((ListBox)stats.FindName("Nav")).SelectedIndex=2;
        var statsView=(FrameworkElement)stats.Content;
        stats.Content=null;
        Render(statsView,"stats-preview",100,1240,862,"收支趋势","支出分类","储蓄率");
        foreach(var (tab,tabLabel,file) in new[]{("日历","消费日历","calendar"),("排行","单笔支出前十","ranking"),("资产","资产趋势","assets")})
        {
            var pageTest=new MainWindow(demo);
            ((ListBox)pageTest.FindName("Nav")).SelectedIndex=2;
            var body=(StackPanel)pageTest.FindName("StatsBody");
            var tabs=(WrapPanel)body.Children[0];
            tabs.Children.OfType<Button>().Single(x=>x.Content as string==tab).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var content=(FrameworkElement)pageTest.Content;
            pageTest.Content=null;
            Render(content,file+"-preview",100,1100,880,tabLabel);
            if(tab=="日历")
            {
                tabs.Children.OfType<ComboBox>().First().SelectedIndex=1;
                var filters=(WrapPanel)body.Children[0];
                filters.Children.OfType<ComboBox>().Last().SelectedItem="餐饮";
                content.UpdateLayout();
                var tile=All<Button>(body).Single(b=>b.ToolTip is string tip && tip.Contains("支出原额 36.50"));
                tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(((DataGrid)pageTest.FindName("Rows")).Items.Count!=1 ||
                    ((ComboBox)pageTest.FindName("ByAccount")).SelectedIndex!=1 ||
                    ((ComboBox)pageTest.FindName("ByCategory")).SelectedItem as string!="餐饮")
                    throw new Exception("日历组合筛选联动失败");
            }
            if(tab=="排行")
            {
                All<Button>(body).First(b=>b.Content is DockPanel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(((DataGrid)pageTest.FindName("Rows")).SelectedItem==null) throw new Exception("排行定位失败");
            }
            pageTest.Close();
        }
        var shopping=All<Button>(statsView).Single(b=>b.ToolTip is string tip && tip.StartsWith("购物  "));
        shopping.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(((DataGrid)stats.FindName("Rows")).Items.Count!=1 || ((ComboBox)stats.FindName("ByCategory")).SelectedItem as string!="购物")
            throw new Exception("统计分类跳转错误");
        stats.Close();
        demo.SavePlans(new([new Budget(day.AddDays(1-day.Day),"",300000),new Budget(day.AddDays(1-day.Day),"餐饮",90000)],
            [new StandingOrder(Guid.NewGuid(),wallet.Id,"每月订阅",Kind.Expense,2500,"其他支出",day,day.Day,false)]));
        foreach(var themeIndex in new[]{0,3})
        {
            var planner=new MainWindow(demo);
            ((ComboBox)planner.FindName("Appearance")).SelectedIndex=themeIndex;
            ((ListBox)planner.FindName("Nav")).SelectedIndex=4;
            var plannerView=(FrameworkElement)planner.Content;
            planner.Content=null;
            Render(plannerView,themeIndex==0?"plans-preview":"dark-preview",100,1110,800,"周期账单与还款提醒","设置预算");
            ((ComboBox)planner.FindName("Appearance")).SelectedIndex=0;
            planner.Close();
        }
        var financeDb=new LedgerStore(Path.Combine(Path.GetTempPath(),"EC-finance-ui-"+Guid.NewGuid(),"Data","ledger.db"));
        var savings=new Account(Guid.NewGuid(),"旅行储蓄",day,820000,"银行卡");
        financeDb.Add(savings);
        financeDb.Add(new(Guid.NewGuid(),"现金",day,10000,"现金"));
        financeDb.OpenFinance(new(Guid.NewGuid(),"日常消费卡",day,0,"信用卡"),135000,2000000,day.Day,null,0,day,"");
        financeDb.OpenFinance(new(Guid.NewGuid(),"相机",day,0,"分期"),360000,0,0,null,12,day.AddMonths(1),"购物");
        financeDb.SavePlans(financeDb.LoadPlans() with {Goals=[new(savings.Id,"旅行基金",1200000,day.AddMonths(6))]});
        foreach(var scale in new[]{100,125,150})
        {
            var finance=new MainWindow(financeDb);
            finance.AdaptWidth(scale==100?1140:860);
            var notice=(Button)finance.FindName("FinanceNotice");
            if(notice.Visibility!=Visibility.Visible) throw new Exception("信用核对日提醒缺失");
            notice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var view=(FrameworkElement)finance.Content;
            finance.Content=null;
            Render(view,"finance",scale,scale==100?1140:860,840,"总资产","总负债","净资产","储蓄目标","年度报告","信用账户与借贷");
            foreach(var financeAction in new[]{"新增信用账户","借入或借出","分期消费","新增储蓄目标","额度","还款","期次","管理","年度报告"})
            {
                var btn=All<Button>(view).First(b=>b.Content as string==financeAction);
                btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var sheet=finance.ActiveSheet??throw new Exception(financeAction+" 未打开");
                var panel=(FrameworkElement)sheet.Content;
                panel.Measure(new Size(620,600));
                panel.Arrange(new Rect(0,0,620,600));
                if(financeAction=="年度报告" && !All<TextBlock>(panel).Any(t=>t.Text=="3,600.00"))
                    throw new Exception("年度分期支出错误");
                sheet.Close();
            }
            finance.Close();
        }
        var pass=Guid.NewGuid().ToString();
        demo.Protect(pass);
        var secure=new MainWindow(demo);
        ((Button)secure.FindName("ProtectButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var screen=(Grid)secure.FindName("LockScreen");
        var passwordPanel=(StackPanel)screen.Children[0];
        var unlock=passwordPanel.Children.OfType<Button>().Single();
        var field=passwordPanel.Children.OfType<PasswordBox>().Single();
        field.Password="bad";
        unlock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(screen.Visibility!=Visibility.Visible || ((DockPanel)secure.FindName("Workspace")).Visibility!=Visibility.Hidden)
            throw new Exception("锁屏保护失败");
        field.Password=pass;
        unlock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(screen.Visibility!=Visibility.Collapsed) throw new Exception("解锁失败");
        Console.WriteLine("PASS 锁屏、拒绝错误密码和解锁");
        secure.Close();
        var localClock=new RegionClock();
        var temp=Path.Combine(Path.GetTempPath(),"EC-region-"+Guid.NewGuid(),"Data","ledger.db");
        var prefs=new MainWindow(new LedgerStore(temp,localClock));
        var next=(Button)prefs.FindName("NextMonth");
        var prev=(Button)prefs.FindName("PreviousMonth");
        var month=(Button)prefs.FindName("Month");
        var label=month.Content;
        if(next.IsEnabled || next.FocusVisualStyle!=null) throw new Exception("下月状态或虚线");
        next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!Equals(label,month.Content)) throw new Exception("进入未来月份");
        prev.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!next.IsEnabled) throw new Exception("不能返回本月");
        next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!Equals(label,month.Content) || next.IsEnabled) throw new Exception("本月边界");
        if(MainWindow.WalletName("微信零钱")!="微信" || MainWindow.WalletName("支付宝余额")!="支付宝" || MainWindow.WalletName("银行卡")!=null)
            throw new Exception("钱包默认名");
        ((ComboBox)prefs.FindName("CurrencyChoice")).SelectedIndex=1;
        ((CheckBox)prefs.FindName("AutoSyncTime")).IsChecked=false;
        var zones=(ComboBox)prefs.FindName("ZoneChoice");
        zones.SelectedItem=zones.Items.Cast<TimeZoneInfo>().First(z=>z.Id=="Pacific Standard Time");
        ((Button)prefs.FindName("SaveRegion")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        prefs.Close();
        var reopened=new MainWindow(new LedgerStore(temp,new RegionClock()));
        if(((CheckBox)reopened.FindName("AutoSyncTime")).IsChecked!=false ||
            ((ComboBox)reopened.FindName("CurrencyChoice")).SelectedIndex!=1 ||
            ((TimeZoneInfo)((ComboBox)reopened.FindName("ZoneChoice")).SelectedItem).Id!="Pacific Standard Time" ||
            !((TextBlock)reopened.FindName("BalanceCaption")).Text.Contains("美元")) throw new Exception("地区保存");
        var region=(Border)reopened.FindName("RegionCard");
        ((Panel)region.Parent).Children.Remove(region);
        Render(region,"region",100,740,285,"保存设置","立即校时","货币与所在地");
        reopened.Close();
        Console.WriteLine("PASS 月份边界、虚线、钱包、地区与货币重开");
        var box = new MoneyBox {Text="12.34"};
        box.Select(3,2);
        foreach(var text in new[]{"56","5元","567","5.1"," 5"})
        {
            var paste=new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText,text),false,DataFormats.UnicodeText);
            box.RaiseEvent(paste);
            if(paste.CommandCancelled!=(text!="56")) throw new Exception("粘贴校验 "+text);
        }
        if(!box.CanInsert("56") || box.CanInsert("789") || box.CanInsert("元")) throw new Exception("金额替换");
        foreach(var invalid in new[]{"1元","1e3","1.234","1..","-1","1\n","１","92233720368547758.08"})
        {
            box.Text=invalid;
            if(box.Text!="12.34") throw new Exception("金额输入 "+invalid);
        }
        var limit=new DateTime(2025,3,12);
        var test=new WheelPanel(false,new DateTime(2024,1,31),limit,false);
        var wheels=All<WheelColumn>(test).ToArray();
        var scroll=new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,-120)
            { RoutedEvent=UIElement.MouseWheelEvent };
        wheels[1].RaiseEvent(scroll);
        if(!scroll.Handled) throw new Exception("滚轮事件");
        if(test.Current!=new DateTime(2024,2,29)) throw new Exception("闰年");
        wheels[0].Move(1,false);
        if(test.Current!=new DateTime(2025,2,28)) throw new Exception("平年");
        wheels[1].Move(1,false);
        wheels[2].Move(1,false);
        if(test.Current!=limit) throw new Exception("日期上限");
        var clock=new WheelPanel(true,limit,limit,true);
        foreach(var wheel in All<WheelColumn>(clock)) wheel.Move(-1,false);
        if(clock.Current.TimeOfDay!=new TimeSpan(23,59,0)) throw new Exception("时间循环");
        DateTime? selected=limit;
        clock.Accept=d=>selected=d;
        void Click(string caption)=>All<Button>(clock).Single(b=>b.Content as string==caption)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click("取消");
        if(selected!=limit) throw new Exception("取消改变时间");
        Click("确定");
        if(selected!=clock.Current) throw new Exception("时间未确认");
        Click("不填时间");
        if(selected!=null) throw new Exception("未清空时间");
        Console.WriteLine("PASS 金额限制、选区替换、闰年、月底、日期上限、时间循环");
        foreach(int scale in new[]{100,125,150})
        {
            Render(Prompt.Frame(MainWindow.ReviewBody("尚未保存的内容将丢失。","放弃修改",true,"放弃修改？","继续编辑")),"discard",scale,456,214,"继续编辑","放弃修改");
            var walletDb=new LedgerStore(Path.Combine(Path.GetTempPath(),"EC-accounts-"+Guid.NewGuid(),"Data","ledger.db"),seedWallets:true);
            var wallets=new MainWindow(walletDb);
            Console.WriteLine("检查账户页 "+scale);
            ((ListBox)wallets.FindName("Nav")).SelectedIndex=3;
            var walletPage=(FrameworkElement)wallets.Content;
            wallets.Content=null;
            Console.WriteLine("渲染账户页 "+scale);
            Render(walletPage,"wallets",scale,960,640,"删除账户","编辑账户");
            var remove=All<Button>(walletPage).First(b=>b.Content as string=="删除账户");
            wallets.ConfirmPreview=(title,text)=>false;
            remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(walletDb.Book.Accounts.Count!=2) throw new Exception("取消删除账户失败");
            wallets.ConfirmPreview=(title,text)=>title=="删除账户" && text.Contains("微信") && text.Contains("总余额");
            remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(walletDb.Book.Accounts.Single().Name!="支付宝") throw new Exception("确认删除账户失败");
            wallets.Close();
            var settings=new MainWindow(db);
            settings.LoadKeys();
            ((ListBox)settings.FindName("Nav")).SelectedIndex=5;
            var settingsPage=(FrameworkElement)settings.Content;
            settings.Content=null;
            Render(settingsPage,"settings",scale,1120,800,"账本与备份","总开关","程序内","全局");
            var toggles=All<CheckBox>(settingsPage).Where(c=>c.Template.FindName("Track",c)!=null).ToArray();
            if(toggles.Length!=5 || !toggles.Any(c=>c.Name=="AutoSyncTime"))
                throw new Exception("开关样式缺失");
            settings.Close();
            Render(new WheelPanel(false,new DateTime(2024,3,15),limit,false),"date-wheel",scale,338,360,"选择日期","2024年","03月","15日");
            Render(new WheelPanel(true,limit.AddHours(10).AddMinutes(30),limit,true),"time-wheel",scale,338,360,"选择时间","10时","30分","不填时间");
            var w=new MainWindow(db);
            var content=(FrameworkElement)w.Content;
            content.DataContext=w;
            w.AdaptWidth(860);
            w.Content=null;
            Render(content,"home",scale,860,600,"−12,345,678,901,234.56","餐饮","时间");
            var bills=new MainWindow(db);
            ((ListBox)bills.FindName("Nav")).SelectedIndex=1;
            var page=(FrameworkElement)bills.Content;
            bills.Content=null;
            Render(page,"filters",scale,1180,720,"全部类型","全部分类","查询");
            bills.Close();
            var editor=w.BuildEditor(false,db.Book.Bills.Single());
            var fields=(FrameworkElement)editor.Content;
            editor.Content=null;
            Render(fields,"editor",scale,430,470,"取消","保存","金额（元）");
            var kind=All<ComboBox>(fields).First();
            var menu=(Border)kind.Template.FindName("Menu",kind);
            var popup=(System.Windows.Controls.Primitives.Popup)kind.Template.FindName("PART_Popup",kind);
            popup.Child=null;
            Render(menu,"dropdown",scale,392,174,"支出","收入","转账","退款");
            if(!All<ComboBoxItem>(menu).Any(i=>i.IsSelected && i.Template.FindName("Check",i) is FrameworkElement {Visibility:Visibility.Visible}))
                throw new Exception("下拉列表缺少选中标记");
            var account=w.BuildEditor(true);
            var accountFields=(FrameworkElement)account.Content;
            account.Content=null;
            Render(accountFields,"account",scale,430,450,"账户名称","账户类型","期初日期");
            account.Close();
            var full=w.BuildEditor(false,db.Book.Bills.Single());
            var fullFields=(FrameworkElement)full.Content;
            full.Content=null;
            Render(fullFields,"editor-full",scale,430,740,"支出","测试银行卡 · 1234","餐饮","备注");
            full.Close();
            Render(MainWindow.ReviewBody("原账    12,345,678,901,234.56 元\n"+new string('长',2500),"确认保存",false),
                "confirm",scale,480,350,"取消","确认保存");
            editor.Close();
            w.Close();
        }
    }
}
