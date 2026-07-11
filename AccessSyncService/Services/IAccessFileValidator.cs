namespace AccessSyncService.Services;

public interface IAccessFileValidator
{
    /// <summary>检测文件是否被其他进程锁定（独占打开测试）</summary>
    bool IsFileLocked(string path);

    /// <summary>检测文件是否处于稳定状态（大小不变）</summary>
    Task<bool> IsFileStableAsync(string path, int intervalMs, int checks, CancellationToken ct);

    /// <summary>验证 .mdb 文件能否被 ACE 引擎正常打开</summary>
    bool ValidateMdbIntegrity(string path, out string? errorMessage);

    /// <summary>获取文件大小（MB）</summary>
    double GetFileSizeMb(string path);
}