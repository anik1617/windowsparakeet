using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using WindowParakeet.Core;
using WindowParakeet.Core.Media;

namespace WindowParakeet.App.Web;

/// <summary>
/// Shows one page of the interface and passes messages between it and <see cref="Api"/>. The page comes from the
/// app's own "ui" folder. Nothing is loaded from the internet, and it cannot navigate anywhere else.
/// </summary>
internal sealed class AppView : IDisposable
{
    private const string Origin = "https://app.windowparakeet.example";
    private const string MediaOrigin = "https://media.windowparakeet.example";
    // The page needs nothing from the internet, but the browser's own services contact Microsoft: for updates, and to
    // look up the Windows account. This makes every web address unknown and turns the account features off. The two
    // addresses above never need looking up. Check with Get-NetTCPConnection after changing it: there must be none.
    private const string Offline = "--host-resolver-rules=\"MAP * ~NOTFOUND\" --disable-background-networking --disable-component-update --disable-domain-reliability --disable-sync " +
        "--disable-features=msOneAuthWAM,msForceOneAuthWAM,msLazyLoadOneAuthInWebView,msLoadOneAuthInBackground,msImplicitSignin,msEdgeOSAccountInfoSubstrate,msSingleSignOnForOSPrimaryAccountOnly";
    private static Task<CoreWebView2Environment>? _environment;

