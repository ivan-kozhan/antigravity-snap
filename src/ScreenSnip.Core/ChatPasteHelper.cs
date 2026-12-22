using System.Text;
using System.Text.Json.Nodes;

namespace ScreenSnip.Core;

public sealed record CapturedItem(string Path, int Width, int Height, string? Tag, string? Note);

public static class ChatPasteHelper
{
    private const string TagAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string GenerateNoteTag()
    {
        Span<char> chars = stackalloc char[4];
        chars[0] = '#';
        for (int i = 1; i < chars.Length; i++)
        {
            chars[i] = TagAlphabet[Random.Shared.Next(TagAlphabet.Length)];
        }
        return new string(chars);
    }

    public static string GenerateUniqueNoteTag(IEnumerable<string> existingTags)
    {
        var used = new HashSet<string>(existingTags, StringComparer.OrdinalIgnoreCase);
        for (int attempt = 0; attempt < 64; attempt++)
        {
            string candidate = GenerateNoteTag();
            if (!used.Contains(candidate))
            {
                return candidate;
            }
        }
        return GenerateNoteTag();
    }

    public static string? NormalizeNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            return null;
        }

        string normalized = note.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        return normalized.Length == 0 ? null : normalized;
    }

    public static string? FormatNoteWithTag(string? note, string? tag)
    {
        string? normalized = NormalizeNote(note);
        if (normalized == null)
        {
            return null;
        }

        string trimmedTag = (tag ?? string.Empty).Trim();
        if (trimmedTag.Length == 0)
        {
            return normalized;
        }

        if (!normalized.Contains('\n'))
        {
            return $"[{trimmedTag}] {normalized}";
        }

        string[] lines = normalized.Split('\n');
        var sb = new StringBuilder();
        sb.Append('[').Append(trimmedTag).Append(']');
        foreach (string line in lines)
        {
            sb.Append('\n');
            if (string.IsNullOrWhiteSpace(line))
            {
                sb.Append('>');
            }
            else
            {
                sb.Append("> ").Append(line);
            }
        }

        return sb.ToString();
    }

    public static string? FormatNotesBlock(IEnumerable<string?> notes)
    {
        var blocks = new List<string>();
        bool hasMultiLine = false;
        foreach (string? note in notes)
        {
            string? normalized = NormalizeNote(note);
            if (normalized != null)
            {
                if (normalized.Contains('\n'))
                {
                    hasMultiLine = true;
                }
                blocks.Add(normalized);
            }
        }
        if (blocks.Count == 0) return null;
        return string.Join(hasMultiLine ? "\n\n" : "\n", blocks);
    }

    public static List<CapturedItem> ParseCaptureResults(string? stdout)
    {
        var results = new List<CapturedItem>();
        JsonObject? obj = ParseLastJsonLine(stdout);
        if (obj == null) return results;

        if (obj["captures"] is JsonArray arr && arr.Count > 0)
        {
            foreach (JsonNode? node in arr)
            {
                if (node is not JsonObject item) continue;
                string? path = item["path"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(path)) continue;
                int width = item["width"]?.GetValue<int>() ?? 0;
                int height = item["height"]?.GetValue<int>() ?? 0;
                string? tag = item["tag"]?.GetValue<string>();
                string? note = NormalizeNote(item["note"]?.GetValue<string>());
                results.Add(new CapturedItem(path, width, height, tag, note));
            }
            if (results.Count > 0) return results;
        }

        string? singlePath = obj["path"]?.GetValue<string>();
        if (!string.IsNullOrWhiteSpace(singlePath))
        {
            int width = obj["width"]?.GetValue<int>() ?? 0;
            int height = obj["height"]?.GetValue<int>() ?? 0;
            string? tag = obj["tag"]?.GetValue<string>();
            string? note = NormalizeNote(obj["note"]?.GetValue<string>());
            results.Add(new CapturedItem(singlePath, width, height, tag, note));
        }

        return results;
    }

    public static string? ParseCaptureNote(string? stdout)
    {
        JsonObject? obj = ParseLastJsonLine(stdout);
        if (obj == null) return null;

        if (obj["captures"] is JsonArray arr && arr.Count > 0)
        {
            var notes = new List<string?>();
            foreach (JsonNode? node in arr)
            {
                if (node is JsonObject item)
                {
                    notes.Add(item["note"]?.GetValue<string>());
                }
            }
            string? block = FormatNotesBlock(notes);
            if (block != null) return block;
        }

        return NormalizeNote(obj["note"]?.GetValue<string>());
    }

    private static JsonObject? ParseLastJsonLine(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return null;
        }

        string[] lines = stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            string line = lines[i].Trim();
            if (line.Length == 0) continue;
            try
            {
                if (JsonNode.Parse(line) is JsonObject obj)
                {
                    return obj;
                }
            }
            catch
            {
                // Ignore non-JSON trailing lines
            }
        }

        return null;
    }
}
