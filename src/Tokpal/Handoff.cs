using System.Text.RegularExpressions;

namespace Tokpal;

/// <summary>Short notes that carry a task from one chat to the next.</summary>
internal sealed partial class Handoff(Store store)
{
    public const int MaxChars = 8_000;
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(12);

    public string NewPath(string project, DateTime nowUtc)
    {
        var dir = store.HandoffDir(project);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, $"{nowUtc:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.md");
    }

    /// <summary>Removes likely secrets and checks the note. Returns the number of values removed.</summary>
    public int Check(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetFullPath(Path.Combine(store.Root, "handoffs")) + Path.DirectorySeparatorChar;
        var rules = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!full.StartsWith(root, rules) || !full.EndsWith(".md", rules))
            throw new UserError("That file is not a handoff note.");
        if (!File.Exists(full)) throw new UserError("The handoff note was not written.");
        var text = File.ReadAllText(full);
        if (string.IsNullOrWhiteSpace(text)) throw new UserError("The handoff note is empty.");
        var (clean, count) = Redact(text);
        if (clean.Length > MaxChars) throw new UserError($"The note is {clean.Length} characters. Shorten it to under {MaxChars}.");
        if (count > 0) Store.WriteAtomic(full, clean);
        return count;
    }

    /// <summary>Returns the newest unused note for a project and marks it used, so it loads only once.</summary>
    public string? Take(string project, DateTime nowUtc)
    {
        var dir = store.HandoffDir(project);
        if (!Directory.Exists(dir)) return null;
        var newest = new DirectoryInfo(dir).EnumerateFiles("*.md")
            .Where(f => !f.Name.EndsWith(".used.md", StringComparison.Ordinal))
            .OrderByDescending(f => f.Name, StringComparer.Ordinal).FirstOrDefault();
        if (newest is null || nowUtc - newest.LastWriteTimeUtc > MaxAge) return null;
        var text = Redact(File.ReadAllText(newest.FullName)).Text;
        if (string.IsNullOrWhiteSpace(text)) return null;
        File.Move(newest.FullName, Path.ChangeExtension(newest.FullName, ".used.md"), overwrite: true);
        return text.Length > MaxChars ? text[..MaxChars] : text;
    }

    [GeneratedRegex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?(-----END [A-Z ]*PRIVATE KEY-----|$)")]
    private static partial Regex PrivateKey();
    [GeneratedRegex(@"\b(sk-[A-Za-z0-9_-]{16,}|gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|AKIA[0-9A-Z]{16}|xox[abprs]-[A-Za-z0-9-]{10,}|eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]*)")]
    private static partial Regex KnownToken();
    [GeneratedRegex(@"(?i)\b([\w-]*(?:password|passwd|pwd|secret|api[_-]?key|access[_-]?token|account[_-]?key)[\w-]*[""']?\s*[:=]\s*)(""[^""\r\n]+""|'[^'\r\n]+'|[^\s;,""']+)")]
    private static partial Regex Assignment();

    public static (string Text, int Count) Redact(string text)
    {
        var count = 0;
        text = PrivateKey().Replace(text, _ => { count++; return "[removed]"; });
        text = KnownToken().Replace(text, _ => { count++; return "[removed]"; });
        text = Assignment().Replace(text, m =>
        {
            if (m.Groups[2].Value.StartsWith("[removed]", StringComparison.Ordinal)) return m.Value;
            count++;
            return m.Groups[1].Value + "[removed]";
        });
        return (text, count);
    }
}

internal sealed class UserError(string message) : Exception(message);
