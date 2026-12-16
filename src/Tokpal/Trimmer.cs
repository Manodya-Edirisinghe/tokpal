using System.Text;
using System.Text.RegularExpressions;

namespace Tokpal;

/// <summary>
/// Shortens long build, test and install output. Anything else, such as file contents,
/// diffs and search results, is left alone because Claude needs all of it.
/// </summary>
internal static partial class Trimmer
{
    public const int Threshold = 6_000;
    private const int Head = 15, Tail = 40, MaxProblems = 60, MaxLine = 400;

    // hooks.json starts this program only for the same command names.
    [GeneratedRegex(@"^(dotnet (build|test|restore|publish|pack|clean|msbuild)|npm (install|i|ci|add|update|test|t|run (build|test|lint)[\w:.-]*)|(npx )?ng (build|test|lint)|npx (karma start|jest|vitest|playwright test|tsc|eslint))(\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Noisy();
    [GeneratedRegex(@"^(cd|pushd|popd|set-location|export|set|echo|write-output|write-host|true|exit|2>&1|1)(\s|$)|^\$env:\w+\s*=|^\w+=\S*$", RegexOptions.IgnoreCase)]
    private static partial Regex Harmless();
    [GeneratedRegex(@"&&|\|\||[;|\r\n]")]
    private static partial Regex Separator();
    [GeneratedRegex(@"\x1B\[[0-?]*[ -/]*[@-~]|\x1B\][^\x07\x1B]*(\x07|\x1B\\)")]
    private static partial Regex Ansi();
    [GeneratedRegex(@"\b(error|warn|warning|fail|failed|failure|failures|fatal|exception|unhandled|denied|vulnerabilit\w+)\b|✗|✘|✖|×|\bERR!|\w(Error|Exception)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Problem();

    /// <summary>True only when every part of the command is a known noisy or harmless one.</summary>
    public static bool Applies(string command)
    {
        var parts = Separator().Split(command).Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
        return parts.Any(p => Noisy().IsMatch(p)) && parts.All(p => Noisy().IsMatch(p) || Harmless().IsMatch(p));
    }

    /// <summary>Returns the short version, or null when shortening is not worth it. <paramref name="save"/> keeps the full text.</summary>
    public static string? Shorten(string output, Func<string, string> save)
    {
        if (output.Length < Threshold) return null;
        var lines = Ansi().Replace(output, "").Split('\n').Select(Visible).ToArray();

        var keep = new SortedSet<int>(Enumerable.Range(0, Math.Min(Head, lines.Length)));
        for (var i = Math.Max(0, lines.Length - Tail); i < lines.Length; i++) keep.Add(i);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var hidden = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            // MSBuild prints every warning twice, so repeated problems are shown once.
            if (!Problem().IsMatch(lines[i]) || !seen.Add(lines[i].Trim()) || keep.Contains(i)) continue;
            if (seen.Count <= MaxProblems) keep.Add(i); else hidden++;
        }

        var body = new StringBuilder();
        var next = 0;
        foreach (var i in keep)
        {
            if (i > next) body.Append($"[... {i - next} lines hidden ...]\n");
            body.Append(lines[i].Length > MaxLine ? lines[i][..MaxLine] + " [...]" : lines[i]).Append('\n');
            next = i + 1;
        }
        if (body.Length > output.Length * 3 / 4) return null;

        var more = hidden > 0 ? $" {hidden} more error or warning lines are only in the full output." : "";
        return $"[Tokpal shortened this output: {keep.Count} of {lines.Length} lines shown.{more} Full output: {save(output)}]\n" + body;
    }

    // A progress bar rewrites its line with \r. Only the last state was visible.
    private static string Visible(string line)
    {
        line = line.TrimEnd('\r');
        return line[(line.LastIndexOf('\r') + 1)..];
    }
}
