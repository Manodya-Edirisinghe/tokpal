using Tokpal;
using Xunit;

namespace Tokpal.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("tokpal-test").FullName;
    public string File(string name, string text)
    {
        var p = System.IO.Path.Combine(Path, name);
        System.IO.File.WriteAllText(p, text);
        return p;
    }
    public void Dispose() => Directory.Delete(Path, true);
}

public class GuardTests
{
    private static readonly Config On = new();

    [Theory]
    [InlineData(99_999, 0, nameof(Verdict.Pass))]
    [InlineData(100_000, 0, nameof(Verdict.Warn))]
    [InlineData(150_000, 1, nameof(Verdict.Pass))]
    [InlineData(200_000, 1, nameof(Verdict.Block))]
    [InlineData(200_000, 2, nameof(Verdict.Block))]
    public void On_warns_once_then_blocks(long size, int announced, string expected) =>
        Assert.Equal(expected, Guard.Evaluate(On, size, announced, "fix it").Verdict.ToString());

    [Theory]
    [InlineData("fix it --go")]
    [InlineData("--go")]
    [InlineData("/tokpal:handoff")]
    [InlineData("<task-notification>done")]
    public void These_are_never_blocked(string prompt) =>
        Assert.NotEqual(Verdict.Block, Guard.Evaluate(On, 250_000, 2, prompt).Verdict);

    [Fact]
    public void Go_inside_a_prompt_is_not_an_override() =>
        Assert.Equal(Verdict.Block, Guard.Evaluate(On, 250_000, 2, "explain the --go flag please").Verdict);

    [Fact]
    public void Warn_mode_never_blocks_and_off_is_silent()
    {
        Assert.Equal(Verdict.Warn, Guard.Evaluate(On with { Mode = GuardMode.Warn }, 250_000, 1, "x").Verdict);
        Assert.Equal(Verdict.Pass, Guard.Evaluate(On with { Mode = GuardMode.Warn }, 250_000, 2, "x").Verdict);
        Assert.Null(Guard.Evaluate(On with { Mode = GuardMode.Off }, 250_000, 0, "x").Message);
    }

    [Fact]
    public void Warning_returns_after_the_chat_shrinks()
    {
        var small = Guard.Evaluate(On, 20_000, 1, "x");
        Assert.Equal(Verdict.Warn, Guard.Evaluate(On, 120_000, small.Announced, "x").Verdict);
    }
}

public class TranscriptTests
{
    private const string Main = """{"type":"assistant","isSidechain":false,"message":{"usage":{"input_tokens":2,"cache_creation_input_tokens":3000,"cache_read_input_tokens":90000,"output_tokens":1000}}}""";

    private static long? Read(string text)
    {
        using var t = new TempDir();
        return Transcript.ReadSize(t.File("t.jsonl", text));
    }

    [Fact] public void Reads_last_usage() => Assert.Equal(94_002, Read(Main + "\n{\"type\":\"user\"}\n"));
    [Fact] public void Skips_subagents_zero_usage_and_broken_lines() => Assert.Equal(94_002, Read(
        Main + "\n" + Main.Replace("false", "true").Replace("90000", "1") + "\n"
        + """{"type":"assistant","message":{"usage":{"input_tokens":0}}}""" + "\n{\"usage\" broken"));
    [Fact] public void Compaction_resets_size() => Assert.Equal(15_000, Read(
        Main + "\n" + """{"type":"system","subtype":"compact_boundary","compactMetadata":{"preTokens":94002,"postTokens":15000}}""" + "\n"));
    [Fact] public void Finds_usage_before_a_huge_line() => Assert.Equal(94_002, Read(Main + "\n{\"x\":\"" + new string('a', 3_000_000) + "\"}\n"));
    [Fact] public void Unknown_is_null() { Assert.Null(Read("")); Assert.Null(Read("hello")); Assert.Null(Transcript.ReadSize("missing")); }
}

