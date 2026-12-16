using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tokpal;

/// <summary>Shows and applies the recommended defaults in the developer's own Claude Code settings.</summary>
internal sealed class ClaudeSettings(string path)
{
    private const string StatusCommand = "tokpal statusline";
    private static readonly string[] Folders = ["node_modules", "dist", "bin", "obj"];
    private static readonly string[] FolderRules = [.. Folders.Select(f => $"Read(**/{f}/**)")];
    private static readonly string[] ProtectRules = ["Edit(~/.claude/plugins/**)", "Edit(~/.tokpal/config.json)"];
    private static readonly string[] Items = ["model", "effort", "folders", "statusline", "protect"];

    public static ClaudeSettings Default() => new(Path.Combine(
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } custom
            ? custom : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"),
        "settings.json"));

    public string Describe()
    {
        var s = Load();
        var deny = Deny(s);
        var text = new StringBuilder($"Settings file: {path}\n\n");
        Line("model", Show(s["model"]), "opus");
        Line("effort", Show(s["effortLevel"]), "medium");
        Line("folders", Has(deny, FolderRules) ? "blocked" : "not all blocked", "Claude can't read " + string.Join(", ", Folders));
        Line("statusline", s["statusLine"] is null ? "not set" : IsOurs(s) ? "tokpal" : "your own (will be kept)", "pet and chat size, CLI only");
        Line("protect", Has(deny, ProtectRules) ? "on" : "off", "Claude's edit tools can't change the plugin or guard settings");
        return text.ToString();

        void Line(string name, string now, string recommended) =>
            text.Append($"{name,-11} now: {now}\n{"",-11} recommended: {recommended}\n");
    }

    public string Apply(string[] items, string backupDir)
    {
        if (items is ["all"]) items = Items;
        if (items.Except(Items).FirstOrDefault() is { } unknown)
            throw new UserError($"Unknown item: {unknown}. Use all, or any of: {string.Join(", ", Items)}.");

        var s = Load();
        var before = s.ToJsonString();
        var notes = new List<string>();
        foreach (var item in items.Distinct())
        {
            switch (item)
            {
                case "model": s["model"] = "opus"; break;
                case "effort": s["effortLevel"] = "medium"; break;
                case "folders": AddDeny(s, FolderRules); break;
                case "protect": AddDeny(s, ProtectRules); break;
                case "statusline" when s["statusLine"] is null:
                    s["statusLine"] = new JsonObject { ["type"] = "command", ["command"] = StatusCommand }; break;
                case "statusline" when !IsOurs(s):
                    notes.Add("You already have a status line, so it was kept."); break;
            }
        }
        if (s.ToJsonString() == before) return string.Join("\n", [.. notes, "Nothing to change."]);

        if (File.Exists(path))
        {
            Directory.CreateDirectory(backupDir);
            var backup = Path.Combine(backupDir, $"settings-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
            File.Copy(path, backup);
            notes.Add($"Backup: {backup}");
        }
        // Follow a symlinked settings file instead of replacing the link.
        var target = File.Exists(path) ? new FileInfo(path).ResolveLinkTarget(true)?.FullName ?? path : path;
        Store.WriteAtomic(target, s.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }) + "\n");
        notes.Add("Settings saved. They apply to new chats.");
        return string.Join("\n", notes);
    }

    private JsonObject Load()
    {
        if (!File.Exists(path)) return [];
        try
        {
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return [];
            return JsonNode.Parse(text) as JsonObject ?? throw new UserError($"{path} is not a JSON object. Nothing was changed.");
        }
        catch (JsonException) { throw new UserError($"{path} is not valid JSON. Nothing was changed."); }
    }

    private static string Show(JsonNode? node) => node?.ToString() ?? "not set";
    private static bool IsOurs(JsonObject s) => (s["statusLine"] as JsonObject)?["command"]?.ToString() == StatusCommand;
    private static string[] Deny(JsonObject s) =>
        (s["permissions"] as JsonObject)?["deny"] is JsonArray a ? [.. a.Select(n => n?.ToString() ?? "")] : [];
    private static bool Has(string[] deny, string[] rules) => rules.All(deny.Contains);

    private static void AddDeny(JsonObject s, string[] rules)
    {
        if (s["permissions"] is null) s["permissions"] = new JsonObject();
        if (s["permissions"] is not JsonObject permissions) throw new UserError("\"permissions\" has an unexpected format. Nothing was changed.");
        if (permissions["deny"] is null) permissions["deny"] = new JsonArray();
        if (permissions["deny"] is not JsonArray deny) throw new UserError("\"permissions.deny\" has an unexpected format. Nothing was changed.");
        var existing = Deny(s);
        foreach (var rule in rules.Except(existing)) deny.Add((JsonNode)rule);
    }
}
