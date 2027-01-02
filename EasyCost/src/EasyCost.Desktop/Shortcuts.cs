using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace EasyCost.Desktop;

public partial class MainWindow
{
    internal record BindingKey(ModifierKeys Mods, Key Key)
    {
        public override string ToString() => (Mods.HasFlag(ModifierKeys.Control)?"Ctrl + ":"")+
            (Mods.HasFlag(ModifierKeys.Alt)?"Alt + ":"")+(Mods.HasFlag(ModifierKeys.Shift)?"Shift + ":"")+
            (Mods.HasFlag(ModifierKeys.Windows)?"Win + ":"")+Key;
        public static BindingKey From(KeyEventArgs e) => new(Keyboard.Modifiers,e.Key==Key.System?e.SystemKey:e.Key);
    }
    private static readonly Dictionary<string,string> Names=new()
    {
        ["new"]="记一笔",["search"]="搜索账单",["edit"]="编辑所选",["delete"]="删除所选",
        ["save"]="保存表单",["previous"]="上月",["next"]="下月",["global"]="全局记账"
    };
    internal record Options(bool Enabled,bool Local,bool Global,Dictionary<string,BindingKey> Keys,HashSet<string>? Paused=null);
    internal static Options Defaults()=>new(true,true,false,new(){
        ["new"]=new(ModifierKeys.Control,Key.N),["search"]=new(ModifierKeys.Control,Key.F),
        ["edit"]=new(ModifierKeys.Control,Key.E),["delete"]=new(ModifierKeys.None,Key.Delete),
        ["save"]=new(ModifierKeys.Control,Key.S),["previous"]=new(ModifierKeys.Control,Key.Left),
        ["next"]=new(ModifierKeys.Control,Key.Right)
    });
    private Options keys=Defaults();
    private string OptionsFile=>Path.Combine(Path.GetDirectoryName(store.DataFile)!,"shortcuts.json");
    internal Options CurrentKeys=>keys;
    internal bool Registered=>registered!=0;
    private int registered;
    private IntPtr handle;
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    private static BindingKey? GlobalKey(Options o)=>o.Enabled && o.Global && o.Paused?.Contains("global")!=true?o.Keys.GetValueOrDefault("global"):null;

    internal void InitShortcuts()
    {
        if(handle!=IntPtr.Zero) return;
        handle=new WindowInteropHelper(this).EnsureHandle();
        HwndSource.FromHwnd(handle)?.AddHook(OnHotKey);
        LoadKeys();
        PreviewKeyDown+=LocalKey;
        Closing+=(_,_)=>ReleaseGlobal();
    }
    internal void ReleaseGlobal()
    {
        if(registered!=0) UnregisterHotKey(handle,registered);
        registered=0;
    }
    internal Action<string>? TestNotice {get;set;}
    private void Notice(string message)
    {
        if(TestNotice!=null) TestNotice(message);
        else Prompt.Show(this,message,"快捷键");
    }
    internal void LoadKeys()
    {
        keys=Defaults();
        try
        {
            string? json=store.LoadShortcuts();
            var legacy=json==null && File.Exists(OptionsFile);
            if(legacy) json=File.ReadAllText(OptionsFile);
            if(json!=null) keys=ParseKeys(json);
            if(legacy || json==null)
            {
                if(legacy || book.Accounts.Count>0) store.Backup(true);
                store.SaveShortcuts(JsonSerializer.Serialize(keys));
            }
        }
        catch(Exception) { Notice("快捷键设置未能完整加载或保存，请检查设置。"); }
        ApplyKeys(keys,false);
    }

    internal static Options ParseKeys(string json)
    {
        var saved=JsonSerializer.Deserialize<Options>(json);
        if(saved?.Keys==null || saved.Keys.Any(p=>!Names.ContainsKey(p.Key) || p.Value==null ||
            !Valid(p.Key,p.Value)) || saved.Keys.Values.Distinct().Count()!=saved.Keys.Count ||
            saved.Paused?.Any(x=>!Names.ContainsKey(x))==true) throw new InvalidDataException();
        return saved;
    }

