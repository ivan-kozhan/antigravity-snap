using System.Text.Json.Nodes;

namespace ScreenSnip.Core;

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
        return trimmedTag.Length > 0 ? $"[{trimmedTag}] {normalized}" : normalized;
    }

    public static string? ParseCaptureNote(string? stdout)
    {
        JsonObject? obj = ParseLastJsonLine(stdout);
        return NormalizeNote(obj?["note"]?.GetValue<string>());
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
