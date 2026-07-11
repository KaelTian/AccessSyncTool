using AccessSyncService.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AccessSyncService.Extensions;

public static class ServiceExtensions
{
    public static IServiceCollection AddAccessSyncServices(this IServiceCollection services)
    {
        services.AddSingleton<IAccessFileValidator, AccessFileValidator>();
        services.AddSingleton<ISyncStateStore, JsonSyncStateStore>();
        // 默认 sync-state.json 放在程序输出目录（AppContext.BaseDirectory），跟 appsettings.json 同级。如果需要改位置，可以在 ServiceExtensions 里传路径：
        //    services.AddSingleton<ISyncStateStore>(sp =>
        //new JsonSyncStateStore(
        //    sp.GetRequiredService<ILogger<JsonSyncStateStore>>(),
        //    "C:\\MES\\Config\\sync-state.json"));
        return services;
    }
}