    internal static bool Valid(string action,BindingKey k)
    {
        if(!Enum.IsDefined(k.Key) || (int)k.Mods is <0 or >15 || KeyInterop.VirtualKeyFromKey(k.Key)==0 ||
            k.Key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
                Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.ImeProcessed or Key.Escape) return false;
        if(k.Mods is ModifierKeys.None or ModifierKeys.Shift && k.Key is not (>=Key.F1 and <=Key.F24 or Key.Delete)) return false;
        if(action=="global" && (k.Mods==ModifierKeys.None || k.Key==Key.F12)) return false;
        if(action is "save" or "global" && (k.Key is Key.Delete or Key.Back ||
            (k.Mods.HasFlag(ModifierKeys.Control) && k.Key is Key.C or Key.V or Key.X or Key.A or Key.Z or Key.Y))) return false;
        return true;
    }
    private Action<BindingKey>? recordGlobal;
    private IntPtr OnHotKey(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled)
    {
        if(msg==0x0312 && registered!=0 && w.ToInt32()==registered)
        {
            handled=true;
            if(recordGlobal!=null && GlobalKey(keys) is BindingKey active) {recordGlobal(active);return IntPtr.Zero;}
            Dispatcher.InvokeAsync(()=>{
                if(locked || covered || !IsEnabled || !IsVisible || ActiveSheet!=null || OwnedWindows.Count!=0 || registered==0 || w.ToInt32()!=registered) return;
                if(WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
                Activate();
                OpenEditor(book.Accounts.Count==0);
            });
        }
        return IntPtr.Zero;
    }
    internal bool ApplyKeys(Options next,bool persist=true)
    {
        int proposed=registered;
        var key=GlobalKey(next);
        if(key==null) proposed=0;
        else if(registered==0 || key!=GlobalKey(keys))
        {
            proposed=registered==701?702:701;
            if(!RegisterHotKey(handle,proposed,(uint)key.Mods|0x4000,(uint)KeyInterop.VirtualKeyFromKey(key.Key)))
            {
                Notice("全局快捷键注册失败，可能已被占用。原配置已保留，请修改后重试。");
                RenderKeys();
                return false;
            }
        }
        try
        {
            if(persist)
            {
                store.SaveShortcuts(JsonSerializer.Serialize(next));
            }
        }
        catch(Exception)
        {
            if(proposed!=0 && proposed!=registered) UnregisterHotKey(handle,proposed);
            Notice("设置无法保存，保留原有配置。");
            RenderKeys();
            return false;
        }
        if(registered!=0 && registered!=proposed) ReleaseGlobal();
        registered=proposed;
        keys=next;
        RenderKeys();
        return true;
    }
    private string? Match(KeyEventArgs e)
    {
        return e.IsRepeat?null:Resolve(BindingKey.From(e),false);
    }
    internal string? Resolve(BindingKey key,bool text)
    {
        if(text || !keys.Enabled || !keys.Local) return null;
        return keys.Keys.FirstOrDefault(p=>p.Key!="global" && keys.Paused?.Contains(p.Key)!=true && p.Value==key).Key;
    }
    private void LocalKey(object sender,KeyEventArgs e)
    {
        if(locked || covered || ActiveSheet!=null || e.IsRepeat) return;
        switch(Resolve(BindingKey.From(e),Keyboard.FocusedElement is TextBoxBase or PasswordBox or ComboBox or DatePicker))
        {
            case "new": e.Handled=true;NewBill(this,e);break;
            case "search": e.Handled=true;Nav.SelectedIndex=1;Keyword.Focus();Keyword.SelectAll();break;
            case "edit" when Rows.IsVisible && Rows.SelectedItem!=null: e.Handled=true;Edit(this,e);break;
            case "delete" when Rows.IsVisible && Rows.SelectedItem!=null: e.Handled=true;Delete(this,e);break;
            case "previous" when Nav.SelectedIndex==0: e.Handled=true;Prev(this,e);break;
            case "next" when Nav.SelectedIndex==0: e.Handled=true;Next(this,e);break;
        }
    }

    internal string Status(string id)
    {
        if(!keys.Keys.ContainsKey(id)) return "未设置";
        if(!keys.Enabled || keys.Paused?.Contains(id)==true || !(id=="global"?keys.Global:keys.Local)) return "已暂停";
        return id=="global" && registered==0?"注册失败":"已生效";
    }

    internal bool Bind(string id,BindingKey? next,Window owner,Func<string,bool>? confirm=null)
    {
        if(!Names.ContainsKey(id) || next!=null && !Valid(id,next)) return false;
        var map=new Dictionary<string,BindingKey>(keys.Keys);
        var disabled=new HashSet<string>(keys.Paused??[]);
        disabled.Remove(id);
        map.Remove(id);
        if(next!=null)
        {
            var other=map.FirstOrDefault(p=>p.Value==next).Key;
            if(other!=null)
            {
                var prompt=$"将 {next} 从“{Names[other]}”改绑到“{Names[id]}”？原动作将变为未设置。";
                if(!(confirm?.Invoke(prompt)??(Prompt.Show(owner,prompt,"快捷键冲突",MessageBoxButton.YesNo,
                    MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes))) return false;
                map.Remove(other);
                disabled.Remove(other);
            }
            map[id]=next;
        }
        return ApplyKeys(keys with {Keys=map,Paused=disabled});
    }

    private void RenderKeys()
    {
        var panel=ShortcutPanel;
        panel.Children.Clear();
        panel.Children.Add(new TextBlock {Text="快捷键",FontSize=18,FontWeight=UiFonts.Bold,Margin=new Thickness(0,18,0,10)});
        var toggles=new WrapPanel();
        panel.Children.Add(toggles);
        void Toggle(string title,bool value,Func<bool,Options> change)
        {
            var box=new CheckBox { Content=title,IsChecked=value,Margin=new Thickness(0,6,22,12) };
            box.Click+=(_,_)=>ApplyKeys(change(box.IsChecked==true));
            toggles.Children.Add(box);
        }
        Toggle("总开关",keys.Enabled,x=>keys with { Enabled=x });
        Toggle("程序内",keys.Local,x=>keys with { Local=x });
        Toggle("全局",keys.Global,x=>keys with { Global=x });
        Button Action(string name,Action run)
        {
            var b=new Button {Content=name};
            b.Click+=(_,_)=>run();
            return b;
        }
        foreach(var (id,name) in Names)
        {
            var line=new DockPanel { Background=Surface,Margin=new Thickness(0,1,0,1) };
            void Right(Button button)
            {
                button.Padding=new Thickness(9,6,9,6);
                DockPanel.SetDock(button,Dock.Right);
                line.Children.Add(button);
            }
            Right(Action("默认",()=>Bind(id,Defaults().Keys.GetValueOrDefault(id),this)));
            Right(Action("清除",()=>Bind(id,null,this)));
            Right(Action("修改",()=>RecordKey(id)));
            bool paused=keys.Paused?.Contains(id)==true;
            var toggle=Action(paused?"启用":"暂停",()=>{
                var disabled=new HashSet<string>(keys.Paused??[]);
                if(paused) disabled.Remove(id); else disabled.Add(id);
                ApplyKeys(keys with {Paused=disabled});
            });
            toggle.IsEnabled=keys.Keys.ContainsKey(id);
            Right(toggle);
            var label=keys.Keys.GetValueOrDefault(id)?.ToString()??"—";
            var status=Status(id);
            if(id=="global" && status=="注册失败") Right(Action("重试",()=>ApplyKeys(keys,false)));
            var scope=id=="global"?"全局":id=="save"?"表单":id is "delete" or "edit"?"列表":id is "next" or "previous"?"首页":"程序内";
            line.Children.Add(new TextBlock {Text=$"{name}  ·  {scope}    {label}    {status}",TextWrapping=TextWrapping.Wrap,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)});
            panel.Children.Add(line);
        }
        var group=new WrapPanel();
        void Ask(string action,Options options)
        {
            if(Prompt.Show(this,"确认"+action+"？","快捷键",MessageBoxButton.YesNo,MessageBoxImage.Question,
                MessageBoxResult.No)==MessageBoxResult.Yes) ApplyKeys(options);
        }
        group.Children.Add(Action("全部清除",()=>Ask("清除全部快捷键",keys with {Keys=new()})));
        group.Children.Add(Action("恢复默认",()=>Ask("恢复默认快捷键",Defaults())));
        panel.Children.Add(group);
    }

    private void RecordKey(string action)
    {
        var wrap=new StackPanel {Margin=new Thickness(20)};
        var dialog=Prompt.Shell(this,"修改快捷键",wrap,440);
        wrap.Children.Add(Prompt.Heading("修改快捷键 · "+Names[action],false));
        var preview=new TextBlock {Text="请按组合键，按 Esc 取消",FontSize=16,TextWrapping=TextWrapping.Wrap};
        wrap.Children.Add(preview);
        var ok=new Button {Content="应用",IsEnabled=false};
        wrap.Children.Add(ok);
        wrap.Children.Add(new Button {Content="取消",IsCancel=true});
        BindingKey? candidate=null;
        void Capture(BindingKey k)
        {
            if(k.Key==Key.Escape) {dialog.Close();return;}
            ok.IsEnabled=false;
            candidate=null;
            if(!Valid(action,k))
            {
                preview.Text="请使用有效组合键，避开文本编辑键。";
                return;
            }
            var other=keys.Keys.FirstOrDefault(p=>p.Key!=action && p.Value==k).Key;
            candidate=k;
            preview.Text=other==null?k.ToString():$"{k} 已分配给“{Names[other]}”。应用后可确认改绑。";
            ok.IsEnabled=true;
        }
        dialog.PreviewKeyDown+=(_,e)=>{ e.Handled=true;Capture(BindingKey.From(e)); };
        ok.Click+=(_,_)=>{
            if(candidate==null) return;
            if(Bind(action,candidate,this)) dialog.Close();
        };
        recordGlobal=Capture;
        try { dialog.ShowDialog(); } finally { recordGlobal=null; }
    }
}
