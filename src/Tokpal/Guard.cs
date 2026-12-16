using System.Text.RegularExpressions;

namespace Tokpal;

internal enum Verdict { Pass, Warn, Block }

internal sealed record Decision(Verdict Verdict, string? Message, int Announced);

/// <summary>The guard rules. No I/O here, so every rule is unit tested.</summary>
internal static partial class Guard
{
    [GeneratedRegex(@"(^|\s)--go\s*$")]
    private static partial Regex Override();

    public static Decision Evaluate(Config config, long size, int announced, string prompt)
    {
        var level = size >= config.BlockAt ? 2 : size >= config.WarnAt ? 1 : 0;
        if (config.Mode == GuardMode.Off) return new(Verdict.Pass, null, Math.Min(announced, level));

        if (level == 2 && config.Mode == GuardMode.On && CanBlock(prompt))
            return new(Verdict.Block,
                $"{Label(config, size)} Your prompt was not sent.\n"
                + "Run /tokpal:handoff, then /clear, to continue in a small chat.\n"
                + "Need this chat? Send the prompt again with --go at the end.", 2);

        // Each threshold is announced once, and again only after the chat has shrunk below it.
        if (level <= announced) return new(Verdict.Pass, null, level);
        return new(Verdict.Warn,
            $"{Label(config, size)} Every step re-reads all of it.\n"
            + "Starting a new task? Run /tokpal:handoff, then /clear.", level);
    }

    private static bool CanBlock(string prompt)
    {
        var text = prompt.TrimStart();
        // Commands must work in a full chat, and results of background work must never be lost.
        return !text.StartsWith('/') && !text.StartsWith("<task-notification", StringComparison.Ordinal)
            && !Override().IsMatch(prompt);
    }

    private static string Label(Config config, long size) =>
        $"{(config.Pet ? Pet.Face(config, size) + " " : "")}This chat is at {Pet.Short(size)} tokens.";
}

internal static class Pet
{
    public static string Face(Config c, long size) =>
        size >= c.BlockAt ? "(x_x)" : size >= c.WarnAt ? "(>_<)" : size >= c.WarnAt * 6L / 10 ? "(•_•)" : "(•ᴗ•)";

    public static string Mood(Config c, long size) =>
        size >= c.BlockAt ? "please /handoff me" : size >= c.WarnAt ? "too full, time for a handoff"
        : size >= c.WarnAt * 6L / 10 ? "getting full" : "light and happy";

    public static string Short(long size) => $"{size / 1000}k";
}
