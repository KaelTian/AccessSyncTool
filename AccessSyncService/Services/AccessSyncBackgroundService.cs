using AccessSyncService.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AccessSyncService.Services;

public class AccessSyncBackgroundService : BackgroundService
{
    private readonly ILogger<AccessSyncBackgroundService> _logger;
    private readonly AccessSyncOptions _options;
    private readonly IAccessFileValidator _validator;
    private readonly ISyncStateStore _stateStore;
    private readonly IHostEnvironment _env;

    public AccessSyncBackgroundService(
        ILogger<AccessSyncBackgroundService> logger,
        IOptions<AccessSyncOptions> options,
        IAccessFileValidator validator,
        ISyncStateStore stateStore,
        IHostEnvironment env)
    {
        _logger = logger;
        _options = options.Value;
        _validator = validator;
        _stateStore = stateStore;
        _env = env;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("========================================");
        _logger.LogInformation("AccessSyncService 已启动");
        _logger.LogInformation("环境: {Environment}", _env.EnvironmentName);
        _logger.LogInformation("同步间隔: {Interval} 分钟", _options.SyncIntervalMinutes);
        _logger.LogInformation("配置源数量: {Count}", _options.Sources.Count(s => s.Enabled));
        _logger.LogInformation("========================================");

        // 首次启动先执行一次全量同步
        await ExecuteSyncRoundAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(_options.SyncIntervalMinutes), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            await ExecuteSyncRoundAsync(stoppingToken);
        }

