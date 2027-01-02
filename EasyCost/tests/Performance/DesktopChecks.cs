using EasyCost.Desktop;
using EasyCost.Infrastructure;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

static class DesktopChecks
{
    public static void Run(LedgerStore store)
    {
        var app=new App(testMode:true);
        app.InitializeComponent();
        var window=new MainWindow(store);
        T Get<T>(string name) where T:class => (T)window.FindName(name);
        var grid=Get<DataGrid>("Rows");
        var nav=Get<ListBox>("Nav");
        void Click(string name) => Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Check(bool ok,string label)
        {
            if(!ok) throw new Exception("WPF 检查失败 "+label);
            Console.WriteLine("PASS "+label);
        }
        void Layout()
        {
            ((FrameworkElement)window.Content).Measure(new Size(1280,800));
            ((FrameworkElement)window.Content).Arrange(new Rect(0,0,1280,800));
            ((FrameworkElement)window.Content).UpdateLayout();
        }
        void Timed(string label, Action action)
        {
            var time=Stopwatch.StartNew();
            action();
            Layout();
            time.Stop();
            Console.WriteLine($"{label} {time.Elapsed.TotalMilliseconds:F1} ms");
            if(time.ElapsedMilliseconds>=1000) Environment.ExitCode=1;
        }
        Layout();
        Timed("WPF 切换账单并布局",()=>nav.SelectedIndex=1);
        Check(grid.Items.Count==100 && Get<TextBlock>("PagesTotal").Text=="/ 501","首页 100 笔，501 页");
        var first=grid.Items[0];
        MainWindow.DailyGroup GroupAt(int index)=>(MainWindow.DailyGroup)((System.Windows.Data.CollectionViewGroup)grid.Items.Groups![index]).Name;
        var lastGroup=GroupAt(grid.Items.Groups!.Count-1);
        Click("ForwardPage");
        Layout();
        Check(GroupAt(0).Caption==lastGroup.Caption+" · 续" && GroupAt(0).Summary==lastGroup.Summary,"跨页同日小计保持一致");
        Check(Get<TextBox>("PageNumber").Text=="2" && !grid.Items.Contains(first),"下一页无重复首笔");
        Click("BackPage");
        Check(grid.Items.Contains(first),"上一页定位一致");
        var keyword=Get<TextBox>("Keyword");
        keyword.Text="午餐";
        Get<ComboBox>("ByKind").SelectedIndex=1;
        Get<ComboBox>("ByCategory").SelectedIndex=1;
        Get<ComboBox>("ByAccount").SelectedIndex=1;
        Get<WheelPicker>("Start").SelectedDate=new DateTime(2021,1,1);
        Get<WheelPicker>("End").SelectedDate=new DateTime(2021,3,31);
        Timed("WPF 组合筛选并布局",()=>Click("RunSearch"));
        Check(Get<TextBlock>("CountLabel").Text=="共 600 笔","界面筛选匹配独立计算");
        var seen=new HashSet<object>();
        for(int i=1;i<=6;i++)
        {
            if(i!=1) Click("ForwardPage");
            foreach(var row in grid.Items) if(!seen.Add(row)) throw new Exception("重复行");
        }
        Check(!Get<Button>("ForwardPage").IsEnabled && seen.Count==600,"筛选末页不重复");
        keyword.Text="无匹配备注";
        Click("RunSearch");
        Check(grid.Items.Count==0 && Get<StackPanel>("Pager").Visibility==Visibility.Collapsed,"零结果隐藏分页");
        Click("ResetFilters");
        Check(grid.Items.Count==100 && Get<TextBox>("PageNumber").Text=="1","清空筛选回到第一页");
        for(int i=1;i<=500;i++) Click("ForwardPage");
        Check(grid.Items.Count==12 && !Get<Button>("ForwardPage").IsEnabled,"第 501 页剩余 12 笔");
        window.Close();
    }
}
