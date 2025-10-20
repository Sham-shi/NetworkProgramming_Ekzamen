using OrderProcessor;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .WriteTo.File("logs/processor_.log", rollingInterval: RollingInterval.Day)
    .CreateLogger();

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog(Log.Logger);
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
await host.RunAsync();