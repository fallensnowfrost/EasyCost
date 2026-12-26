using EasyCost.Desktop;
using EasyCost.Infrastructure;
using System.IO;
using System.Windows;
using System.Windows.Input;
using static EasyCost.Desktop.MainWindow;

static class ShortcutChecks
{
    public static void Run()
    {
        var app=new App(testMode:true) { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var root=Path.Combine(Path.GetTempPath(),"EC-keys-"+Guid.NewGuid());
        var path=Path.Combine(root,"A","Data","ledger.db");
        var store=new LedgerStore(path);
        var warnings=new List<string>();
        MainWindow Open(LedgerStore db)
        {
            var w=new MainWindow(db){TestNotice=warnings.Add};
            w.InitShortcuts();
            return w;
        }
        void Check(bool ok,string label)
        {
            if(!ok) throw new Exception(label+" "+string.Join(" ",warnings));
            Console.WriteLine("PASS "+label);
        }
        var legacyPath=Path.Combine(root,"A","Data","shortcuts.json");
        File.WriteAllText(legacyPath,"""{"Enabled":true,"Local":true,"Global":false,"Keys":{"new":{"Mods":2,"Key":44},"delete":{"Mods":0,"Key":32}}}""");
        var w=Open(store);
        Check(store.LoadShortcuts()!=null && w.CurrentKeys.Keys.Count==2 && File.Exists(legacyPath),"迁移旧 JSON 并保留原文件");
        w.ApplyKeys(Defaults());
        var other=Open(new LedgerStore(Path.Combine(root,"B","Data","ledger.db")));
        var newKey=new BindingKey(ModifierKeys.Control,Key.J);
        var old=Defaults().Keys["new"];
        var delete=Defaults().Keys["delete"];
        var global=new BindingKey(ModifierKeys.Control|ModifierKeys.Shift|ModifierKeys.Alt,Key.F9);
        var blocked=global with {Key=Key.F10};
        try
        {
            Check(w.Resolve(delete,true)==null && w.Resolve(delete,false)=="delete","19 文本框删除键保护");
            Check(!Valid("save",new(ModifierKeys.Control,Key.V)) && !Valid("global",new(ModifierKeys.Control,Key.C)) &&
                !Valid("new",new(ModifierKeys.Shift,Key.LeftShift)),"保留剪贴板及拒绝修饰键");
            w.Bind("new",newKey,w);
            w.Close();
            w=Open(new LedgerStore(path));
            Check(w.Resolve(old,false)==null && w.Resolve(newKey,false)=="new","15 改绑重开");
            w.Bind("delete",null,w);
            Check(w.Resolve(delete,false)==null && w.Status("delete")=="未设置","16 清除删除键");
            Check(!w.Bind("search",newKey,w,_=>false) && w.Resolve(newKey,false)=="new","取消改绑");
            Check(w.Bind("search",newKey,w,_=>true) && w.Resolve(newKey,false)=="search" &&
                w.Status("new")=="未设置","确认冲突改绑");
            w.Bind("global",global,w);
            Check(!w.Registered && w.Status("global")=="已暂停","全局默认关闭");
            Check(w.ApplyKeys(w.CurrentKeys with {Global=true}) && w.Registered,"Windows 注册全局键");
            other.Bind("global",blocked,other);
            Check(other.ApplyKeys(other.CurrentKeys with {Global=true}),"第二个窗口占用测试键");
            Check(!w.Bind("global",blocked,w) && w.Registered && w.CurrentKeys.Keys["global"]==global,"18 系统冲突保留原键");
            Check(!other.Bind("global",global,other),"原全局键仍被首窗口持有");
            w.ApplyKeys(w.CurrentKeys with {Enabled=false});
            Check(!w.Registered && w.Resolve(newKey,false)==null && other.Bind("global",global,other),"17 总开关关闭并释放");
            other.ApplyKeys(other.CurrentKeys with {Enabled=false});
            Check(w.ApplyKeys(w.CurrentKeys with {Enabled=true}) && w.Registered && w.Resolve(newKey,false)=="search","17 重新启用保留配置");
            w.ApplyKeys(w.CurrentKeys with {Paused=new(){"search"}});
            var backup=store.Backup();
            w.Close();
            other.ApplyKeys(other.CurrentKeys with {Enabled=true});
            w=Open(new LedgerStore(path));
            Check(w.Status("global")=="注册失败" && w.Status("search")=="已暂停","重开注册失败与单项暂停");
            other.ReleaseGlobal();
            Check(w.ApplyKeys(w.CurrentKeys,false) && w.Registered,"解除冲突后重试");
            w.ApplyKeys(Defaults());
            Check(!w.Registered && w.Resolve(old,false)=="new" && !w.CurrentKeys.Global,"20 恢复默认");
            var invalid=Path.Combine(root,"invalid.db");
            File.Copy(backup,invalid);
            new LedgerStore(invalid).SaveShortcuts("{}");
            try
            {
                store.Restore(invalid,(_,_)=>throw new Exception("错误设置不应进入确认"),json=>ParseKeys(json));
                throw new Exception("错误设置未拦截");
            }
            catch(InvalidDataException) { Check(w.Resolve(old,false)=="new","损坏快捷键在恢复确认前拦截"); }
            w.ReleaseGlobal();
            store.Restore(backup,(_,_)=>true,json=>ParseKeys(json));
            w.Close();
            w=Open(new LedgerStore(path));
            Check(w.Registered && w.Status("search")=="已暂停","恢复设置后重建注册");
            var stale=new LedgerStore(path);
            stale.Add(new(Guid.NewGuid(),"测试",DateOnly.FromDateTime(DateTime.Today),0));
            Check(!w.Bind("global",blocked,w) && w.Registered && w.CurrentKeys.Keys["global"]==global,"配置持久化失败保留原键");
            Check(other.Bind("global",blocked,other),"保存失败释放临时键");
        }
        finally { w.Close();other.Close(); }
    }
}
