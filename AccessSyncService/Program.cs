using AccessSyncService.Extensions;
using AccessSyncService.Models;
using AccessSyncService.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

// 代码中显式配置 Serilog：从 appsettings.json 读取 + 强制追加 Console
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(
        new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .Build()
    )
    //.WriteTo.Console(
    //    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);

    builder.Logging.ClearProviders();
    builder.Logging.AddSerilog(Log.Logger);  // Serilog 内部已包含 Console + File

    builder.Services.Configure<AccessSyncOptions>(
        builder.Configuration.GetSection(AccessSyncOptions.SectionName));
    builder.Services.AddAccessSyncServices();
    builder.Services.AddHostedService<AccessSyncBackgroundService>();

    var host = builder.Build();
    await host.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "AccessSyncService 启动失败");
}
finally
{
    await Log.CloseAndFlushAsync();
}