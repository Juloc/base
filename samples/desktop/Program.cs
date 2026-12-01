using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Base.Desktop;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) => args is ["--smoke"] ? Smoke() : DesktopApplication.Run(CreateWindow);

    private static DesktopWindow CreateWindow()
    {
        var heading = new TextBlock { Text = "Base Desktop", FontSize = 28 };
        var status = new TextBlock { Text = "The window follows your system theme.", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var button = new Button { Content = "Check the desktop window" };
        button.Click += (_, _) => status.Text = "The desktop window is ready.";
        return new DesktopWindow("Base Desktop", new StackPanel
        {
            Margin = new Thickness(24), Spacing = 12, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, Children = { heading, status, button }
        });
    }

    private static int Smoke()
    {
        using var stopping = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = DesktopServer.StartAsync(Path.Combine(AppContext.BaseDirectory, "wwwroot"), app =>
        {
            app.MapPost("/api/smoke", () =>
            {
                ready.TrySetResult();
                stopping.CancelAfter(TimeSpan.FromMilliseconds(250));
                return Results.NoContent();
            });
        }).GetAwaiter().GetResult();
        try
        {
            var result = DesktopWindow.Run("Base Desktop", server.Address, stopping.Token);
            return ready.Task.IsCompletedSuccessfully ? result : 1;
        }
        finally { server.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
    }
}
