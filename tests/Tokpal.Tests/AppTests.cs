using System.Text.Json;
using System.Text.Json.Nodes;
using Tokpal;
using Xunit;

namespace Tokpal.Tests;

public sealed class AppTests : IDisposable
{
    private readonly TempDir _t = new();
    private readonly Dictionary<string, string> _env = [];
    private string SettingsPath => Path.Combine(_t.Path, "settings.json");
    public void Dispose() => _t.Dispose();

    private (int Code, string Out, string Err) Run(string input, params string[] args)
    {
        var o = new StringWriter(); var e = new StringWriter();
        var code = new App(new Store(Path.Combine(_t.Path, "home")), new ClaudeSettings(SettingsPath), () => input, o, e,
            k => _env.GetValueOrDefault(k)).Run(args);
        return (code, o.ToString().Trim(), e.ToString().Trim());
    }

    private string Prompt(string prompt, int size, string id = "s1") => JsonSerializer.Serialize(new
    {
        session_id = id, prompt, cwd = _t.Path,
        transcript_path = _t.File("t.jsonl", """{"type":"assistant","message":{"usage":{"input_tokens":SIZE}}}""".Replace("SIZE", size.ToString())),
    });

    [Fact]
    public void Prompt_hook_warns_once_blocks_and_allows_override()
    {
        Assert.Equal("", Run(Prompt("x", 50_000), "hook", "prompt").Out);
        Assert.Contains("systemMessage", Run(Prompt("x", 120_000), "hook", "prompt").Out);
        Assert.Equal("", Run(Prompt("x", 130_000), "hook", "prompt").Out);
        Assert.Equal("block", (string?)JsonNode.Parse(Run(Prompt("x", 210_000), "hook", "prompt").Out)!["decision"]);
        Assert.DoesNotContain("decision", Run(Prompt("x --go", 210_000), "hook", "prompt").Out);
    }

    [Fact]
    public void Guard_command_is_answered_by_the_hook()
    {
        Assert.Contains("Guard is off", Run(Prompt("/tokpal:guard off", 210_000), "hook", "prompt").Out);
        Assert.Equal("", Run(Prompt("x", 210_000), "hook", "prompt").Out);
        Assert.Contains("Use:", Run(Prompt("/tokpal:guard maybe", 1), "hook", "prompt").Out);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("[]")]
    [InlineData("{\"session_id\":5}")]
    public void Hooks_fail_open(string input)
    {
        foreach (var hook in new[] { "prompt", "start", "output" })
            Assert.Equal((0, "", ""), Run(input, "hook", hook));
        Assert.Equal(0, Run(input, "statusline").Code);
    }

    [Fact]
    public void Handoff_moves_to_the_next_chat_once()
    {
        string Start(string source, string id) => JsonSerializer.Serialize(new { session_id = id, source, cwd = _t.Path });
        Run(Start("startup", "a"), "hook", "start");
        var path = Run("", "handoff", "path", "a").Out;
        File.WriteAllText(path, "Goal: deposits\npassword=hunter2");
        Assert.Contains("Removed 1", Run("", "handoff", "check", path).Out);
        Assert.Equal("", Run(Start("resume", "a"), "hook", "start").Out);
        var loaded = Run(Start("clear", "b"), "hook", "start").Out;
        Assert.Contains("Goal: deposits", loaded);
        Assert.DoesNotContain("hunter2", loaded);
        Assert.Equal("", Run(Start("clear", "c"), "hook", "start").Out);
    }

    [Fact]
    public void Status_line_shows_size_and_pet_can_be_hidden()
    {
        const string input = """{"context_window":{"current_usage":{"input_tokens":5,"cache_read_input_tokens":94995}}}""";
        Assert.Equal("(•_•) 95k tokens  getting full  |  guard on", Run(input, "statusline").Out);
        Run("", "pet", "off");
        Assert.Equal("95k tokens  |  guard on", Run(input, "statusline").Out);
    }

