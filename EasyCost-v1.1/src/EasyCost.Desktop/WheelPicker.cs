using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EasyCost.Desktop;

public sealed class WheelPicker : Button
{
    private DateTime? value;
    internal Func<DateTime> Now {get;set;}=()=>DateTime.Now;
    public bool Clock { get; init; }
    public bool Optional { get; init; }
    public DateTime? Latest { get; init; }
    public string Hint { get; set; } = "选择日期";
    public DateTime? SelectedDate
    {
        get => value;
        set { this.value = value; UpdateLabel(); }
    }

    public WheelPicker()
    {
        SetResourceReference(StyleProperty, "PickerField");
        Margin = new Thickness(0);
        Loaded += (_,_) => UpdateLabel();
    }

    private void UpdateLabel()
    {
        var label = value?.ToString(Clock ? "HH:mm" : "yyyy-MM-dd") ?? Hint;
        Content = label;
        Tag = Clock ? "clock" : "date";
        AutomationProperties.SetName(this, label);
    }

    protected override void OnClick()
    {
        base.OnClick();
        var panel = new WheelPanel(Clock, value, Latest ?? Now().Date, Optional, Now);
        var dialog=new Sheet((MainWindow)Window.GetWindow(this),Clock?"选择时间":"选择日期",panel,340);
        panel.Accept = result => { SelectedDate = result; dialog.Close(true); };
        dialog.Loaded += (_,_) => panel.First.Focus();
        dialog.ShowDialog();
        Focus();
    }
}

internal sealed class WheelPanel : Border
{
    internal static readonly Brush Pale = new SolidColorBrush(Color.FromRgb(235,243,255));
    private static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(24,86,184));
    internal Action<DateTime?>? Accept;
    internal WheelColumn First { get; }
    internal DateTime Current { get; private set; }

    internal WheelPanel(bool clock, DateTime? initial, DateTime latest, bool optional, Func<DateTime>? now=null)
    {
        now??=()=>DateTime.Now;
        Current = clock ? initial ?? now() : (initial ?? latest).Date;
        if (!clock && Current > latest.Date) Current = latest.Date;
        Width = 338;
        CornerRadius = new CornerRadius(18);
        Background = Brushes.White;
        BorderBrush = Brushes.LightSteelBlue;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(16,14,16,12);
        var body = new StackPanel();
        Child = body;
        var top = new DockPanel();
        body.Children.Add(top);
        var cancel = new Button { Content="取消", IsCancel=true, Padding=new Thickness(8,4,8,4) };
        var ok = new Button { Content="确定", IsDefault=true, Padding=new Thickness(8,4,8,4),
            Background=Blue, Foreground=Brushes.White };
        ok.Click += (_,_) => Accept?.Invoke(Current);
        DockPanel.SetDock(cancel,Dock.Left);
        DockPanel.SetDock(ok,Dock.Right);
        top.Children.Add(cancel);
        top.Children.Add(ok);
        top.Children.Add(new TextBlock { Text=clock?"选择时间":"选择日期", FontSize=17,
            FontWeight=FontWeights.SemiBold, HorizontalAlignment=HorizontalAlignment.Center,
            VerticalAlignment=VerticalAlignment.Center });
        var surface = new Grid { Margin=new Thickness(0,12,0,8) };
        body.Children.Add(surface);
        surface.Children.Add(new Border { Height=WheelColumn.Step, Background=Pale,
            CornerRadius=new CornerRadius(10), VerticalAlignment=VerticalAlignment.Center });
        var columns = new UniformGrid { Rows=1 };
        surface.Children.Add(columns);
        WheelColumn Add(string unit, Func<int> get, Func<int> max, Action<int> set)
        {
            var column = new WheelColumn(unit,clock,get,max,n => {
                set(n);
                foreach (WheelColumn child in columns.Children) child.Refresh();
            });
            columns.Children.Add(column);
            return column;
        }
        if (clock)
        {
            First = Add("时",()=>Current.Hour,()=>23,h=>Current=Current.Date.AddHours(h).AddMinutes(Current.Minute));
            Add("分",()=>Current.Minute,()=>59,m=>Current=Current.Date.AddHours(Current.Hour).AddMinutes(m));
        }
        else
        {
            void Set(int year,int month,int day)
            {
                var next = new DateTime(year,month,Math.Min(day,DateTime.DaysInMonth(year,month)));
                Current = next > latest.Date ? latest.Date : next;
            }
            First = Add("年",()=>Current.Year,()=>latest.Year,y=>Set(y,Current.Month,Current.Day));
            Add("月",()=>Current.Month,()=>Current.Year==latest.Year ? latest.Month : 12,
                m=>Set(Current.Year,m,Current.Day));
            Add("日",()=>Current.Day,()=>Current.Year==latest.Year && Current.Month==latest.Month ?
                latest.Day : DateTime.DaysInMonth(Current.Year,Current.Month),d=>Set(Current.Year,Current.Month,d));
        }
        var actions = new UniformGrid { Rows=1 };
        body.Children.Add(actions);
        var reset = new Button { Content=clock?"现在":latest.Date==now().Date?"今天":"最晚可选日期", Background=Pale };
        reset.Click += (_,_) => {
            Current = clock ? now() : latest.Date;
            foreach (WheelColumn child in columns.Children) child.Refresh();
        };
        actions.Children.Add(reset);
        if (optional)
        {
            var clear = new Button { Content=clock?"不填时间":"清除日期", Background=Pale };
            clear.Click += (_,_) => Accept?.Invoke(null);
            actions.Children.Add(clear);
        }
    }
}

