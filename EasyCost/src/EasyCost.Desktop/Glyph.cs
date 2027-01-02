using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EasyCost.Desktop;

public sealed class Glyph : Control
{
    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(
        nameof(Symbol),typeof(string),typeof(Glyph),new FrameworkPropertyMetadata("other",FrameworkPropertyMetadataOptions.AffectsRender));
    public string Symbol { get=>(string)GetValue(SymbolProperty);set=>SetValue(SymbolProperty,value); }
    public bool Badge {get;set;}

    internal static readonly (string,string)[] ColorsByIndex=[
        ("#1856B8","#E3EBFF"),("#087655","#DAF7E9"),("#B64F12","#FFF0DD"),
        ("#AC4477","#FCE5F1"),("#7856BC","#EFE8FF"),("#536786","#E9EEF5")];

    private static (string Key,string Ink,string Tint) Palette(string name)=>name switch
    {
        "餐饮"=>("food","#B64F12","#FFF0DD"),
        "交通"=>("travel","#2066B7","#DEEEFF"),
        "购物"=>("shop","#AC4477","#FCE5F1"),
        "居住"=>("home","#7856BC","#EFE8FF"),
        "工资"=>("salary","#137453","#DAF5E8"),
        "转入" or "转出" or "转账"=>("transfer","#2859BC","#E3EBFF"),
        "退款"=>("refund","#0D796E","#D7F5EF"),
        "微信零钱"=>("chat","#188654","#DAF7E9"),
        "支付宝余额"=>("pay","#116AC8","#E0F0FF"),
        "现金"=>("cash","#946009","#FFF1CF"),
        "银行卡" or "信用卡" or "花呗" or "白条"=>("card","#3452B5","#E4EBFF"),
        "借入" or "借出" or "分期"=>("wallet","#946009","#FFF1CF"),
        "其他收入" or "其他支出" or "其他"=>("other","#536786","#E9EEF5"),
        _=>(name,"#1856B8","#E3EBFF")
    };

    protected override void OnRender(DrawingContext dc)
    {
        double size=Math.Min(ActualWidth,ActualHeight);
        if(size<=0) return;
        if(Badge && TryFindResource("bank."+Symbol) is Drawing bank)
        {
            dc.DrawEllipse(Brushes.White,null,new Point(ActualWidth/2,ActualHeight/2),size/2,size/2);
            dc.PushTransform(new TranslateTransform((ActualWidth-size*.85)/2,(ActualHeight-size*.85)/2));
            dc.PushTransform(new ScaleTransform(size*.85/24,size*.85/24));
            dc.DrawDrawing(bank);
            dc.Pop();dc.Pop();
            return;
        }
        var (key,ink,tint)=Palette(Symbol);
        if(Badge && Symbol.StartsWith("custom:",StringComparison.Ordinal))
        {
            var parts=Symbol.Split(':');
            if(parts.Length==3 && int.TryParse(parts[2],out var colorIndex) && colorIndex>=0 && colorIndex<ColorsByIndex.Length)
            {
                key=parts[1];
                (ink,tint)=ColorsByIndex[colorIndex];
            }
        }
        var path=TryFindResource("icon."+key) as Geometry ?? (Geometry)FindResource("icon.other");
        Brush color=Foreground;
        if(Badge)
        {
            dc.DrawEllipse(new SolidColorBrush((Color)ColorConverter.ConvertFromString(tint)),null,
                new Point(ActualWidth/2,ActualHeight/2),size/2,size/2);
            color=new SolidColorBrush((Color)ColorConverter.ConvertFromString(ink));
            size*=0.63;
        }
        var pen=new Pen(color,2){ StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round };
        dc.PushTransform(new TranslateTransform((ActualWidth-size)/2,(ActualHeight-size)/2));
        dc.PushTransform(new ScaleTransform(size/24,size/24));
        dc.DrawGeometry(null,pen,path);
        dc.Pop();
        dc.Pop();
    }

    public static StackPanel Caption(string icon,string title)
    {
        var content=new StackPanel {Orientation=Orientation.Horizontal};
        content.Children.Add(new Glyph {Symbol=icon,Badge=true,Width=30,Height=30,Margin=new Thickness(0,0,8,0)});
        content.Children.Add(new TextBlock {Text=title,VerticalAlignment=VerticalAlignment.Center});
        return content;
    }
}
