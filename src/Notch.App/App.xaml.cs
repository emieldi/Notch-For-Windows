using System.IO;
using System.Net.Http;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Notch.App.ViewModels;
using Notch.Core;
using Notch.Infrastructure.Windows;

namespace Notch.App;
public partial class App : Application
{
    private Mutex? singleton;
    private EventWaitHandle? activate;
    private RegisteredWaitHandle? waiter;
    private ServiceProvider? services;
    private bool ownsMutex;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        TaskbarTheme.Apply();
        try
        {
            string? Option(string name) { var index = Array.IndexOf(e.Args, name); return index >= 0 && index + 1 < e.Args.Length ? e.Args[index + 1] : null; }
            var displaySmoke = e.Args.Contains("--smoke-displays");
            var smokeTest = e.Args.Contains("--smoke-test") || displaySmoke;
            if(smokeTest && e.Args.Contains("--smoke-animations")) Motion.DiagnosticOverride=true;
            var uiTest = smokeTest || e.Args.Contains("--ui-test") || Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "Notch.UiTest";
            var dataRoot = Option("--data-root") ?? (uiTest ? Path.Combine(AppContext.BaseDirectory, "ui-test-data") : null);
            void Stage(string stage)
            {
                var root = dataRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Notch");
                Directory.CreateDirectory(Path.Combine(root, "Logs"));
                File.AppendAllText(Path.Combine(root, "Logs", "startup.log"), $"{DateTimeOffset.UtcNow:O} {stage}\n");
            }
            Stage("startup");
            var suffix = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
            if (dataRoot is not null) suffix += "-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(dataRoot))))[..12];
            singleton = new Mutex(true, "Global\\WindowsNotch-" + suffix, out ownsMutex);
            activate = new EventWaitHandle(false, EventResetMode.AutoReset, "Global\\WindowsNotch-Activate-" + suffix);
            if (!ownsMutex) { activate.Set(); Shutdown(); return; }
            Stage("single-instance acquired");
            var collection = new ServiceCollection();
            collection.AddSingleton(new LocalStore(dataRoot)); collection.AddSingleton<SettingsStore>();
            collection.AddSingleton<MediaProvider>(); collection.AddSingleton<CodexUsageClient>(); collection.AddSingleton<ActivityTracker>(); collection.AddSingleton<CodexActivityInbox>();
            collection.AddSingleton<IMediaProvider>(provider => provider.GetRequiredService<MediaProvider>());
            collection.AddSingleton<ICodexUsageClient>(provider => provider.GetRequiredService<CodexUsageClient>());
            collection.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(15) }); collection.AddSingleton<WeatherProvider>(); collection.AddSingleton<ILocationProvider, WindowsLocationProvider>(); collection.AddSingleton<IUserInteraction, UserInteraction>(); collection.AddSingleton<MainViewModel>();
            services = collection.BuildServiceProvider();
            await services.GetRequiredService<LocalStore>().InitializeAsync(); await services.GetRequiredService<SettingsStore>().LoadAsync();
            if (smokeTest)
            {
                // Explicit smoke runs always use a separate data root and never prompt for location/account access.
                var smokeSettings = services.GetRequiredService<SettingsStore>().Value;
                smokeSettings.UsageEnabled = false; smokeSettings.LocationPermissionRequested = true;
                smokeSettings.LocationPermissionGranted = false;
                smokeSettings.SelectedTab = 0; smokeSettings.MusicSection = 0;
            }
            Stage("storage ready");
            if (Option("--diagnose") is { } report)
            {
                await Diagnostics.RunAsync(services, report); Shutdown(); return;
            }
            var vm = services.GetRequiredService<MainViewModel>();
            Stage("view model ready");
            var window = new ShellWindow { DataContext = vm, ShowInTaskbar = uiTest }; MainWindow = window;
            Stage("view ready");
            window.Show(); var controller = new ShellController(window, vm, diagnosticMode: smokeTest);
            Stage("shell shown");
            waiter = ThreadPool.RegisterWaitForSingleObject(activate, (_, _) => Dispatcher.BeginInvoke(controller.Expand), null, Timeout.Infinite, false);
            DispatcherUnhandledException += (_, args) => { args.Handled = true; vm.Status = "An operation failed. Your editor contents remain available. " + args.Exception.GetType().Name; };
            await vm.InitializeAsync();
            Stage("content ready");
            if (e.Args.Contains("--expanded") || uiTest) controller.Expand();
            if (displaySmoke) await Diagnostics.DisplaysAsync(window, vm, controller, Option("--smoke-report") ?? Path.Combine(dataRoot!, "displays.json"));
            else if (smokeTest) await Diagnostics.SmokeAsync(window, vm, controller, Option("--smoke-report") ?? Path.Combine(dataRoot!, "smoke.json"), e.Args.Contains("--smoke-music"));
        }
        catch (Exception ex)
        {
            MessageBox.Show("Windows Notch could not start.\n" + ex.Message, "Windows Notch", MessageBoxButton.OK, MessageBoxImage.Error); Shutdown(1);
        }
    }
    protected override void OnExit(ExitEventArgs e)
    {
        waiter?.Unregister(null); activate?.Dispose();
        if (ownsMutex) { try { singleton?.ReleaseMutex(); } catch (ApplicationException) { } } singleton?.Dispose();
        // Async providers are explicitly stopped by the shell before normal exit.
        if (services is not null) services.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.OnExit(e);
    }
}
