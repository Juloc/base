using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Base.Desktop;

/// <summary>Runs a Base desktop app on the main thread with the platform theme and window lifetime.</summary>
public sealed class DesktopApplication : Application
{
    private readonly Func<Window> createWindow;
    private readonly CancellationToken stopping;

    private DesktopApplication(Func<Window> createWindow, CancellationToken stopping)
    {
        this.createWindow = createWindow;
        this.stopping = stopping;
    }

    public static int Run(Func<Window> createWindow, CancellationToken stopping = default)
    {
        ArgumentNullException.ThrowIfNull(createWindow);
        if (stopping.IsCancellationRequested)
            return 0;

        var callerContext = SynchronizationContext.Current;
        try
        {
            return AppBuilder.Configure(() => new DesktopApplication(createWindow, stopping))
                .UsePlatformDetect()
                .StartWithClassicDesktopLifetime([], ShutdownMode.OnMainWindowClose);
        }
        finally
        {
            // Avalonia installs a dispatcher context that cannot run continuations after the window closes.
            SynchronizationContext.SetSynchronizationContext(callerContext);
        }
    }

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = createWindow();
            var registration = stopping.Register(() => Dispatcher.UIThread.Post(() => desktop.Shutdown()));
            desktop.Exit += (_, _) => registration.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
