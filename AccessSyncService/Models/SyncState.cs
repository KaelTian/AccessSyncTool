namespace AccessSyncService.Models;

/// <summary>单个同步源的状态记录</summary>
public class SyncState
{
    /// <summary>源名称</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>上次成功同步时的远程文件大小（bytes）</summary>
    public long LastRemoteSize { get; set; }

    /// <summary>上次成功同步时的远程文件修改时间（UTC）</summary>
    public DateTime LastRemoteWriteTimeUtc { get; set; }

    /// <summary>上次成功同步时间（UTC）</summary>
    public DateTime LastSyncTimeUtc { get; set; }

    /// <summary>上次同步是否成功</summary>
    public bool LastSyncSuccess { get; set; }

    /// <summary>上次同步后的本地文件路径</summary>
    public string LastLocalPath { get; set; } = string.Empty;
}

/// <summary>状态文件根对象</summary>
public class SyncStateRoot
{
    public List<SyncState> States { get; set; } = new();
}