using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Quill.App.Services;
using Quill.App.ViewModels;
using Quill.Core.Services;

namespace Quill.App;

public partial class App : Application
{
    public static ServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var services = new ServiceCollection();
        services.AddSingleton<AppState>();
        services.AddSingleton<StatusBar>();
        services.AddSingleton<ILabelRenderer, WpfLabelRenderer>();
        services.AddSingleton<IPrintService>(sp =>
            new WindowsPrintService(sp.GetRequiredService<ILabelRenderer>(),
                                    () => sp.GetRequiredService<AppState>().Settings));
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<PrintQueueViewModel>();
        services.AddSingleton<PrintViewModel>();
        services.AddSingleton<TemplateDesignerViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<AppUpdater>();
        services.AddSingleton<MainViewModel>();
        Services = services.BuildServiceProvider();

        var state = Services.GetRequiredService<AppState>();
        state.Initialize();

        var main = Services.GetRequiredService<MainViewModel>();

        // The start-on-a-tab and start-maximized switches that sat here were removed
        // 2026-12-01: nothing used them. QUILL_STORAGE_ROOT (AppState) is the one development
        // switch left, because the checks need a scratch data folder.
        var window = new MainWindow { DataContext = main };
        MainWindow = window;
        window.Show();
        main.AnnounceStartup();
    }
}