    [Fact]
    public void Setup_keeps_existing_settings_and_makes_a_backup()
    {
        _t.File("settings.json", """{"theme":"dark","hooks":{"Stop":[]},"statusLine":{"type":"command","command":"mine"},"permissions":{"allow":["Bash(a & b)"],"deny":["Read(x)"]}}""");
        var original = File.ReadAllText(SettingsPath);
        var r = Run("", "setup", "apply", "all");
        Assert.Contains("it was kept", r.Out);
        var s = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        Assert.Equal("dark", (string?)s["theme"]);
        Assert.Equal("mine", (string?)s["statusLine"]!["command"]);
        Assert.Equal("Bash(a & b)", (string?)s["permissions"]!["allow"]![0]);
        Assert.Equal(7, s["permissions"]!["deny"]!.AsArray().Count);
        Assert.Equal("medium", (string?)s["effortLevel"]);
        Assert.Equal(original, File.ReadAllText(Directory.GetFiles(Path.Combine(_t.Path, "home", "backups")).Single()));
        Assert.Contains("Nothing to change", Run("", "setup", "apply", "all").Out);
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("""{"permissions":"odd"}""")]
    public void Setup_never_touches_unexpected_files(string text)
    {
        _t.File("settings.json", text);
        Assert.Equal(1, Run("", "setup", "apply", "folders").Code);
        Assert.Equal(text, File.ReadAllText(SettingsPath));
    }

    private static string Output(string command, string stdout, object? extra = null) => JsonSerializer.Serialize(new
    {
        tool_name = "Bash", tool_input = new { command },
        tool_response = new { stdout, stderr = "", interrupted = false, isImage = false, backgroundTaskId = extra },
    });

    [Fact]
    public void Output_hook_keeps_the_shape_and_can_be_turned_off()
    {
        var log = string.Join("\n", Enumerable.Range(0, 900).Select(i => $"Restored project number {i}"));
        var replaced = JsonNode.Parse(Run(Output("dotnet build", log), "hook", "output").Out)!["hookSpecificOutput"]!;
        Assert.Equal("PostToolUse", (string?)replaced["hookEventName"]);
        Assert.False((bool)replaced["updatedToolOutput"]!["interrupted"]!);
        var text = (string)replaced["updatedToolOutput"]!["stdout"]!;
        Assert.True(text.Length < log.Length / 2);
        Assert.Equal(log, File.ReadAllText(Directory.GetFiles(Path.Combine(_t.Path, "home", "outputs")).Single()));

        Assert.Equal("", Run(Output("cat big.cs", log), "hook", "output").Out);
        Assert.Equal("", Run(Output("dotnet build", log, "task1"), "hook", "output").Out);
        Run("", "trim", "off");
        Assert.Equal("", Run(Output("dotnet build", log), "hook", "output").Out);
    }

    [Fact]
    public void Status_follows_the_latest_chat_of_the_folder()
    {
        JsonNode Status(string folder) => JsonNode.Parse(Run("", "status", folder).Out)!;
        Assert.False((bool)Status(_t.Path)["found"]!);
        Run(Prompt("x", 120_000), "hook", "prompt");
        Assert.Equal(120_000, (int)Status(_t.Path)["tokens"]!);
        Assert.Equal(1, (int)Status(_t.Path)["level"]!);
        Assert.False((bool)Status(Path.Combine(_t.Path, "other"))["found"]!);

        File.SetLastWriteTimeUtc(Path.Combine(_t.Path, "t.jsonl"), DateTime.UtcNow.AddMinutes(-5));
        foreach (var f in Directory.GetFiles(Path.Combine(_t.Path, "home", "sessions"))) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddMinutes(-5));
        Run(JsonSerializer.Serialize(new { session_id = "new", source = "clear", cwd = _t.Path, transcript_path = Path.Combine(_t.Path, "new.jsonl") }), "hook", "start");
        Assert.Equal(0, (int)Status(_t.Path)["tokens"]!);
        Assert.True((bool)Status(_t.Path)["found"]!);
    }

    [Fact]
    public void Changed_plugin_files_are_detected()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "plugin"))) root = Path.GetDirectoryName(root)!;
        var copy = Path.Combine(_t.Path, "plugin");
        foreach (var f in Directory.GetFiles(Path.Combine(root, "plugin"), "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(copy, Path.GetRelativePath(Path.Combine(root, "plugin"), f));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(f, to);
        }
        Assert.Null(Integrity.Check(copy));
        File.AppendAllText(Path.Combine(copy, "hooks", "hooks.json"), " ");
        Assert.Contains("hooks/hooks.json", Integrity.Check(copy));
    }
}
