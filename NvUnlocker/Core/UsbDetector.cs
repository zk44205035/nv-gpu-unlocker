using System.Runtime.InteropServices;

namespace NvUnlocker.Core;

/// <summary>
/// 可移动存储卷信息。
/// </summary>
public class DriveInfo
{
    public char Letter { get; init; }
    public string VolumeLabel { get; init; }
    public long TotalBytes { get; init; }
    public string FileSystem { get; init; }

    public string Display => $"{Letter}:\\  [{VolumeLabel}]  {FileSystem}  {FormatSize(TotalBytes)}";
    public bool IsFat32 => string.Equals(FileSystem, "FAT32", StringComparison.OrdinalIgnoreCase);

    private static string FormatSize(long b)
    {
        if (b < 1024L * 1024 * 1024) return $"{b / 1024.0 / 1024:F1} MB";
        return $"{b / 1024.0 / 1024 / 1024:F2} GB";
    }
}

public static class UsbDetector
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern uint GetDriveType(string lpRootPathName);

    private const uint DRIVE_REMOVABLE = 2;

    /// <summary>
    /// 枚举所有可移动盘（U 盘），含卷标、文件系统、容量。
    /// </summary>
    public static List<DriveInfo> GetRemovableDrives()
    {
        var result = new List<DriveInfo>();
        foreach (var drive in System.IO.DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Removable) continue;
            // 双重确认：用 GetDriveType 再次校验
            if (GetDriveType(drive.Name) != DRIVE_REMOVABLE) continue;
            if (!drive.IsReady) continue;

            string label = "无卷标";
            try { if (!string.IsNullOrWhiteSpace(drive.VolumeLabel)) label = drive.VolumeLabel; } catch { }

            result.Add(new DriveInfo
            {
                Letter = drive.Name[0],
                VolumeLabel = label,
                TotalBytes = drive.TotalSize,
                FileSystem = drive.DriveFormat,
            });
        }
        return result;
    }

    /// <summary>
    /// 获取所有固定盘（系统盘所在类型），用于硬拦截：禁止选系统盘。
    /// </summary>
    public static HashSet<char> GetFixedDrives()
    {
        var set = new HashSet<char>();
        foreach (var drive in System.IO.DriveInfo.GetDrives())
        {
            if (drive.DriveType == DriveType.Fixed)
                set.Add(drive.Name[0]);
        }
        return set;
    }

    /// <summary>
    /// 系统盘符。
    /// </summary>
    public static char SystemDriveLetter =>
        Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))?.FirstOrDefault() ?? 'C';
}
