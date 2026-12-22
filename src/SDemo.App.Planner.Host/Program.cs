using System.ComponentModel;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using SDemo.App.Planner.Contracts;
using SDemo.App.Planner.Core;
using SDemo.App.Planner.Mcp;
using SDemo.App.Planner.Storage;
using SDemo.App.Planner.Web;

namespace SDemo.App.Planner.Host;

internal static class Program
{
    private const string MutexName = "SDemo.App.sdemo.planner";
    private const string AppTokenEnvironmentVariable = "SDEMO_APP_TOKEN";

    [STAThread]
    private static int Main(string[] args)
    {
        var headless = HasFlag(args, "--headless");
        var instance = GetOption(args, "--instance");
        var databasePath = GetOption(args, "--db") ?? PlannerPaths.DatabasePath;

        var mutexName = instance is null ? MutexName : $"{MutexName}.{instance}";
        using var mutex = new Mutex(initiallyOwned: true, mutexName, out var createdNew);
        if (!createdNew)
        {
            PlannerLog.Warn("已有实例在运行，第二个进程退出。");
            return 0;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            PlannerLog.Error("未处理异常", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            PlannerLog.Error("未观察的任务异常", e.Exception);
            e.SetObserved();
        };

        var token = Environment.GetEnvironmentVariable(AppTokenEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(token))
        {
            token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        }

        PlannerStore store;
        try
        {
            store = new PlannerStore(databasePath);
            store.Migrate();
        }
        catch (Exception ex)
        {
            PlannerLog.Error($"数据库迁移失败：{databasePath}", ex);
            if (!headless)
            {
                MessageBox.Show($"planner.db 迁移失败：\n{ex.Message}\n\n路径：{databasePath}", "sdemo.planner",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }

            return 2;
        }

        var service = new PlannerService(store);
        try
        {
            var purged = service.PurgeExpired();
            if (purged > 0)
            {
                PlannerLog.Info($"启动清理：{purged} 条超过回收站保留期");
            }
        }
        catch (Exception ex)
        {
            PlannerLog.Warn($"启动清理失败：{ex.Message}");
        }

        var exportPath = GetOption(args, "--export-ics");
        if (!string.IsNullOrWhiteSpace(exportPath))
        {
            try
            {
                var full = service.ExportIcsToFile(exportPath);
                PlannerLog.Info($"ICS 已导出：{full}");
                Console.WriteLine(full);
                return 0;
            }
            catch (Exception ex)
            {
                PlannerLog.Error($"ICS 导出失败：{exportPath}", ex);
                Console.Error.WriteLine(ex.Message);
                return 4;
            }
        }

        var mcp = new McpServer(service);
        using var server = new AppServer(token, service, mcp, PlannerConstants.AppId, PlannerConstants.AppVersion);

        try
        {
            server.Start();
        }
        catch (Exception ex)
        {
            PlannerLog.Error("app 面启动失败", ex);
            if (!headless)
            {
                MessageBox.Show($"无法启动本地 MCP 服务：\n{ex.Message}", "sdemo.planner",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }

            return 3;
        }

        // 后台把 Planner 的 sdemo.kb 链接登记到 KB；KB 未启动时自动跳过，稍后重试。
        using var kbRefSync = new KbRefSyncLoop(store, PlannerLog.Info);

        // v0.12：ADO 独立云端目录（项目 / 迭代 / 任务 / Bug）+ 持续刷新 + 云端写回；headless 也跑。
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        var adoClient = new AdoClient(http);
        var adoService = new AdoService(store, adoClient);
        var cleanup = adoService.CleanupLegacyMirror();
        if (cleanup.Projects > 0 || cleanup.Todos > 0)
        {
            PlannerLog.Info($"已软删旧 ADO 镜像：项目 {cleanup.Projects}、任务 {cleanup.Todos}");
        }

        using var adoLoop = new AdoAutoSyncLoop(adoService, PlannerLog.Info);
        adoLoop.Start();

        HubServer? hub = null;
        try
        {
            hub = new HubServer(PlannerConstants.AppId, token, service, server.Port);
            hub.StartAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            PlannerLog.Error("Hub 面启动失败，桌面组件不可用", ex);
            hub = null;
        }

        if (headless)
        {
            using var done = new ManualResetEventSlim(false);
            server.ShutdownRequested = done.Set;
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                done.Set();
            };

            PlannerLog.Info($"headless 模式就绪（db={databasePath}）");
            try
            {
                done.Wait();
            }
            finally
            {
                if (hub is not null)
                {
                    hub.StopAsync().GetAwaiter().GetResult();
                }
            }

            return 0;
        }

        var services = new ServiceCollection();
        services.AddWpfBlazorWebView();
        services.AddSingleton(service);
        services.AddSingleton<PlannerUi>();
        services.AddSingleton(http);
        services.AddSingleton<HolidaySyncService>();
        services.AddSingleton(adoClient);
        services.AddSingleton(adoService);
        services.AddSingleton<IPlatformFiles, DesktopPlatformFiles>();
        var lifecycle = new HostAppLifecycle();
        services.AddSingleton<IAppLifecycle>(lifecycle);
        services.AddSingleton<IThemeHost, HostThemeBridge>();
        services.AddScoped<ThemeService>();
        using var provider = services.BuildServiceProvider();

        return RunDesktop(server, service, provider, lifecycle, hub, adoService);
    }

    private static int RunDesktop(
        AppServer server,
        PlannerService service,
        IServiceProvider services,
        HostAppLifecycle lifecycle,
        HubServer? hub,
        AdoService adoService)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        // EF Core 首次建模 + 各查询首次编译要 1–3 秒；这里在窗口出现前先在后台线程做掉，
        // 否则首页 OnInitialized 里的同步取数会把窗口冻住一两秒。
        WarmUpQueries(service);

        MainWindow? main = null;
        TrayIcon? tray = null;
        var allowClose = false;

        var reminders = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(30),
        };
        reminders.Tick += (_, _) =>
        {
            PumpReminders(service);
            PumpAdoNotices(adoService);
        };

        void WireMain(MainWindow window)
        {
            window.Closing += (_, e) =>
            {
                if (allowClose)
                {
                    return;
                }

                // 关闭主窗口只收进托盘；提醒依赖进程继续活着。
                e.Cancel = true;
                window.Hide();
                PlannerLog.Info("主窗口已收进托盘，日常提醒继续运行");
            };

            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(main, window))
                {
                    main = null;
                }
            };
        }

        void OpenMain()
        {
            if (main is null)
            {
                main = new MainWindow(services);
                WireMain(main);
            }

            main.Show();
            if (main.WindowState == WindowState.Minimized)
            {
                main.WindowState = WindowState.Normal;
            }

            main.Activate();
        }

        if (hub is not null)
        {
            hub.ShowMainWindow = () => app.Dispatcher.Invoke(() =>
            {
                OpenMain();
                return true;
            });
        }

        main = new MainWindow(services);
        WireMain(main);

        void ExitApp()
        {
            allowClose = true;
            tray?.Dispose();
            tray = null;
            main?.Close();
            app.Shutdown();
        }

        lifecycle.ExitRequested = () => app.Dispatcher.BeginInvoke(new Action(ExitApp));

        server.ShutdownRequested = () => app.Dispatcher.BeginInvoke(new Action(ExitApp));

        app.MainWindow = main;
        tray = new TrayIcon(OpenMain, ExitApp);

        try
        {
            reminders.Start();
            PumpReminders(service);
            PumpAdoNotices(adoService);

            // 必须让 Application 的事件循环先启动，再让窗口承载 WebView2；
            // 提前 Show() 会触发 EnsureCoreWebView2Async 的时序异常。
            app.Run(main);
        }
        finally
        {
            reminders.Stop();
            tray?.Dispose();
            tray = null;
            if (hub is not null)
            {
                hub.StopAsync().GetAwaiter().GetResult();
            }

            server.Stop();
            AppServer.DeleteRuntimeFile(PlannerConstants.AppId);
            PlannerLog.Info("应用退出");
        }

        return 0;
    }

    /// <summary>
    /// 预热数据层：EF Core 首次建模和各查询首次编译是一次性成本（实测首页冷启动 3 秒），
    /// 提前跑一遍，页面渲染时就不会再卡 UI 线程。
    /// </summary>
    private static void WarmUpQueries(PlannerService service)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var now = DateTimeOffset.Now;
            service.Home();
            service.ListProjects();
            service.ListIterations();
            service.ListRoutines(DateOnly.FromDateTime(now.LocalDateTime));
            service.ListTodos(new TodoQuery { Status = "all", Limit = PlannerConstants.MaxListLimit });
            service.CalendarRange(now.AddDays(-7), now.AddDays(35));
            service.ListHolidays(now.Year);
            service.Stats();
            service.ListDeletedTodos();
            service.ListDeletedEvents();
            service.ListDrafts();
        }
        catch (Exception ex)
        {
            PlannerLog.Info($"预热查询失败：{ex.Message}");
        }

        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        PlannerLog.Info($"预热查询完成：{elapsed:F0}ms");
    }

    private static void PumpReminders(PlannerService service)
    {
        try
        {
            var due = service.CollectDueReminders();
            if (due.Count > 0)
            {
                PlannerLog.Info($"触发 {due.Count} 条日常提醒：{string.Join("、", due.Select(r => r.Title))}");
                ReminderToastWindow.ShowReminders(due);
            }
        }
        catch (Exception ex)
        {
            PlannerLog.Error("提醒检查失败", ex);
        }
    }

    private static void PumpAdoNotices(AdoService ado)
    {
        try
        {
            var notices = ado.CollectNotices();
            if (notices.Count == 0)
            {
                return;
            }

            var batch = notices.Take(5).ToList();
            ReminderToastWindow.ShowAdoNotices(batch);
            ado.MarkNoticesNotified(batch);
        }
        catch (Exception ex)
        {
            PlannerLog.Error("ADO 失败提醒展示失败", ex);
        }
    }

    private static bool HasFlag(string[] args, string flag) =>
        args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    private static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
            {
                return arg[(name.Length + 1)..].Trim('"');
            }

            if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                return args[i + 1].Trim('"');
            }
        }

        return null;
    }
}
