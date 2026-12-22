using System.Text.Json.Nodes;

namespace ScreenSnip.Core;

public sealed record ChatPastePlan(bool NeedsNewline, string TextToPaste);

public static class ChatPasteHelper
{
    public static ChatPastePlan? FormatNoteForPaste(string? note, string? existingChatText)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            return null;
        }

        string normalized = note.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        if (normalized.Length == 0)
        {
            return null;
        }

        bool hasExistingText = !string.IsNullOrWhiteSpace(existingChatText);
        bool endsWithNewline = existingChatText is { Length: > 0 } &&
                               (existingChatText[^1] == '\n' || existingChatText[^1] == '\r');

        return new ChatPastePlan(hasExistingText && !endsWithNewline, normalized);
    }

    public static string? ParseCaptureNote(string? stdout)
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
                    string? note = obj["note"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(note))
                    {
                        return note.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
                    }
                    return null;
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
