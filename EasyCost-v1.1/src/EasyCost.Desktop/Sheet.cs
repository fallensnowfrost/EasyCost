using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EasyCost.Desktop;

// Only the top layer participates in input. Editors stay mounted under confirmations.
internal sealed class Sheet : ContentControl
{
    private readonly MainWindow host;
    private readonly Grid layer;
    private readonly bool editor;
    private IInputElement? previous;
    private DispatcherFrame? frame;
    internal string Title {get;}
    internal bool Accepted {get;private set;}
    internal Func<bool>? AllowCancel;
    internal Action? Saved;

    internal Sheet(MainWindow host,string title,FrameworkElement content,double width,bool editor=false)
    {
        this.host=host;
        this.editor=editor;
        Title=title;
        Content=content;
        Focusable=false;
        HorizontalContentAlignment=HorizontalAlignment.Stretch;
        VerticalContentAlignment=VerticalAlignment.Stretch;
        layer=new Grid { Background=new SolidColorBrush(Color.FromArgb(editor?(byte)45:(byte)65,12,27,50)) };
        KeyboardNavigation.SetTabNavigation(layer,KeyboardNavigationMode.Cycle);
        var card=new DockPanel();
        if(editor)
        {
            var bar=new DockPanel {Margin=new Thickness(22,12,14,0)};
            var close=new Button {Content="×",FontSize=21,Padding=new Thickness(8,0,8,0),ToolTip="关闭",IsCancel=true};
            System.Windows.Automation.AutomationProperties.SetName(close,"关闭");
            DockPanel.SetDock(close,Dock.Right);
            bar.Children.Add(close);
            bar.Children.Add(new TextBlock {Text=title,FontSize=22,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
            DockPanel.SetDock(bar,Dock.Top);
            card.Children.Add(bar);
        }
        card.Children.Add(this);
        var surface=Prompt.Frame(card);
        surface.Width=width;
        surface.VerticalAlignment=editor?VerticalAlignment.Stretch:VerticalAlignment.Center;
        surface.HorizontalAlignment=editor?HorizontalAlignment.Right:HorizontalAlignment.Center;
        surface.Margin=editor?new Thickness(12):new Thickness(14);
        layer.Children.Add(surface);
        layer.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,e)=>{
            if(e.OriginalSource is Button {IsCancel:true}) {e.Handled=true;Close();}
        }));
        layer.PreviewKeyDown+=(_,e)=>{
            if(e.Key!=Key.Escape || Keyboard.FocusedElement is ComboBox {IsDropDownOpen:true}) return;
            e.Handled=true;
            Close();
        };
    }

    internal void Open()
    {
        previous=Keyboard.FocusedElement;
        host.PushLayer(this,layer);
        MainWindow.Enter((FrameworkElement)layer.Children[0],editor);
    }

    // Only confirmations and pickers need a synchronous result.
    internal bool ShowDialog()
    {
        frame=new DispatcherFrame();
        Open();
        try { Dispatcher.PushFrame(frame); }
        finally { if(host.ActiveSheet==this) Close(); }
        return Accepted;
    }

    internal void Close(bool accepted=false)
    {
        if(host.ActiveSheet!=this) return;
        if(!accepted && AllowCancel?.Invoke()==false) return;
        Accepted=accepted;
        host.PopLayer(layer);
        if(frame!=null) frame.Continue=false;
        if(previous is UIElement {IsVisible:true,IsEnabled:true} element) element.Focus();
        if(accepted) Saved?.Invoke();
    }
}

public partial class MainWindow
{
    private readonly Stack<Sheet> sheets=new();
    internal Sheet? ActiveSheet=>sheets.TryPeek(out var top)?top:null;
    internal void PushLayer(Sheet sheet,Grid layer)
    {
        if(Layers.Children.Count==0) Workspace.IsEnabled=false;
        else Layers.Children[^1].IsEnabled=false;
        sheets.Push(sheet);
        Layers.Children.Add(layer);
    }
    internal void PopLayer(Grid layer)
    {
        sheets.Pop();
        Layers.Children.Remove(layer);
        if(Layers.Children.Count==0) Workspace.IsEnabled=true;
        else Layers.Children[^1].IsEnabled=true;
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        if(!locked && ActiveSheet is {} sheet)
        {
            e.Cancel=true;
            sheet.Close();
            return;
        }
        base.OnClosing(e);
    }
}
