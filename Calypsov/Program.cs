using Photino.NET;
using Photino.NET.Server;
using System.Drawing;
using System.Text;
using Calypsov.Api;
using Calypsov.Repositories;
using Calypsov.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace Calypsov;
//NOTE: To hide the console window, go to the project properties and change the Output Type to Windows Application.
// Or edit the .csproj file and change the <OutputType> tag from "WinExe" to "Exe".
class Program
{
#if DEBUG
    public static bool IsDebugMode = true;
#else
    public static bool IsDebugMode = false;
#endif

    [STAThread]
    static void Main(string[] args)
    {
        // A packaged app isn't launched with its own folder as the working directory
        // (e.g. a macOS .app launched from Finder), but PhotinoServer's static file host
        // resolves "wwwroot" relative to the working directory. Pin it to the executable's
        // own directory so wwwroot (and any other relative lookup) resolves correctly
        // regardless of how the app was launched.
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);

        var app = PhotinoServer.CreateStaticFileServer(args, out string baseUrl);

        // CreateStaticFileServer already calls WebApplicationBuilder.Build() before returning
        // "app", so its DI container (app.Services) is sealed by the time we get it — there's no
        // hook to add our own registrations to it. This is a separate container, built the same
        // way ASP.NET Core builds its own (Microsoft.Extensions.DependencyInjection), just for our
        // services: register interface → implementation once here, and the container resolves
        // each constructor's dependencies automatically instead of us `new`-ing things up by hand.
        var services = new ServiceCollection();

        services.AddSingleton<ISettingRepository, SettingRepository>();

        // In-memory-backed for now; swap the storage or add real encrypt/decrypt logic behind
        // this interface later without touching the API surface below.
        services.AddSingleton<IEncryptionSettingsService, StorageEncryptionSettingsService>();
        // services.AddSingleton<IMemoryCache, MemoryCache>();
        // services.AddSingleton<IEncryptionSettingsService, MemoryEncryptionSettingsService>();

        services.AddSingleton<IBrowserProfileService, StorageBrowserProfileService>();
        services.AddSingleton<IDownloadsFolderService>(_ => new DownloadsFolderService(DownloadsFolderService.GetDefaultDownloadsFolderPath()));

        services.AddSingleton<ILogService, LogService>();

        services.AddSingleton<IAppUpdateService, AppUpdateService>();

        using var serviceProvider = services.BuildServiceProvider();

        // Resolving ILogService here (rather than lazily, on first use) is what makes the
        // "check the IsRecordLog setting and kick-start the scheduler on app start" behavior
        // actually happen at startup — LogService's constructor does that check.
        var logService = serviceProvider.GetRequiredService<ILogService>();

        // EndpointHelpers.Try(...) is the shared error-wrapper every endpoint group's body runs
        // through — giving it the log service here means every endpoint exception gets logged
        // without each Endpoints file needing its own ILogService parameter.
        Calypsov.Api.EndpointHelpers.LogService = logService;

        // Logs every /api/* request's method, path, status code, and request/response bodies.
        // Scoped to /api so this doesn't also log every static wwwroot asset request.
        app.UseApiRequestLogging(logService);

        app.MapEncryptionEndpoints(serviceProvider.GetRequiredService<IEncryptionSettingsService>());
        app.MapBrowserEndpoints(serviceProvider.GetRequiredService<IBrowserProfileService>(), serviceProvider.GetRequiredService<IEncryptionSettingsService>());
        app.MapProfileEndpoints(serviceProvider.GetRequiredService<IEncryptionSettingsService>());
        app.MapLogEndpoints(logService);
        app.MapAppEndpoints(serviceProvider.GetRequiredService<IAppUpdateService>());

        // The appUrl is set to the local development server when in debug mode.
        // This helps with hot reloading and debugging.
        // The cache-busting query string on the production URL forces the WebView to fetch a
        // fresh index.html on every launch. Without it, the WebView's HTTP cache persists across
        // app restarts (it's tied to the app's data store, not the process), so after a rebuild it
        // can keep serving an old cached index.html that references now-deleted, old-hashed asset
        // chunks (e.g. old-SettingsView-<hash>.js), causing confusing 404s and stale behavior.
        string appUrl = IsDebugMode
            ? "http://localhost:5173"
            : $"{baseUrl}/index.html?v={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        Console.WriteLine($"Serving Vue app at {appUrl}");

        // Window title declared here for visibility
        string windowTitle = "Calypsov";

        // Creating a new PhotinoWindow instance with the fluent API.
        // .Load(appUrl) is called separately below, once the server is running,
        // so the dialog endpoints can be mapped against this window first.
        var window = new PhotinoWindow()
            .SetTitle(windowTitle)
            // Resize to a percentage of the main monitor work area
            //.Resize(50, 50, "%")
            .SetUseOsDefaultSize(false)
            // The size the window returns to when the user un-maximises it.
            .SetSize(new Size(1200, 800))
            // Center window in the middle of the screen
            .Center()
            // Factory standard: every desktop app opens maximised.
            .SetMaximized(true)
            // Users can resize windows by default.
            // Let's make this one fixed instead.
            .SetResizable(true)
            .RegisterCustomSchemeHandler("app", (object sender, string scheme, string url, out string contentType) =>
            {
                contentType = "text/javascript";
                return new MemoryStream(Encoding.UTF8.GetBytes(@"
                        (() =>{
                            window.setTimeout(() => {
                                alert(`🎉 Dynamically inserted JavaScript.`);
                            }, 1000);
                        })();
                    "));
            })
            // Most event handlers can be registered after the
            // PhotinoWindow was instantiated by calling a registration 
            // method like the following RegisterWebMessageReceivedHandler.
            // This could be added in the PhotinoWindowOptions if preferred.
            .RegisterWebMessageReceivedHandler((object sender, string message) =>
            {
                var window = (PhotinoWindow)sender;

                // The message argument is coming in from sendMessage.
                // "window.external.sendMessage(message: string)"
                string response = $"Received message: \"{message}\"";

                // Send a message back the to JavaScript event handler.
                // "window.external.receiveMessage(callback: Function)"
                window.SendWebMessage(response);
            });

        // Window/taskbar icon (Windows + Linux; no-op on macOS, which instead
        // gets its Dock icon from AppIcon/app.icns once the app is bundled as a .app).
        // Resolved against the executable's own directory rather than the process's
        // working directory, since a packaged .app is not launched from its own folder.
        // Only set when the file exists: SetIconFile throws for a missing file, and a missing
        // icon must never stop the app from opening (issue #1).
        var iconFilePath = Path.Combine(AppContext.BaseDirectory, "AppIcon", "app.ico");
        if (File.Exists(iconFilePath))
        {
            window.SetIconFile(iconFilePath);
        }

        app.MapDialogEndpoints(window);

        app.RunAsync();

        window.Load(appUrl); // Can be used with relative path strings or "new URI()" instance to load a website.

        window.WaitForClose(); // Starts the application event loop
    }
}
