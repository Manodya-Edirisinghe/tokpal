using System.Text.Json;

namespace Tokpal;

/// <summary>
/// Reads the current chat size from the end of a Claude Code transcript.
/// Only token counts are used. Message text is never stored or printed.
/// The transcript format is internal to Claude Code, so every failure means "unknown".
/// </summary>
internal static class Transcript
{
    private static readonly int[] Windows = [1 << 20, 8 << 20, 64 << 20];

    public static long? ReadSize(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        foreach (var window in Windows)
        {
            var length = (int)Math.Min(window, file.Length);
            var buffer = new byte[length];
            file.Seek(-length, SeekOrigin.End);
            file.ReadExactly(buffer);
            if (FindLast(buffer, wholeFile: length == file.Length) is { } size) return size;
            if (length == file.Length) return null;
        }
        return null;
    }

    private static long? FindLast(ReadOnlyMemory<byte> data, bool wholeFile)
    {
        var end = data.Length;
        while (end > 0)
        {
            var newline = data.Span[..end].LastIndexOf((byte)'\n');
            if (newline < 0 && !wholeFile) return null; // first line is cut off
            if (SizeOf(data[(newline + 1)..end]) is { } size) return size;
            end = Math.Max(newline, 0);
        }
        return null;
    }

    private static long? SizeOf(ReadOnlyMemory<byte> line)
    {
        if (line.Span.IndexOf("\"usage\""u8) < 0 && line.Span.IndexOf("\"compactMetadata\""u8) < 0) return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("isSidechain", out var side) && side.ValueKind == JsonValueKind.True) return null;

            var type = Text(root, "type");
            if (type == "system" && Text(root, "subtype") == "compact_boundary")
                return root.TryGetProperty("compactMetadata", out var meta) ? Positive(Number(meta, "postTokens")) : null;
            if (type != "assistant" || !root.TryGetProperty("message", out var message)
                || message.ValueKind != JsonValueKind.Object || !message.TryGetProperty("usage", out var usage)) return null;
            return Positive(SumUsage(usage));
        }
        catch (JsonException) { return null; }
    }

    public static long SumUsage(JsonElement usage) =>
        Number(usage, "input_tokens") + Number(usage, "cache_creation_input_tokens")
        + Number(usage, "cache_read_input_tokens") + Number(usage, "output_tokens");

    private static long? Positive(long value) => value > 0 ? value : null;

    private static long Number(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
        && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;

    public static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
        && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