internal sealed class WheelColumn : Border
{
    internal const int Step = 40;
    private readonly Func<int> get, max;
    private readonly Action<int> set;
    private readonly bool cyclic;
    private readonly string unit;
    private readonly StackPanel strip = new();
    private readonly TranslateTransform offset = new();
    private double pressed, anchor;
    private bool dragged;
    private int delta;

    internal WheelColumn(string unit,bool cyclic,Func<int> get,Func<int> max,Action<int> set)
    {
        (this.unit,this.cyclic,this.get,this.max,this.set)=(unit,cyclic,get,max,set);
        Focusable=true;
        Height=Step*5;
        Background=Brushes.Transparent;
        ClipToBounds=true;
        Cursor=Cursors.Hand;
        var viewport=new Canvas();
        Child=viewport;
        strip.RenderTransform=offset;
        Canvas.SetTop(strip,-Step);
        viewport.Children.Add(strip);
        SizeChanged+=(_,_)=>strip.Width=ActualWidth;
        for(int i=-3;i<=3;i++)
        {
            var label=new TextBlock { FontSize=i==0?20:16, FontWeight=i==0?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=i==0?Brushes.MidnightBlue:Brushes.SlateGray, VerticalAlignment=VerticalAlignment.Center,
                HorizontalAlignment=HorizontalAlignment.Center, Opacity=Math.Abs(i) switch {0=>1,1=>.85,_=>.48} };
            strip.Children.Add(new Border { Height=Step, Child=label });
        }
        Refresh();
        MouseWheel+=(_,e)=>{
            delta+=e.Delta;
            Move(-delta/120);
            delta%=120;
            e.Handled=true;
        };
        MouseLeftButtonDown+=(_,e)=>{
            Focus();
            CaptureMouse();
            pressed=anchor=e.GetPosition(this).Y;
            dragged=false;
            e.Handled=true;
        };
        MouseMove+=(_,e)=>{
            if(!IsMouseCaptured) return;
            double y=e.GetPosition(this).Y;
            if(Math.Abs(y-pressed)>5) dragged=true;
            if(!dragged) return;
            int steps=(int)Math.Round((anchor-y)/Step);
            anchor-=steps*Step;
            Move(steps,false);
            offset.BeginAnimation(TranslateTransform.YProperty,null);
            offset.Y=y-anchor;
        };
        MouseLeftButtonUp+=(_,e)=>{
            if(!IsMouseCaptured) return;
            ReleaseMouseCapture();
            if(!dragged) Move((int)(e.GetPosition(this).Y/Step)-2);
            e.Handled=true;
        };
        LostMouseCapture+=(_,_)=>Snap(offset.Y);
        KeyDown+=(_,e)=>{
            int n=e.Key switch {Key.Up=>-1,Key.Down=>1,Key.PageUp=>-10,Key.PageDown=>10,_=>0};
            if(n!=0){Move(n);e.Handled=true;}
        };
    }

    private int Resolve(int n) => cyclic ? ((n%(max()+1))+max()+1)%(max()+1) : n;
    internal void Refresh()
    {
        AutomationProperties.SetName(this,get()+unit);
        for(int i=-3;i<=3;i++)
        {
            var label=(TextBlock)((Border)strip.Children[i+3]).Child;
            int n=Resolve(get()+i);
            label.Text=n<(cyclic?0:1)||n>max()?"":n.ToString(unit=="年"?"D4":"D2")+unit;
        }
    }
    internal void Move(int steps,bool animate=true)
    {
        int next=Math.Clamp(Resolve(get()+steps),cyclic?0:1,max());
        if(next==get()) return;
        set(next);
        if(animate) Snap(Math.Sign(steps)*Step);
    }
    private void Snap(double from)
    {
        offset.Y=0;
        if(SystemParameters.ClientAreaAnimation)
            offset.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(from,0,TimeSpan.FromMilliseconds(135))
                { EasingFunction=new QuadraticEase { EasingMode=EasingMode.EaseOut }, FillBehavior=FillBehavior.Stop });
    }
}
