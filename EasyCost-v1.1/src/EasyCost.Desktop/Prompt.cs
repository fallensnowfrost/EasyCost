using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EasyCost.Desktop;

internal static class Prompt
{
    public static MessageBoxResult Show(string text,string title)=>Show(null,text,title);
    public static MessageBoxResult Show(Window? owner,string text,string title="简账",MessageBoxButton buttons=MessageBoxButton.OK,
        MessageBoxImage icon=MessageBoxImage.None,MessageBoxResult fallback=MessageBoxResult.No)
    {
        bool ask=buttons==MessageBoxButton.YesNo;
        bool discard=text=="放弃尚未保存的修改？";
        string? action=!ask?null:discard?"放弃修改":title switch {
            "快捷键冲突"=>"改绑","保存成功"=>"清空筛选","提前期初日期"=>"确认提前","自动备份失败"=>"继续写入",_=>"确定"};
        var danger=discard || icon==MessageBoxImage.Warning || title.Contains("失败");
        if(discard){title="放弃修改？";text="尚未保存的内容将丢失。";}
        var result=Review(owner,title,text,action,danger,discard?"继续编辑":"取消");
        return !ask?MessageBoxResult.OK:result?MessageBoxResult.Yes:fallback;
    }

    internal static Sheet Shell(MainWindow owner,string title,FrameworkElement content,double width)
        =>new(owner,title,content,width-28);

    internal static Border Frame(FrameworkElement content)=>new() {
        Background=MainWindow.Surface,CornerRadius=new CornerRadius(18),Margin=new Thickness(14),
        BorderThickness=new Thickness(1),BorderBrush=new SolidColorBrush(Color.FromRgb(220,228,241)),
        Effect=new System.Windows.Media.Effects.DropShadowEffect {BlurRadius=18,ShadowDepth=4,Opacity=.17},
        Child=content
    };

    internal static bool Review(Window? owner,string title,string text,string? action,bool danger,string cancel="取消")
    {
        var panel=MainWindow.ReviewBody(text,action,danger,title,cancel);
        if(owner is not MainWindow host)
        {
            // Startup errors have no application window to host a layer.
            var startup=new Window {Title=title,FontFamily=UiFonts.Body,FontWeight=UiFonts.Normal,FontSize=14,
                WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,
                WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.NoResize,
                Width=456,SizeToContent=SizeToContent.Height,Content=Frame(panel)};
            return startup.ShowDialog()==true;
        }
        var dialog=Shell(host,title,panel,text.Length>160?600:456);
        dialog.Loaded+=(_,_)=>((StackPanel)panel.Children[0]).Children[0].Focus();
        return dialog.ShowDialog()==true;
    }

    internal static FrameworkElement Heading(string title,bool danger)
    {
        var row=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,14)};
        var badge=new Border {Width=34,Height=34,CornerRadius=new CornerRadius(17),
            Background=new SolidColorBrush(danger?Color.FromRgb(255,237,236):Color.FromRgb(232,241,255))};
        badge.Child=new Path {Data=Geometry.Parse(danger?"M2,1 L2,10 M2,15 L2,15.3":"M2,1 L2,1.3 M2,6 L2,15"),
            Stroke=danger?Brushes.Firebrick:Brushes.RoyalBlue, StrokeThickness=2.6, StrokeStartLineCap=PenLineCap.Round,
            StrokeEndLineCap=PenLineCap.Round, HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(badge);
        row.Children.Add(new TextBlock {Text=title,Margin=new Thickness(11,0,0,0),FontWeight=UiFonts.SemiBold,
            FontSize=19,Foreground=MainWindow.ThemeBrush("#20324C"),VerticalAlignment=VerticalAlignment.Center});
        return row;
    }
}
