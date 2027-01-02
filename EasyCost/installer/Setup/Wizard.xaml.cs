using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EasyCost.Desktop;
using Microsoft.Win32;

namespace EasyCost.Setup;

public partial class Wizard : Window
{
    bool busy, done;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--quiet")
        {
            try { Install.Run(args[1],args[2]); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
        var app = new Application();
        var wizard = new Wizard();
        if (args is ["--check-ui"])
        {
            wizard.ContentRendered += (_,_) =>
            {
                var typeface = new Typeface(wizard.FontFamily,FontStyles.Normal,wizard.FontWeight,FontStretches.Normal);
                var valid = typeface.TryGetGlyphTypeface(out var face) &&
                    face.FamilyNames.Values.Contains("MiSans") &&
                    wizard.ProgramPath.ActualWidth > 200 && wizard.DataPath.ActualWidth > 200 &&
                    wizard.Next.IsEnabled && wizard.ProgramPath.Text != wizard.DataPath.Text;
                app.Shutdown(valid ? 0 : 2);
            };
        }
        return app.Run(wizard);
    }

    public Wizard()
    {
        InitializeComponent();
        FontFamily = new FontFamily(new Uri("pack://application:,,,/EasyCost.Setup;component/"),"./Assets/Fonts/#MiSans");
        FontWeight = FontWeight.FromOpenTypeWeight(330);
        Subtitle.Text = $"版本 {Install.Version}  ·  Windows x64  ·  仅为当前用户安装";
        ProgramPath.Text = Install.ProgramDir;
        try
        {
            DataPath.Text = StorageLocation.Current;
            Status.Text = Install.Existing
                ? "已找到原账本。请先退出简账。更换保存位置会复制账本和默认备份，原件保留。"
                : "请选择两个独立的文件夹。安装后可从开始菜单打开简账。";
        }
        catch (IOException ex) { Error(ex); Next.IsEnabled=false; }
        Closing += (_,e) => e.Cancel = busy;
    }

    void ChooseProgram(object sender,RoutedEventArgs e) => Browse(ProgramPath,"选择程序安装位置");
    void ChooseData(object sender,RoutedEventArgs e) => Browse(DataPath,"选择账本保存位置");
    void Browse(TextBox field,string title)
    {
        var picker = new OpenFolderDialog {Title=title, InitialDirectory=Directory.Exists(field.Text) ? field.Text : ""};
        if (picker.ShowDialog(this)==true) field.Text=picker.FolderName;
    }
    void CancelClick(object sender,RoutedEventArgs e) => Close();
    void Error(Exception ex)
    {
        Status.Foreground = Brushes.Firebrick;
        Status.Text = ex.Message;
    }
    async void NextClick(object sender,RoutedEventArgs e)
    {
        if (done)
        {
            try { Process.Start(Path.Combine(Install.ProgramDir,"EasyCost.exe")); Close(); }
            catch (Exception ex) { Error(ex); }
            return;
        }
        var program=ProgramPath.Text.Trim();
        var data=DataPath.Text.Trim();
        busy=true;
        Choices.IsEnabled=Next.IsEnabled=Cancel.IsEnabled=false;
        Status.Foreground=Brushes.DarkSlateBlue;
        Status.Text="正在检查目录、处理账本并安装简账，请稍候…";
        Progress.Visibility=Visibility.Visible;
        try
        {
            await Task.Run(()=>Install.Run(program,data));
            done=true;
            Heading.Text="安装完成";
            Status.Text="简账已添加到开始菜单。现在可以打开账本了。";
            Cancel.Content="完成";
            Next.Content="启动简账";
        }
        catch (Exception ex) { Error(ex); }
        finally
        {
            busy=false;
            Choices.IsEnabled=!done;
            Next.IsEnabled=Cancel.IsEnabled=true;
            Progress.Visibility=Visibility.Collapsed;
        }
    }
}
