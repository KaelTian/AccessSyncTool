namespace AccessSyncService.Models;

public class AccessSyncOptions
{
    public const string SectionName = "AccessSync";

    /// <summary>全局同步间隔（分钟）</summary>
    public int SyncIntervalMinutes { get; set; } = 5;

    /// <summary>同步源列表</summary>
    public List<SyncSource> Sources { get; set; } = new();
}

public class SyncSource
{
    /// <summary>源名称（用于日志标识）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>远程 .mdb 完整路径（如 \\192.168.1.10\Share\prod.mdb）</summary>
    public string RemotePath { get; set; } = string.Empty;

    /// <summary>本地正式路径（MES 读取此文件）</summary>
    public string LocalPath { get; set; } = string.Empty;

    /// <summary>本地临时路径（复制 -> 验证 -> 替换）</summary>
    public string TempPath { get; set; } = string.Empty;

    /// <summary>是否启用</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>稳定性检测间隔（毫秒），默认 2000</summary>
    public int StabilityCheckIntervalMs { get; set; } = 2000;

    /// <summary>稳定性检测次数，默认 2（即读两次大小对比）</summary>
    public int StabilityCheckCount { get; set; } = 2;

    /// <summary>允许同步的最大文件大小（MB），0 表示不限制</summary>
    public int MaxFileSizeMb { get; set; } = 0;
}