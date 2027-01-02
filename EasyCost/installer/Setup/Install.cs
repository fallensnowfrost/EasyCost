using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using EasyCost.Desktop;
using Microsoft.Win32;

namespace EasyCost.Setup;

internal static class Install
{
    const string AppKey = @"HKEY_CURRENT_USER\Software\EasyCost";
    static readonly string DefaultProgram = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","EasyCost");
    public static string ProgramDir => Path.TrimEndingDirectorySeparator(Registry.GetValue(AppKey,"InstallDir",null) as string ?? DefaultProgram);
    public static string Version => Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
    public static bool Existing => File.Exists(Path.Combine(StorageLocation.Current,"Data","ledger.db"));

    static string Normalize(string input)
    {
        if (!Path.IsPathFullyQualified(input) || input.StartsWith(@"\\") || input.IndexOfAny(['"', '*','?','[',']']) >= 0)
            throw new IOException("请选择本机磁盘中的完整文件夹路径。");
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(input));
        if (path.Length > 180 || path.Length <= 3 || path.Split('\\').Any(x => x.EndsWith('.') || x.EndsWith(' ')))
            throw new IOException("请选择磁盘根目录下的子文件夹，路径不超过 180 个字符，且不能以空格或点结尾。");
        return path;
    }
    static bool Same(string a,string b) => a.Equals(b,StringComparison.OrdinalIgnoreCase);
    static bool Overlap(string a,string b) => (a+"\\").StartsWith(b+"\\",StringComparison.OrdinalIgnoreCase)
                                         || (b+"\\").StartsWith(a+"\\",StringComparison.OrdinalIgnoreCase);
    static void Writable(string path)
    {
        Directory.CreateDirectory(path);
        using var probe = new FileStream(Path.Combine(path,Path.GetRandomFileName()),FileMode.CreateNew,
            FileAccess.Write,FileShare.None,4096,FileOptions.DeleteOnClose);
    }
    static void CopyFolder(string from,string to)
    {
        if (!Directory.Exists(from)) return;
        if (File.GetAttributes(from).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("数据目录包含链接，无法安全复制。请沿用原保存位置。");
        Directory.CreateDirectory(to);
        foreach (var item in Directory.EnumerateFileSystemEntries(from))
        {
            var attr = File.GetAttributes(item);
            if (attr.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("请移除数据目录中的链接后再试。");
            var target = Path.Combine(to,Path.GetFileName(item));
            if (attr.HasFlag(FileAttributes.Directory)) CopyFolder(item,target);
            else
            {
                File.Copy(item,target,false);
                using var source = File.OpenRead(item);
                using var copy = File.OpenRead(target);
                if (!SHA256.HashData(source).SequenceEqual(SHA256.HashData(copy)))
                    throw new IOException("复制校验未通过，已保留原账本。");
            }
        }
    }
    public static void Run(string program,string data)
    {
        program = Normalize(program);
        data = Normalize(data);
        var old = StorageLocation.Current;
        bool change = !Same(old,data);
        if (Overlap(program,data) || Overlap(program,old) || Overlap(ProgramDir,data) || (change && Overlap(old,data)))
            throw new IOException("程序和账本请分别选择独立目录，新旧账本目录也不能互相包含。");
        if (Directory.Exists(program) && Directory.EnumerateFileSystemEntries(program).Any() &&
            !(Same(program,ProgramDir) && Registry.GetValue(AppKey,"Version",null) != null))
            throw new IOException("程序目录已有文件，请新建空文件夹或选择原安装目录。");
        if (change && Directory.Exists(data) && Directory.EnumerateFileSystemEntries(data).Any())
            throw new IOException("新账本目录必须为空，以免覆盖已有数据。");
        if (Registry.GetValue(AppKey,"Version",null) as string == Version && !Same(program,ProgramDir))
            throw new IOException("此版本已安装。如需更换程序目录，请先卸载，账本会保留。");
        Writable(program);
        Writable(data);
        using var sourceLock = Directory.Exists(old)
            ? new FileStream(Path.Combine(old,"ledger.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None) : null;
        using var targetLock = change
            ? new FileStream(Path.Combine(data,"ledger.lock"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose) : null;
        if (change)
        {
            CopyFolder(Path.Combine(old,"Data"),Path.Combine(data,"Data"));
            CopyFolder(Path.Combine(old,"Backups"),Path.Combine(data,"Backups"));
        }
        string temp = Directory.CreateTempSubdirectory("EasyCost-").FullName;
        string msi = Path.Combine(temp,"EasyCost.msi");
        try
        {
            using (var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("Installer.msi")!)
            using (var output = File.Create(msi)) payload.CopyTo(output);
            // MSI expects the value quoted separately, not the entire PROPERTY=value argument.
            var log = Path.Combine(Path.GetTempPath(),"EasyCost-Setup-"+Guid.NewGuid()+".log");
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"))
            {
                UseShellExecute=false, CreateNoWindow=true,
                Arguments=$"/i \"{msi}\" /qn /norestart /L*v \"{log}\" INSTALLFOLDER=\"{program}\""
            };
            using var proc = Process.Start(start)!;
            proc.WaitForExit();
            if (proc.ExitCode is not (0 or 3010))
                throw new IOException($"Windows 安装失败（{proc.ExitCode}）。请退出简账后重试。日志位于 {log}");
            try { File.Delete(log); } catch (IOException) { }
            if (!File.Exists(Path.Combine(program,"EasyCost.exe")) || !Same(ProgramDir,program))
                throw new IOException("未能确认程序安装位置，已保留原账本设置。");
            Registry.SetValue(StorageLocation.Key,"Root",data);
        }
        finally
        {
            try { File.Delete(msi); Directory.Delete(temp); } catch (IOException) { }
        }
    }
}
