using System.Text.Json.Nodes;

namespace ScreenSnip.Core;

public static class ChatPasteHelper
{
    public static string? NormalizeNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            return null;
        }

        string normalized = note.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        return normalized.Length == 0 ? null : normalized;
    }

    public static string? FormatNoteWithNumber(string? note, string? numberText)
    {
        string? normalized = NormalizeNote(note);
        if (normalized == null)
        {
            return null;
        }

        string num = (numberText ?? string.Empty).Trim();
        return num.Length > 0 ? $"[{num}] {normalized}" : normalized;
    }

    public static string? ParseCaptureNote(string? stdout)
    {
        JsonObject? obj = ParseLastJsonLine(stdout);
        return NormalizeNote(obj?["note"]?.GetValue<string>());
    }

    public static int? ParseCaptureNoteNumber(string? stdout)
    {
        JsonObject? obj = ParseLastJsonLine(stdout);
        if (obj?["noteNumber"]?.GetValue<int>() is int n && n > 0)
        {
            return n;
        }
        return null;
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
