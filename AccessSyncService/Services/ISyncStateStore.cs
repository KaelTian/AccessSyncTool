using AccessSyncService.Models;

namespace AccessSyncService.Services;

public interface ISyncStateStore
{
    /// <summary>获取指定源的上次同步状态，不存在返回 null</summary>
    SyncState? GetState(string sourceName);

    /// <summary>保存同步状态</summary>
    void SaveState(SyncState state);

    /// <summary>加载所有状态（启动时调用）</summary>
    void LoadAll();

    /// <summary>持久化所有状态（程序退出前调用）</summary>
    void PersistAll();
}