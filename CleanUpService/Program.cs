using CleanUpService;
using CleanUpService.Cleanup;
using CleanUpService.Logging;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSystemd();

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
});
builder.Logging.AddPublishFolderFileLogger();

builder.Services.Configure<CleanupOptions>(
    builder.Configuration.GetSection(CleanupOptions.SectionName));
builder.Services.AddSingleton<ICleanupRunner, CleanupRunner>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
