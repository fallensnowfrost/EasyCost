using System.Windows;
using EasyCost.Domain;
namespace EasyCost.Desktop;
public partial class App : Application
{
    private readonly bool testMode;
    public App() { }
    internal App(bool testMode) => this.testMode=testMode;
    private System.IO.FileStream? instance;
    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        base.OnExit(e);
    }
    protected override void OnStartup(StartupEventArgs e)
    {
        if(testMode) return; // Dispatcher-based UI tests supply isolated stores.
        base.OnStartup(e);
        try
        {
            var root=e.Args.Contains("--demo")
                ? System.IO.Path.Combine(System.IO.Path.GetTempPath(),"EasyCostDemo-"+Guid.NewGuid())
                : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EasyCost");
            System.IO.Directory.CreateDirectory(root);
            try
            {
                instance=System.IO.File.Open(System.IO.Path.Combine(root,"ledger.lock"),
                    System.IO.FileMode.OpenOrCreate,System.IO.FileAccess.ReadWrite,System.IO.FileShare.None);
            }
            catch(System.IO.IOException ex) when((ex.HResult&65535)==32)
            {
                Prompt.Show("该账本已打开，请切换到已有的简账窗口。","简账");
                Shutdown();
                return;
            }
            var path=System.IO.Path.Combine(root,"Data","ledger.db");
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            var store=EasyCost.Infrastructure.LedgerStore.Encrypted(path)?EasyCost.Desktop.MainWindow.UnlockStore(path):
                new EasyCost.Infrastructure.LedgerStore(path,
                clock:new RegionClock(),seedWallets:!(e.Args.Contains("--demo") && e.Args.Contains("--icons")));
            if(store==null){Shutdown();return;}
            if(e.Args.Contains("--demo") && e.Args.Contains("--icons"))
            {
                var day=DateOnly.FromDateTime(DateTime.Today);
                var bank=new Account(Guid.NewGuid(),"储蓄卡 · 6218",day,500000,"银行卡");
                var wallet=new Account(Guid.NewGuid(),"微信零钱",day,50000,"微信零钱");
                store.Add(bank);
                store.Add(wallet);
                store.Add(new Account(Guid.NewGuid(),"现金",day,20000,"现金"));
                store.Add(new Account(Guid.NewGuid(),"支付宝余额",day,80000,"支付宝余额"));
                foreach(var (category,fen) in new[]{("工资",800000),("居住",250000),("购物",9900),("交通",350),("餐饮",2850)})
                    store.Save(new Bill(Guid.NewGuid(),category=="工资"?Kind.Income:Kind.Expense,
                        fen,bank.Id,null,day,null,category,"",DateTime.UtcNow),Guid.NewGuid());
            }
            var main=new MainWindow(store);
            if(e.Args.Contains("--demo") && e.Args.Contains("--compact")) main.Width=910;
            if(e.Args.Contains("--demo")) main.Title+=" · 独立测试库";
            MainWindow=main;
            ShutdownMode=ShutdownMode.OnMainWindowClose;
            main.Show();
        }
        catch(Exception)
        {
            Prompt.Show("无法打开账本。请检查文件权限、磁盘空间或数据库版本。请保留原文件。","简账");
            Shutdown(1);
        }
    }
}