    private readonly Api _api;
    private readonly string _page;
    private readonly ContentControl _host;
    private readonly CancellationTokenSource _closed = new();
    private readonly WebView2 _web = new() { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x0F, 0x1B, 0x18) };
    private bool _loaded;

    public CancellationToken Closed => _closed.Token;
    public bool IsReady { get; private set; }

    public AppView(Api api, ContentControl host, string page)
    {
        (_api, _host, _page) = (api, host, page);
        host.Content = _web;
        _ = StartAsync();
    }

    private static Task<CoreWebView2Environment> Environment => _environment ??= CoreWebView2Environment.CreateAsync(null,
        Path.Combine(AppPaths.Home, "webview"),
        new CoreWebView2EnvironmentOptions
        {
            AdditionalBrowserArguments = Offline,
            IsCustomCrashReportingEnabled = true, // crash reports stay on this PC
        });

    private async Task StartAsync()
    {
        try
        {
            var environment = await Environment;
            // A private profile keeps nothing on disk and is not tied to the Windows account.
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            await _web.EnsureCoreWebView2Async(environment, options);
            if (_closed.IsCancellationRequested) return;
            var core = _web.CoreWebView2;
            var s = core.Settings;
            s.AreBrowserAcceleratorKeysEnabled = false;
            s.AreDefaultContextMenusEnabled = false;
            s.IsGeneralAutofillEnabled = s.IsPasswordAutosaveEnabled = false;
            s.IsStatusBarEnabled = false;
            s.IsSwipeNavigationEnabled = false;
            s.IsReputationCheckingRequired = false; // only local pages are shown, so there is nothing to look up online
            s.AreHostObjectsAllowed = false;
#if !DEBUG
            s.AreDevToolsEnabled = false;
#endif
            core.SetVirtualHostNameToFolderMapping(new Uri(Origin).Host, Path.Combine(AppContext.BaseDirectory, "ui"), CoreWebView2HostResourceAccessKind.Deny);
            core.AddWebResourceRequestedFilter(MediaOrigin + "/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnMedia;
            core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(Origin + "/", StringComparison.Ordinal);
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.WebMessageReceived += OnMessage;
            core.ProcessFailed += (_, e) =>
            {
                App.Log(new InvalidOperationException($"The interface stopped: {e.ProcessFailedKind}"));
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited && !_closed.IsCancellationRequested) core.Reload();
            };
            _loaded = true;
            _api.Attach(this);
            core.Navigate($"{Origin}/index.html?page={_page}");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowProblem("WindowParakeet needs the Microsoft Edge WebView2 Runtime, which is normally part of Windows.\nInstall it from microsoft.com, then open WindowParakeet again.");
        }
        catch (Exception e) when (!_closed.IsCancellationRequested)
        {
            App.Log(e);
            ShowProblem($"The window could not be shown. Quit WindowParakeet from the tray and open it again.\n\n{e.Message}");
        }
        catch (Exception) { /* the window was closed while it was starting */ }
    }

    private void ShowProblem(string text) => _host.Content = new TextBlock
    {
        Text = text, Foreground = System.Windows.Media.Brushes.White, FontSize = 14, TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(32), VerticalAlignment = VerticalAlignment.Center,
    };

    private async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(Origin + "/", StringComparison.Ordinal)) return;
        var files = e.AdditionalObjects?.OfType<CoreWebView2File>().Select(f => f.Path).ToList() ?? [];
        using var message = JsonDocument.Parse(e.WebMessageAsJson);
        var id = message.RootElement.GetProperty("id").GetInt32();
        IsReady = true;
        var method = message.RootElement.GetProperty("method").GetString()!;
        // A file dialog opened inside this event would block the browser, so the work starts right after it.
        await Dispatcher.Yield(DispatcherPriority.Normal);
        try { Post(new { id, result = await _api.CallAsync(this, method, message.RootElement.GetProperty("args"), files) }); }
        catch (OperationCanceledException) { Post(new { id, cancelled = true }); }
        catch (Exception error) { Post(new { id, error = error.Message }); }
    }

    public void Send(string name, object? data) => Post(new { name, data });

    private void Post(object message)
    {
        if (_loaded && !_closed.IsCancellationRequested) _web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message, Api.Json));
    }

    /// <summary>Plays recordings in the page. Files are found by transcript id, so the page can never ask for another path.</summary>
    private async void OnMedia(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var deferral = e.GetDeferral();
        var environment = _web.CoreWebView2.Environment;
        try
        {
            var uri = new Uri(e.Request.Uri);
            var path = Guid.TryParse(uri.AbsolutePath.Trim('/'), out var id) ? await _api.MediaPathAsync(id, uri.Query.Contains("converted"), Closed) : null;
            if (path is null || !File.Exists(path)) { e.Response = environment.CreateWebResourceResponse(null, 404, "Not found", ""); return; }

            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var range = e.Request.Headers.Contains("Range") ? e.Request.Headers.GetHeader("Range") : null;
            if (ByteRange.Parse(range, file.Length) is not { } part)
            {
                e.Response = environment.CreateWebResourceResponse(null, 416, "Range not satisfiable", $"Content-Range: bytes */{file.Length}");
                return;
            }
            var content = new byte[part.Length];
            file.Position = part.Start;
            await file.ReadExactlyAsync(content, Closed);
            e.Response = environment.CreateWebResourceResponse(new MemoryStream(content), 206, "Partial content",
                $"Content-Type: {ContentType(path)}\nAccept-Ranges: bytes\nCache-Control: no-store\nContent-Range: bytes {part.Start}-{part.Start + part.Length - 1}/{file.Length}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException or InvalidDataException)
        {
            if (!_closed.IsCancellationRequested) e.Response = environment.CreateWebResourceResponse(null, 500, "Could not read the file", "");
        }
        finally { deferral.Complete(); }
    }

    private static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp3" => "audio/mpeg", ".m4a" => "audio/mp4", ".aac" => "audio/aac", ".wav" => "audio/wav", ".flac" => "audio/flac",
        ".ogg" or ".opus" => "audio/ogg", ".mp4" or ".m4v" or ".mov" => "video/mp4", ".webm" or ".mkv" => "video/webm",
        _ => "application/octet-stream",
    };

    public void Dispose()
    {
        if (_closed.IsCancellationRequested) return;
        _closed.Cancel();
        _api.Detach(this);
        _host.Content = null;
        _web.Dispose();
    }
}
