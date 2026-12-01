using Avalonia.Controls;

namespace Base.Desktop;

/// <summary>The default Base window. Apps can use it for Avalonia controls or bundled web screens.</summary>
public sealed class DesktopWindow : Window
{
    public DesktopWindow(string title, Control content)
    {
        Title = title;
        Width = 1180;
        Height = 820;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = content;
    }

    public static int Run(string title, Uri address, CancellationToken stopping = default) =>
        DesktopApplication.Run(() => new DesktopWindow(title, CreateWebView(address)), stopping);

    private static NativeWebView CreateWebView(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttp || address.Host != "127.0.0.1" ||
            !address.AbsolutePath.EndsWith('/') || address.AbsolutePath == "/" || address.UserInfo.Length != 0)
            throw new ArgumentException("Use the private session address from DesktopServer.", nameof(address));

        var view = new NativeWebView();
        view.NavigationStarted += (_, args) => args.Cancel = args.Request is not { IsAbsoluteUri: true } request || !address.IsBaseOf(request);
        view.NewWindowRequested += (_, args) => args.Handled = true;
        view.Source = address;
        return view;
    }
}
