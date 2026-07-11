using Microsoft.Extensions.Logging;
using System.Data;
using System.Data.OleDb;

namespace AccessSyncService.Services;

public class AccessFileValidator : IAccessFileValidator
{
    private readonly ILogger<AccessFileValidator> _logger;

    public AccessFileValidator(ILogger<AccessFileValidator> logger)
    {
        _logger = logger;
    }

    public bool IsFileLocked(string path)
    {
        if (!File.Exists(path)) return false;
        try
        {
            // 尝试以 "独占" 方式打开。如果成功，说明没有任何进程持有写锁
            using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) == 32 || (ex.HResult & 0xFFFF) == 33)
        {
            // 32=ERROR_SHARING_VIOLATION, 33=ERROR_LOCK_VIOLATION
            _logger.LogDebug("文件被锁定: {Path}, HResult={HResult}", path, ex.HResult);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogDebug("文件锁定检测异常: {Path}, {Message}", path, ex.Message);
            return true;
        }
    }

    public async Task<bool> IsFileStableAsync(string path, int intervalMs, int checks, CancellationToken ct)
    {
        if (!File.Exists(path)) return false;
        if (checks < 2) checks = 2;

        var sizes = new List<long>();
        for (int i = 0; i < checks; i++)
        {
            var info = new FileInfo(path);
            sizes.Add(info.Length);
            _logger.LogDebug("稳定性检测 [{File}] 第{Index}次: {Size} bytes",
                Path.GetFileName(path), i + 1, info.Length);

            if (i < checks - 1)
                await Task.Delay(intervalMs, ct);
        }

        bool stable = sizes.All(s => s == sizes[0]);
        _logger.LogInformation("稳定性检测 [{File}]: {Result}, 大小={Size} bytes, 检测{Count}次",
            Path.GetFileName(path), stable ? "稳定" : "不稳定", sizes[0], checks);
        return stable;
    }

    public bool ValidateMdbIntegrity1(string path, out string? errorMessage)
    {
        errorMessage = null;
        if (!File.Exists(path))
        {
            errorMessage = "文件不存在";
            return false;
        }

        try
        {
            // 恢复你原先正常的连接字符串，去掉末尾那个惹祸的配置
            var connStr = $"Provider=Microsoft.ACE.OLEDB.12.0;Data Source={path};Persist Security Info=False;";

            using (OleDbConnection conn = new OleDbConnection(connStr))
            {
                conn.Open();

                using var schema = conn.GetSchema("Tables");
                int tableCount = schema.Rows.Count;

                _logger.LogInformation("MDB 验证通过 [{Path}]: {Count} 个表", path, tableCount);

                conn.Close();

                // 【核心优化】在这里通过静态方法，强制释放该连接池中的所有物理链接
                OleDbConnection.ReleaseObjectPool();

                return tableCount >= 0;
            }
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            _logger.LogError(ex, "MDB 验证失败 [{Path}]", path);
            return false;
        }
    }

    public bool ValidateMdbIntegrity(string path, out string? errorMessage)
    {
        errorMessage = null;
        if (!File.Exists(path))
        {
            errorMessage = "文件不存在";
            return false;
        }

        try
        {
            // OLE DB Services=-4 禁用连接池，验证完即走，不残留
            var connStr = $"Provider=Microsoft.ACE.OLEDB.12.0;Data Source={path};OLE DB Services=-4;";

            using (OleDbConnection conn = new OleDbConnection(connStr))
            {
                conn.Open();  // 能打开 = 文件头格式正确、未损坏
                conn.Close();
            }

            _logger.LogInformation("MDB 验证通过 [{Path}]", path);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            _logger.LogError(ex, "MDB 验证失败 [{Path}]", path);
            return false;
        }
    }

    public double GetFileSizeMb(string path)
    {
        if (!File.Exists(path)) return 0;
        return new FileInfo(path).Length / (1024.0 * 1024.0);
    }
}