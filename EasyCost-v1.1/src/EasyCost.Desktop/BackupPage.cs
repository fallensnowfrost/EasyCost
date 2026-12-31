using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    private void UpdateBackupStatus()
    {
        var last=store.LastBackupTime is {} stamp ? TimeZoneInfo.ConvertTime(stamp,store.Clock.LocalTimeZone).ToString("yyyy-MM-dd HH:mm:ss") : "暂无";
        Paths.Text=$"账本位置  {store.DataFile}\n自动备份目录  {store.BackupFolder}\n最近成功备份  {last}\n{store.LastBackup}".TrimEnd();
        Paths.ToolTip=Paths.Text;
        Paths.TextWrapping=TextWrapping.NoWrap;
        Alert.Visibility=ShowWhen(store.BackupProblem!=null);
        AlertText.Text="备份异常  "+store.BackupProblem;
    }
    private string? PickFolder(string title)
    {
        var picker=new OpenFolderDialog { Title=title };
        if(Directory.Exists(store.BackupFolder)) picker.InitialDirectory=store.BackupFolder;
        return picker.ShowDialog(this)==true?picker.FolderName:null;
    }
    private void CreateBackup(Func<string> work)
    {
        try { Prompt.Show(this,"已校验并保存到\n"+work(),"备份完成"); }
        catch(Exception ex) { Prompt.Show(this,store.BackupProblem??Failure(ex),"备份失败"); }
        finally { UpdateBackupStatus(); }
    }
    private void Retry(object sender,RoutedEventArgs args)=>CreateBackup(store.RetryBackup);
    private void ChooseFolder(object sender,RoutedEventArgs args)
    {
        var folder=PickFolder("选择自动备份目录，原目录中的备份会保留");
        if(folder!=null) CreateBackup(()=>{store.SetBackupFolder(folder);return store.Backup(true);});
    }
    private void Backup(object sender,RoutedEventArgs args)
    {
        var folder=PickFolder("选择手动备份目录（推荐另一块磁盘）");
        if(folder!=null) CreateBackup(()=>store.Backup(directory:folder));
    }
    private bool ConfirmRestore(string path,int accounts,int bills)
    {
        var panel=new StackPanel {Margin=new Thickness(22)};
        var dialog=Prompt.Shell(this,"恢复账本",panel,608);
        panel.Children.Add(Prompt.Heading("恢复账本",true));
        panel.Children.Add(new TextBlock {Text="恢复将覆盖当前账本，不会合并交易。",FontSize=18,FontWeight=FontWeights.SemiBold});
        var cards=new System.Windows.Controls.Primitives.UniformGrid {Columns=2,Margin=new Thickness(0,14,0,14)};
        void Add(string name,DateTime stamp,int count,int rows)
        {
            cards.Children.Add(new Border {Background=ThemeBrush("#F0F8FF"),Margin=new Thickness(3),Padding=new Thickness(12),
                CornerRadius=new CornerRadius(8),Child=new TextBlock {LineHeight=27,
                    Text=$"{name}\n{stamp:yyyy-MM-dd HH:mm:ss}\n{count} 个账户 · {rows} 笔账单"}});
        }
        Add("当前账本 · 文件修改时间",TimeZoneInfo.ConvertTimeFromUtc(File.GetLastWriteTimeUtc(store.DataFile),store.Clock.LocalTimeZone),book.Accounts.Count,book.Bills.Count);
        Add("备份 · 文件修改时间",TimeZoneInfo.ConvertTimeFromUtc(File.GetLastWriteTimeUtc(path),store.Clock.LocalTimeZone),accounts,bills);
        panel.Children.Add(cards);
        panel.Children.Add(new TextBlock {TextWrapping=TextWrapping.Wrap,Text="会先为当前账本创建快照。信用额度、分期、储蓄目标、预算、周期规则、分类和模板以备份为准，旧备份可能不含这些内容。自动规则下次启动会补记。备份中的快捷键设置也会恢复，旧版备份缺少设置时保留当前配置。备份目录沿用本机设置。"});
        var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        var cancel=new Button {Content="取消",IsCancel=true,IsDefault=true};
        var accept=new Button {Content="确认覆盖并恢复",Background=Brushes.Firebrick,Foreground=Brushes.White};
        accept.Click+=(_,_)=>dialog.Close(true);
        actions.Children.Add(cancel);
        actions.Children.Add(accept);
        panel.Children.Add(actions);
        dialog.Loaded+=(_,_)=>cancel.Focus();
        return dialog.ShowDialog()==true;
    }
    private void Restore(object sender,RoutedEventArgs args)
    {
        var picker=new OpenFileDialog { Filter="简账备份|*.db" };
        if(Directory.Exists(store.BackupFolder)) picker.InitialDirectory=store.BackupFolder;
        if(picker.ShowDialog(this)!=true) return;
        bool suspended=false;
        try
        {
            string? password=null;
            if(EasyCost.Infrastructure.LedgerStore.Encrypted(picker.FileName))
            {
                var input=ToolSheet("解锁加密备份",out var body);
                var entry=PasswordField();
                body.Children.Add(CaptionText(store.Protected?"请输入备份创建时使用的密码。":"当前账本未加密，恢复后内容将以明文保存。可先取消并在设置中启用加密。"));
                body.Children.Add(entry);
                body.Children.Add(ToolButton("继续",()=>input.Close(true),true));
                if(!input.ShowDialog()) return;
                password=entry.Password;
                entry.Clear();
            }
            if(!store.Restore(picker.FileName,(a,b)=>{
                if(!ConfirmRestore(picker.FileName,a,b)) return false;
                ReleaseGlobal();
                suspended=true;
                return true;
            },json=>ParseKeys(json),password)) return;
        }
        catch(Exception ex)
        {
            Prompt.Show(this,(ex is System.Security.Cryptography.CryptographicException?"备份密码错误或文件损坏。":ex is ArgumentException?ex.Message:store.BackupProblem??"请检查备份格式、版本、完整性和存储空间。")+
                "\n本次未提交恢复，当前账本已保留。","恢复失败");
            return;
        }
        finally
        {
            if(suspended) LoadKeys();
            UpdateBackupStatus();
        }
        plans=store.LoadPlans();
        library=store.LoadTools();
        RefreshCategories();
        filter=null;
        Nav.SelectedIndex=0;
        RefreshPage();
        Prompt.Show(this,"账本已恢复并通过校验。恢复前的快照保存在\n"+store.LastBackup,"恢复完成");
    }
}