        _logger.LogInformation("AccessSyncService 已停止");
    }

    private async Task ExecuteSyncRoundAsync(CancellationToken ct)
    {
        var sources = _options.Sources.Where(s => s.Enabled).ToList();
        if (sources.Count == 0)
        {
            _logger.LogWarning("没有启用的同步源，跳过");
            return;
        }

        foreach (var source in sources)
        {
            try
            {
                await SyncSingleSourceAsync(source, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "同步源 [{Name}] 异常终止", source.Name);
            }
        }
    }

    private async Task SyncSingleSourceAsync(SyncSource source, CancellationToken ct)
    {
        _logger.LogInformation("\n>>> [{Name}] 开始同步流程", source.Name);
        var sw = System.Diagnostics.Stopwatch.StartNew();

        // ---------- 1. 前置检查 ----------
        if (!File.Exists(source.RemotePath))
        {
            _logger.LogWarning("[{Name}] 远程文件不存在: {Path}", source.Name, source.RemotePath);
            return;
        }

        double remoteSizeMb = _validator.GetFileSizeMb(source.RemotePath);
        _logger.LogInformation("[{Name}] 远程文件大小: {Size:F2} MB", source.Name, remoteSizeMb);

        if (source.MaxFileSizeMb > 0 && remoteSizeMb > source.MaxFileSizeMb)
        {
            _logger.LogWarning("[{Name}] 文件大小 {Size:F2}MB 超过限制 {Limit}MB，跳过",
                source.Name, remoteSizeMb, source.MaxFileSizeMb);
            return;
        }

        // 读取当前远程文件信息
        var remoteInfo = new FileInfo(source.RemotePath);
        long currentSize = remoteInfo.Length;
        DateTime currentWriteTime = remoteInfo.LastWriteTimeUtc;

        // ---------- 2. 【增量检测】比对上次成功同步的状态 ----------
        var lastState = _stateStore.GetState(source.Name);
        // 【新增】本地文件存在性检查：文件被删了必须重新同步
        if (!File.Exists(source.LocalPath))
        {
            _logger.LogWarning("[{Name}] 本地文件不存在，强制全量同步（可能被人为删除或磁盘清理）", source.Name);
            // 直接走到全量同步，不进入增量比对
        }
        else if (lastState != null && lastState.LastSyncSuccess)
        {
            // 同时比对 Size 和 LastWriteTime，双重保险
            bool sizeUnchanged = lastState.LastRemoteSize == currentSize;
            bool timeUnchanged = lastState.LastRemoteWriteTimeUtc == currentWriteTime;

            if (sizeUnchanged && timeUnchanged)
            {
                _logger.LogInformation(
                    "[{Name}] 远程文件未变化（Size={Size} bytes, WriteTime={WriteTime:yyyy-MM-dd HH:mm:ss}），跳过同步",
                    source.Name, currentSize, currentWriteTime);
                return;
            }
            else
            {
                _logger.LogInformation(
                    "[{Name}] 远程文件已变化: Size {OldSize}→{NewSize}, WriteTime {OldTime:yyyy-MM-dd HH:mm:ss}→{NewTime:yyyy-MM-dd HH:mm:ss}",
                    source.Name,
                    lastState.LastRemoteSize, currentSize,
                    lastState.LastRemoteWriteTimeUtc, currentWriteTime);
            }
        }
        else
        {
            _logger.LogInformation("[{Name}] 无历史成功状态或上次同步失败，执行全量同步", source.Name);
        }

        // ---------- 3. 远程文件锁定状态仅记录（共享模式 .ldb 必然存在） ----------
        bool remoteLocked = _validator.IsFileLocked(source.RemotePath);
        _logger.LogDebug("[{Name}] 远程文件锁定状态: {Locked}（共享模式下 .ldb 存在属于正常，不阻断）",
            source.Name, remoteLocked ? "被锁定" : "未锁定");

        // ---------- 4. 远程文件稳定性检测 ----------
        bool isStable = await _validator.IsFileStableAsync(
            source.RemotePath,
            source.StabilityCheckIntervalMs,
            source.StabilityCheckCount,
            ct);

        if (!isStable)
        {
            _logger.LogWarning("[{Name}] 远程文件正在活跃写入（大小变化），跳过本次同步", source.Name);
            return;
        }

        // ---------- 5. 本地文件占用检测（MES 是否正在访问） ----------
        if (File.Exists(source.LocalPath) && _validator.IsFileLocked(source.LocalPath))
        {
            _logger.LogWarning("[{Name}] 本地文件正被 MES 占用，跳过本次同步", source.Name);
            return;
        }

        // ---------- 6. 确保目录存在 ----------
        EnsureDirectory(source.TempPath);
        EnsureDirectory(source.LocalPath);

        // ---------- 7. 清理本地残留 .ldb ----------
        var localLdb = Path.ChangeExtension(source.LocalPath, ".ldb");
        if (File.Exists(localLdb))
        {
            try
            {
                File.Delete(localLdb);
                _logger.LogInformation("[{Name}] 清理本地残留 .ldb", source.Name);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[{Name}] 无法清理 .ldb，可能仍被占用", source.Name);
            }
        }

        // ---------- 8. 复制到临时文件 ----------
        _logger.LogInformation("[{Name}] 复制远程文件到临时路径...", source.Name);
        try
        {
            File.Copy(source.RemotePath, source.TempPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[{Name}] 复制失败", source.Name);
            return;
        }

        // ---------- 9. 验证临时文件完整性 ----------
        _logger.LogInformation("[{Name}] 验证临时文件完整性...", source.Name);
        if (!_validator.ValidateMdbIntegrity(source.TempPath, out var error))
        {
            _logger.LogError("[{Name}] 验证失败: {Error}，丢弃临时文件", source.Name, error);
            SafeDelete(source.TempPath);
            return;
        }

        // ---------- 10. 二次占用检测（验证期间 MES 可能连上了） ----------
        if (File.Exists(source.LocalPath) && _validator.IsFileLocked(source.LocalPath))
        {
            _logger.LogWarning("[{Name}] 验证期间本地文件被占用，放弃替换", source.Name);
            SafeDelete(source.TempPath);
            return;
        }

        // ---------- 11. 安全覆盖替换（引入备份与回滚机制） ----------
        _logger.LogInformation("[{Name}] 开始安全替换本地文件...", source.Name);

        string backupPath = source.LocalPath + ".bak";
        bool hasBackup = false;

        try
        {
            // 如果本地文件存在，先瞬间将其重命名为 .bak 备份
            if (File.Exists(source.LocalPath))
            {
                if (File.Exists(backupPath)) SafeDelete(backupPath);
                File.Move(source.LocalPath, backupPath);
                hasBackup = true;
            }

            // 把验证通过的临时文件移到正式位置
            File.Move(source.TempPath, source.LocalPath);

            // 替换成功，安全删除备份文件
            if (hasBackup) SafeDelete(backupPath);

            _logger.LogInformation("[{Name}] 同步成功，耗时 {ElapsedMs}ms", source.Name, sw.ElapsedMilliseconds);

            // 【保存成功状态】
            _stateStore.SaveState(new SyncState
            {
                Name = source.Name,
                LastRemoteSize = currentSize,
                LastRemoteWriteTimeUtc = currentWriteTime,
                LastSyncTimeUtc = DateTime.UtcNow,
                LastSyncSuccess = true,
                LastLocalPath = source.LocalPath
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[{Name}] 替换本地文件失败，尝试回滚...", source.Name);

            // 失败回滚：如果备份文件存在，且本地由于意外变空了，把旧文件挪回来
            if (hasBackup && !File.Exists(source.LocalPath) && File.Exists(backupPath))
            {
                try { File.Move(backupPath, source.LocalPath); _logger.LogInformation("[{Name}] 已成功回滚至原本地文件", source.Name); } catch { /* ignore */ }
            }

            // 清理临时产生的垃圾
            SafeDelete(source.TempPath);

            _stateStore.SaveState(new SyncState
            {
                Name = source.Name,
                LastSyncSuccess = false,
                LastSyncTimeUtc = DateTime.UtcNow
            });
        }
    }

    private static void EnsureDirectory(string filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return;
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    private static void SafeDelete(string path)
    {
        try { File.Delete(path); } catch { /* ignore */ }
    }
}