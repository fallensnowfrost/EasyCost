using Microsoft.Win32;
using System.IO;

namespace EasyCost.Desktop;

internal static class StorageLocation
{
    // Keep this outside the MSI component so reinstall and portable builds find the same ledger.
    public const string Key = @"HKEY_CURRENT_USER\Software\EasyCost\Storage";
    public static string Default => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EasyCost");
    public static string Current
    {
        get
        {
            if (Registry.GetValue(Key,"Root",null) is not string path) return Default;
            if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path))
                throw new DirectoryNotFoundException("账本目录不可用，请检查磁盘连接和文件权限。");
            return path;
        }
    }
}
