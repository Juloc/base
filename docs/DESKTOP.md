# Desktop development

`Base.Desktop` provides the Avalonia application lifetime, the platform window frame, the system theme and Fluent controls. Desktop apps run in the operating-system user's session. They can display Avalonia controls directly or host bundled web screens during migration.

## Try the sample

```sh
dotnet run --project samples/desktop/StartDesktopApp.csproj
dotnet run --project samples/desktop/StartDesktopApp.csproj -- --smoke
```

The sample opens an Avalonia button in a native window. Smoke mode additionally opens the embedded view and waits for its bundled page to call the local API. On Linux with no display, run the smoke command under `xvfb-run -a`.

- Windows uses the WebView2 Runtime for bundled web screens.
- macOS uses the system WKWebView for bundled web screens.
- Linux uses X11 or XWayland by default. For bundled web screens install WPE WebKit or GTK 3 and WebKitGTK 4.1, as described in the [Avalonia platform prerequisites](https://docs.avaloniaui.net/docs/app-development/embedding-web-content#platform-prerequisites).

## Add to an app

Run `scripts/sync-base.sh /path/to/app --desktop` for an app with a Base snapshot. `--head` can preview the working tree before a release. Later syncs preserve desktop opt-in. Add a project reference to the copied `base/src/Base.Desktop/Base.Desktop.csproj`.

Set `[STAThread]` on the executable's entry point and call `DesktopApplication.Run` with a factory that creates an Avalonia window. `DesktopWindow` supplies the starting geometry and platform frame. The factory runs on the UI thread after Avalonia initializes. Request shutdown with the cancellation token when the application needs to stop the event loop.

For bundled screens, a `DesktopServer` serves the app's assets and API on loopback. `DesktopWindow.Run` loads the private session address. Use relative asset and API paths. Write requests need the exact local Origin and `X-Base: 1`. The desktop view allows top-level navigation inside the session and suppresses browser popups. Keep the window at normal user privilege. App-specific platform adapters own any privileged operations.

Avalonia and Avalonia WebView are MIT-licensed. Distributions include their license texts and the notices for their transitive native runtimes. See NuGet's dependency metadata for the exact versions in the consumer's package lock.
