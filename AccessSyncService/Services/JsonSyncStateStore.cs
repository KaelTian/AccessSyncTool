using AccessSyncService.Models;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace AccessSyncService.Services;

public class JsonSyncStateStore : ISyncStateStore
{
    private readonly string _stateFilePath;
    private readonly ILogger<JsonSyncStateStore> _logger;
    private readonly Dictionary<string, SyncState> _states = new();
    private readonly object _lock = new();

    public JsonSyncStateStore(ILogger<JsonSyncStateStore> logger, string? stateFilePath = null)
    {
        _logger = logger;
        // 默认放在程序目录下的 sync-state.json
        _stateFilePath = stateFilePath ?? Path.Combine(AppContext.BaseDirectory, "sync-state.json");
        LoadAll();
    }

    public SyncState? GetState(string sourceName)
    {
        lock (_lock)
        {
            _states.TryGetValue(sourceName, out var state);
            return state;
        }
    }

    public void SaveState(SyncState state)
    {
        lock (_lock)
        {
            _states[state.Name] = state;
            PersistAll();
        }
    }

    public void LoadAll()
    {
        if (!File.Exists(_stateFilePath))
        {
            _logger.LogInformation("状态文件不存在，初始化空状态: {Path}", _stateFilePath);
            return;
        }

        try
        {
            var json = File.ReadAllText(_stateFilePath);
            var root = JsonSerializer.Deserialize<SyncStateRoot>(json);
            if (root?.States != null)
            {
                lock (_lock)
                {
                    _states.Clear();
                    foreach (var s in root.States)
                        _states[s.Name] = s;
                }
                _logger.LogInformation("加载 {Count} 条同步状态", root.States.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "加载状态文件失败，使用空状态: {Path}", _stateFilePath);
        }
    }

    public void PersistAll()
    {
        try
        {
            var dir = Path.GetDirectoryName(_stateFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            SyncStateRoot root;
            lock (_lock)
            {
                root = new SyncStateRoot { States = _states.Values.ToList() };
            }

            var json = JsonSerializer.Serialize(root, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            File.WriteAllText(_stateFilePath, json);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "保存状态文件失败: {Path}", _stateFilePath);
        }
    }
}