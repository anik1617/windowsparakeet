namespace WindowParakeet.Core;

/// <summary>Where the app keeps its data. Set WINDOWPARAKEET_HOME to relocate everything.</summary>
public static class AppPaths
{
    public static string Home { get; } = ResolveHome();
    public static string Database => Path.Combine(Home, "windowparakeet.db");
    public static string Settings => Path.Combine(Home, "settings.json");
    public static string Meetings => Path.Combine(Home, "meetings");
    public static string Media => Path.Combine(Home, "media");
    public static string Tools => Path.Combine(Home, "tools");
    public static string Logs => Path.Combine(Home, "logs");

    /// <summary>Models folder: a source checkout's own <c>models</c> folder wins over the installed one.</summary>
    public static string Models { get; } = ResolveModels();

    private static string ResolveHome()
    {
        var custom = Environment.GetEnvironmentVariable("WINDOWPARAKEET_HOME");
        return !string.IsNullOrWhiteSpace(custom)
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowParakeet");
    }

    private static string ResolveModels()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WindowParakeet.sln")))
            {
                var local = Path.Combine(dir.FullName, "models");
                if (Directory.Exists(local)) return local;
                break;
            }
        }
        return Path.Combine(Home, "models");
    }
}
