using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Tokpal;

internal enum GuardMode { On, Warn, Off }

internal sealed record Config
{
    public GuardMode Mode { get; init; } = GuardMode.On;
    public bool Pet { get; init; } = true;
    public bool Trim { get; init; } = true;
    public int WarnAt { get; init; } = 100_000;
    public int BlockAt { get; init; } = 200_000;

    public bool IsValid => WarnAt > 0 && BlockAt > WarnAt && Enum.IsDefined(Mode);
}

internal sealed record SessionState
{
    public string Project { get; init; } = "";
    public string Transcript { get; init; } = "";
    /// <summary>Highest threshold already announced: 0 none, 1 warn, 2 block.</summary>
    public int Announced { get; init; }
}

/// <summary>All files the tool owns. They live in the user's profile, never in a repository.</summary>
internal sealed class Store(string root)
{
    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public string Root { get; } = root;
    public string SessionsDir => Path.Combine(Root, "sessions");
    public string ConfigPath => Path.Combine(Root, "config.json");

    public static Store Default() => new(
        Environment.GetEnvironmentVariable("TOKPAL_HOME") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".tokpal"));

    public Config LoadConfig()
    {
        var config = Read<Config>(ConfigPath);
        return config is { IsValid: true } ? config : new Config();
    }

    public void SaveConfig(Config config) => Write(ConfigPath, config);

    public SessionState LoadSession(string id) => Read<SessionState>(SessionPath(id)) ?? new SessionState();

    public void SaveSession(string id, SessionState state) => Write(SessionPath(id), state);

    private string SessionPath(string id) => Path.Combine(SessionsDir, Hash(id) + ".json");

    /// <summary>The chat with the latest activity whose project is one of these folders.</summary>
    public SessionState? LatestSession(string[] folders)
    {
        if (!Directory.Exists(SessionsDir)) return null;
        var wanted = folders.Select(Normalize).ToHashSet(StringComparer.Ordinal);
        SessionState? latest = null;
        var latestAt = DateTime.MinValue;
        foreach (var file in new DirectoryInfo(SessionsDir).EnumerateFiles("*.json"))
        {
            if (Read<SessionState>(file.FullName) is not { Project.Length: > 0, Transcript.Length: > 0 } state) continue;
            if (!wanted.Contains(Normalize(state.Project))) continue;
            // A new chat has no transcript yet, so its own record counts as activity too.
            var written = File.GetLastWriteTimeUtc(state.Transcript);
            var at = written > file.LastWriteTimeUtc ? written : file.LastWriteTimeUtc;
            if (at > latestAt) (latest, latestAt) = (state, at);
        }
        return latest;
    }

    /// <summary>Keeps the full text of a shortened output, so nothing is lost.</summary>
    public string SaveOutput(string text, DateTime nowUtc)
    {
        var path = Path.Combine(Root, "outputs", $"{nowUtc:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.txt");
        WriteAtomic(path, text);
        return path.Replace('\\', '/');
    }

    public string HandoffDir(string project) => Path.Combine(Root, "handoffs", Hash(Normalize(project)));

    public void Prune(DateTime nowUtc)
    {
        DeleteOld(SessionsDir, "*.json", nowUtc.AddDays(-14));
        DeleteOld(Path.Combine(Root, "outputs"), "*.txt", nowUtc.AddDays(-2));
        DeleteOld(Path.Combine(Root, "handoffs"), "*.md", nowUtc.AddDays(-30));
    }

    private static void DeleteOld(string dir, string pattern, DateTime before)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var file in Directory.EnumerateFiles(dir, pattern, SearchOption.AllDirectories))
        {
            try { if (File.GetLastWriteTimeUtc(file) < before) File.Delete(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static T? Read<T>(string path) where T : class
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) : null; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    private static void Write<T>(string path, T value) => WriteAtomic(path, JsonSerializer.Serialize(value, Json));

    public static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, text, Utf8);
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    private static string Normalize(string project)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(project));
        return OperatingSystem.IsWindows() ? full.ToUpperInvariant() : full;
    }

    // Hashing keeps untrusted ids and paths out of file names.
    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..24].ToLowerInvariant();
}
