using Serilog;
using System.Configuration;
using System.Data;
using System.Windows;

namespace OrderClient;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Log.Logger = new LoggerConfiguration()
            .WriteTo.Console()
            .WriteTo.File("logs/client_.log", rollingInterval: RollingInterval.Day)
            .CreateLogger();
        Log.Information("OrderClient запущен");
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