public class HandoffTests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    [Fact]
    public void Loads_once_and_only_for_its_project()
    {
        using var t = new TempDir();
        var h = new Handoff(new Store(t.Path));
        System.IO.File.WriteAllText(h.NewPath("/work/a", Now), "Goal: test");
        Assert.Null(h.Take("/work/b", Now));
        Assert.Equal("Goal: test", h.Take("/work/a", Now));
        Assert.Null(h.Take("/work/a", Now));
    }

    [Fact]
    public void Old_notes_are_ignored()
    {
        using var t = new TempDir();
        var h = new Handoff(new Store(t.Path));
        System.IO.File.WriteAllText(h.NewPath("/work/a", Now), "Goal: test");
        Assert.Null(h.Take("/work/a", Now.AddHours(13)));
    }

    [Fact]
    public void Check_rejects_files_outside_the_store()
    {
        using var t = new TempDir();
        var h = new Handoff(new Store(System.IO.Path.Combine(t.Path, "home")));
        Assert.Throws<UserError>(() => h.Check(t.File("other.md", "x")));
    }

    [Theory]
    [InlineData("password = hunter2")]
    [InlineData("\"ClientSecret\": \"abc def\"")]
    [InlineData("Server=x;Pwd=abc123;")]
    [InlineData("token ghp_abcdefghijklmnopqrstuvwxyz0123456789")]
    public void Secrets_are_removed(string text)
    {
        var (clean, count) = Handoff.Redact(text);
        Assert.Equal(1, count);
        Assert.Contains("[removed]", clean);
        Assert.Equal((clean, 0), Handoff.Redact(clean));
    }

    [Fact] public void Normal_text_is_kept() => Assert.Equal(("Changed the password form.", 0), Handoff.Redact("Changed the password form."));
}

public class StoreTests
{
    [Theory]
    [InlineData("not json")]
    [InlineData("{\"WarnAt\":-5}")]
    [InlineData("{\"WarnAt\":300000}")]
    public void Bad_config_falls_back_to_defaults(string json)
    {
        using var t = new TempDir();
        t.File("config.json", json);
        Assert.Equal(new Config(), new Store(t.Path).LoadConfig());
    }

    [Fact]
    public void Config_round_trips()
    {
        using var t = new TempDir();
        var s = new Store(t.Path);
        s.SaveConfig(new Config { Mode = GuardMode.Warn, Pet = false });
        Assert.Equal(new Config { Mode = GuardMode.Warn, Pet = false }, s.LoadConfig());
    }
}

public class TrimmerTests
{
    [Theory]
    [InlineData("dotnet build", true)]
    [InlineData("cd src && dotnet test --no-build 2>&1", true)]
    [InlineData("$env:CI = '1'; npm run build:prod", true)]
    [InlineData("npx ng build", true)]
    [InlineData("npm ci\nnpm test", true)]
    [InlineData("dotnet build && cat Program.cs", false)]
    [InlineData("dotnet build; git diff", false)]
    [InlineData("cat build.log", false)]
    [InlineData("git log", false)]
    [InlineData("echo dotnet build", false)]
    [InlineData("dotnet run", false)]
    [InlineData("npm run start", false)]
    [InlineData("", false)]
    public void Only_known_noisy_commands_are_touched(string command, bool expected) => Assert.Equal(expected, Trimmer.Applies(command));

    private static string Build(int lines, string middle) => string.Join("\n",
        Enumerable.Range(0, lines).Select(i => i == lines / 2 ? middle : $"  Project{i} -> C:/work/bin/Debug/Project{i}.dll"));

    [Fact]
    public void Keeps_problems_start_and_end_and_saves_the_rest()
    {
        var full = Build(500, "\u001b[31mA.cs(1,2): error CS1002: ; expected\u001b[0m");
        string? saved = null;
        var text = Trimmer.Shorten(full, s => { saved = s; return "FULL.txt"; })!;
        Assert.Contains("\nA.cs(1,2): error CS1002: ; expected\n", text);
        Assert.Contains("Project0 ", text);
        Assert.Contains("Project499 ", text);
        Assert.Contains("FULL.txt", text);
        Assert.Equal(full, saved);
        Assert.True(text.Length < full.Length / 4);
    }

    [Fact]
    public void Says_when_problem_lines_are_hidden() => Assert.Contains("40 more error or warning lines",
        Trimmer.Shorten(Build(400, "x") + "\n" + string.Join("\n", Enumerable.Range(0, 100).Select(i => $"warning CS{i}")) + "\n" + Build(400, "x"), _ => "f"));

    [Fact]
    public void Progress_bars_keep_only_their_last_state()
    {
        var text = Trimmer.Shorten(string.Join("\r", Enumerable.Range(0, 2000).Select(i => $"loading {i}%")) + "\r\nok\r\n", _ => "f")!;
        Assert.Contains("loading 1999%\nok", text);
        Assert.DoesNotContain("loading 5%", text);
    }

    [Fact]
    public void Short_or_incompressible_output_is_kept()
    {
        Assert.Null(Trimmer.Shorten("ok", _ => throw new InvalidOperationException()));
        Assert.Null(Trimmer.Shorten(string.Join("\n", Enumerable.Repeat(new string('a', 300), 30)), _ => throw new InvalidOperationException()));
    }
}
