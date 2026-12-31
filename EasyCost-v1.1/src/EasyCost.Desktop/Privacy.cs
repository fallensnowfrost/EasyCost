using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.IO;
using System.Diagnostics;
using EasyCost.Infrastructure;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private bool locked;
    private bool covered;
    private void TogglePrivacy(object sender,RoutedEventArgs args)
    {
        if(locked) return;
        covered=!covered;
        Workspace.Visibility=Layers.Visibility=covered?Visibility.Hidden:Visibility.Visible;
        PrivacyCover.Visibility=ShowWhen(covered);
        PrivacyToggle.Content=covered?"显示账本":"隐藏账本";
        if(covered) RevealBook.Focus();
        else if(ActiveSheet is {} active) active.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        else PrivacyToggle.Focus();
    }
    private long lastInput=Stopwatch.GetTimestamp();
    private string ThemePath=>store.DataFile+".appearance";
    private static PasswordBox PasswordField()=>new() {FontSize=18,Padding=new Thickness(10),Margin=new Thickness(0,10,0,10),MaxLength=256};
    internal static LedgerStore? UnlockStore(string path)
    {
        var panel=new StackPanel {Margin=new Thickness(24)};
        var window=new Window {Title="简账 · 解锁",Content=panel,WindowStartupLocation=WindowStartupLocation.CenterScreen,
            Width=400,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,FontFamily=UiFonts.Body,FontWeight=UiFonts.Normal};
        var entry=PasswordField();
        var status=CaptionText("请输入账本密码",14,muted);
        panel.Children.Add(IconTitle("wallet","简账 EasyCost",22));
        panel.Children.Add(entry);
        panel.Children.Add(status);
        LedgerStore? result=null;
        var unlock=ToolButton("解锁",()=>{
            try {result=new LedgerStore(path,new RegionClock(),password:entry.Password);window.DialogResult=true;}
            catch(System.Security.Cryptography.CryptographicException){status.Text="密码错误或文件已损坏。";}
            catch {status.Text="无法读取账本，请检查文件或系统兼容性。";}
            entry.Clear();
        },true);
        unlock.IsDefault=true;
        panel.Children.Add(unlock);
        window.Loaded+=(_,_)=>entry.Focus();
        window.ShowDialog();
        return result;
    }

    private void InitPlus()
    {
        plans=store.LoadPlans();
        PreviewKeyDown+=(_,e)=>{
            if(!locked && !e.IsRepeat && e.Key==Key.H && Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)
                && keys.Enabled && keys.Local && !keys.Keys.ContainsValue(BindingKey.From(e)))
            {
                e.Handled=true;
                TogglePrivacy(this,e);
            }
        };
        UpdateProtection();
        PreviewMouseMove+=(_,_)=>lastInput=Stopwatch.GetTimestamp();
        PreviewMouseDown+=(_,_)=>lastInput=Stopwatch.GetTimestamp();
        PreviewKeyDown+=(_,_)=>lastInput=Stopwatch.GetTimestamp();
        PreviewMouseWheel+=(_,_)=>lastInput=Stopwatch.GetTimestamp();
        Loaded+=(_,_)=>CheckOrders();
        timer.Tick+=(_,_)=>{
            if(store.Protected && !locked && Stopwatch.GetElapsedTime(lastInput)>=TimeSpan.FromMinutes(5)) Lock();
            CheckOrders();
        };
        Appearance.ItemsSource=new[]{"浅色 · 蓝","深色 · 蓝","浅色 · 青绿","深色 · 青绿"};
        int appearance=0;
        try {if(File.Exists(ThemePath)) int.TryParse(File.ReadAllText(ThemePath),out appearance);} catch(IOException){}
        Appearance.SelectedIndex=appearance&3;
        Motion.IsChecked=(appearance&4)==0;
        ApplyStyle(false);
        Appearance.SelectionChanged+=(_,_)=>ApplyStyle(true);
        Motion.Click+=(_,_)=>ApplyStyle(true);
    }
    private void UpdateProtection()
    {
        ProtectionStatus.Text=store.Protected?"账本和新备份已加密，闲置 5 分钟自动锁定。启用前的备份仍为明文。":"尚未启用密码保护。";
        ProtectButton.Content=store.Protected?"立即锁定":"启用账本加密";
    }

    private void ProtectBook(object sender,RoutedEventArgs args)
    {
        if(store.Protected){Lock();return;}
        var sheet=ToolSheet("启用账本加密",out var panel);
        panel.Children.Add(CaptionText("设置至少 10 位的密码，输入两次。密码无法找回，忘记后将无法打开加密账本和新备份。旧备份仍为明文。请先妥善保存备份。",14,red));
        var first=PasswordField();
        var second=PasswordField();
        panel.Children.Add(first);
        panel.Children.Add(second);
        panel.Children.Add(ToolButton("确认加密",()=>PlanAction(()=>{
            if(first.Password!=second.Password) throw new ArgumentException("两次密码不一致。");
            store.Protect(first.Password);
            first.Clear();
            second.Clear();
            UpdateProtection();
            sheet.Close(true);
        }),true));
        sheet.Open();
        first.Focus();
    }

    private void Lock()
    {
        if(locked || !store.Protected) return;
        locked=true;
        PrivacyToggle.IsEnabled=false;
        PrivacyCover.Visibility=Visibility.Collapsed;
        Workspace.Visibility=Layers.Visibility=Visibility.Hidden;
        LockScreen.Visibility=Visibility.Visible;
        var panel=new StackPanel {Width=300,VerticalAlignment=VerticalAlignment.Center};
        LockScreen.Children.Add(panel);
        panel.Children.Add(IconTitle("wallet","账本已锁定",22));
        var entry=PasswordField();
        panel.Children.Add(entry);
        var status=CaptionText("请输入账本密码");
        panel.Children.Add(status);
        var unlock=ToolButton("解锁",()=>{
            if(!store.Matches(entry.Password)){status.Text="密码不正确。";entry.Clear();return;}
            entry.Clear();
            locked=false;
            LockScreen.Children.Clear();
            LockScreen.Visibility=Visibility.Collapsed;
            PrivacyToggle.IsEnabled=true;
            PrivacyCover.Visibility=ShowWhen(covered);
            Workspace.Visibility=Layers.Visibility=covered?Visibility.Hidden:Visibility.Visible;
            lastInput=Stopwatch.GetTimestamp();
            CheckOrders();
        },true);
        unlock.IsDefault=true;
        panel.Children.Add(unlock);
        entry.Focus();
    }

    private static bool darkMode;
    internal static bool Animations=true;
    internal static Brush Surface=>darkMode?Ink("#1C283B"):Brushes.White;
    internal static Brush ThemeBrush(string hex)
    {
        var color=(Color)ColorConverter.ConvertFromString(hex);
        if(darkMode && color.A==255)
        {
            if(hex is "#20324C" or "#223554" or "#23395A") return Ink("#E4ECFA");
            if(Math.Min(color.R,Math.Min(color.G,color.B))>=206) return new SolidColorBrush(Color.FromRgb(
                (byte)(31+(color.R-206)/3),(byte)(40+(color.G-206)/3),(byte)(55+(color.B-206)/3)));
            if(Math.Max(color.R,Math.Max(color.G,color.B))<230) return new SolidColorBrush(Color.FromRgb(
                (byte)(130+color.R/2),(byte)(130+color.G/2),(byte)(130+color.B/2)));
        }
        return new SolidColorBrush(color);
    }
    private void ApplyStyle(bool save)
    {
        int choice=Appearance.SelectedIndex;
        darkMode=(choice&1)!=0;
        Animations=Motion.IsChecked==true;
        var resources=Application.Current.Resources;
        resources["CanvasBrush"]=Ink(darkMode?"#111B2C":"#F5F6F8");
        resources["PanelBrush"]=Surface;
        resources["TextBrush"]=Ink(darkMode?"#ECF2FF":"#20324C");
        resources["MutedBrush"]=Ink(darkMode?"#B1C1D9":"#536582");
        resources["SoftBrush"]=Ink(darkMode?"#293C56":"#EEF4FB");
        resources["AccentBrush"]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(choice>=2?"#087767":"#1856B8"));
        resources["LinkBrush"]=Ink(darkMode?(choice>=2?"#72E4CD":"#A3C7FF"):choice>=2?"#087767":"#1856B8");
        resources["IncomeBrush"]=Ink(darkMode?"#68DEB0":"#09785B");
        resources["ExpenseBrush"]=Ink(darkMode?"#FF999E":"#B64145");
        if(!save) return;
        if(ShortcutPanel.Children.Count>0) RenderKeys();
        PlanAction(()=>File.WriteAllText(ThemePath,(choice+(Animations?0:4)).ToString()));
        RefreshPage();
    }
}
