using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ScreenSnip.Core;

string tmp = Path.Combine(Path.GetTempPath(), "screen-snip-int-test-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(tmp);

try
{
    string fakeApp = Path.Combine(tmp, "app");
    string fakeData = Path.Combine(tmp, "data");
    string fakeHome = Path.Combine(tmp, "home");
    string fakeAppData = Path.Combine(tmp, "appdata");

    Directory.CreateDirectory(Path.Combine(fakeApp, "server"));
    Directory.CreateDirectory(Path.Combine(fakeApp, "skills", "snip"));
    Directory.CreateDirectory(Path.Combine(fakeApp, "assets"));
    Directory.CreateDirectory(fakeData);

    File.WriteAllText(Path.Combine(fakeApp, "plugin.json"), "{}", Encoding.UTF8);
    File.WriteAllText(Path.Combine(fakeApp, "server", "index.mjs"), "// server", Encoding.UTF8);
    File.WriteAllText(Path.Combine(fakeApp, "skills", "snip", "SKILL.md"), "skill", Encoding.UTF8);
    File.WriteAllText(Path.Combine(fakeApp, "assets", "logo.svg"), "<svg/>", Encoding.UTF8);

    // Create host markers for all 5 hosts (with pre-existing configs to verify non-destructive merge)
    Directory.CreateDirectory(Path.Combine(fakeHome, ".gemini"));
    Directory.CreateDirectory(Path.Combine(fakeHome, ".dsh", "profiles", "desktop"));
    Directory.CreateDirectory(Path.Combine(fakeAppData, "Claude"));
    Directory.CreateDirectory(Path.Combine(fakeHome, ".cursor"));
    Directory.CreateDirectory(Path.Combine(fakeHome, ".codeium", "windsurf"));

    string dshPath = Path.Combine(fakeHome, ".dsh", "profiles", "desktop", "cordis.patch.yml");
    string claudePath = Path.Combine(fakeAppData, "Claude", "claude_desktop_config.json");
    string cursorPath = Path.Combine(fakeHome, ".cursor", "mcp.json");
    string windsurfPath = Path.Combine(fakeHome, ".codeium", "windsurf", "mcp_config.json");

    File.WriteAllText(dshPath, "- id: existing-plugin\n  name: keep-me\n", Encoding.UTF8);
    const string existingJson = "{\"mcpServers\":{\"other\":{\"command\":\"echo\"}}}";
    File.WriteAllText(claudePath, existingJson, Encoding.UTF8);
    File.WriteAllText(cursorPath, existingJson, Encoding.UTF8);
    File.WriteAllText(windsurfPath, existingJson, Encoding.UTF8);

    List<IntegrationStatus> before = IntegrationsManager.GetStatuses(fakeApp, fakeData, fakeHome, fakeAppData);
    Assert(before.Count == 5, $"Expected 5 hosts, got {before.Count}");
    foreach (IntegrationStatus s in before)
    {
        Assert(s.Detected, $"Expected {s.Id} detected");
        Assert(!s.Configured, $"Expected {s.Id} not yet configured");
    }

    // Apply all 5 twice (idempotency check)
    string[] ids = ["antigravity", "deepseek", "claude", "cursor", "windsurf"];
    IntegrationsManager.ApplyMany(ids, fakeApp, fakeData, fakeHome, fakeAppData);
    IntegrationsManager.ApplyMany(ids, fakeApp, fakeData, fakeHome, fakeAppData);

    List<IntegrationStatus> after = IntegrationsManager.GetStatuses(fakeApp, fakeData, fakeHome, fakeAppData);
    foreach (IntegrationStatus s in after)
    {
        Assert(s.Configured, $"Expected {s.Id} configured after ApplyMany");
    }

    // Verify DeepSeek YAML only has one entry and preserves existing-plugin
    string dshText = File.ReadAllText(dshPath, Encoding.UTF8);
    Assert(Regex.Matches(dshText, @"id:\s*mcp-screen-snip").Count == 1, "DeepSeek entry duplicated or missing");
    Assert(dshText.Contains("existing-plugin", StringComparison.Ordinal), "DeepSeek existing-plugin lost");

    // Verify JSON configs preserve "other" server
    foreach (string jsonPath in new[] { claudePath, cursorPath, windsurfPath })
    {
        JsonObject? obj = JsonNode.Parse(File.ReadAllText(jsonPath, Encoding.UTF8)) as JsonObject;
        JsonObject? servers = obj?["mcpServers"] as JsonObject;
        Assert(servers?["other"] != null, $"Existing server lost in {jsonPath}");
        Assert(servers?["screen-snip"] != null, $"screen-snip missing in {jsonPath}");
    }

    // Remove all and verify clean state + preserved user configs
    IntegrationsManager.RemoveAll(fakeHome, fakeAppData);
    List<IntegrationStatus> cleaned = IntegrationsManager.GetStatuses(fakeApp, fakeData, fakeHome, fakeAppData);
    foreach (IntegrationStatus s in cleaned)
    {
        Assert(!s.Configured, $"Expected {s.Id} unconfigured after RemoveAll");
    }

    foreach (string jsonPath in new[] { claudePath, cursorPath, windsurfPath })
    {
        JsonObject? obj = JsonNode.Parse(File.ReadAllText(jsonPath, Encoding.UTF8)) as JsonObject;
        JsonObject? servers = obj?["mcpServers"] as JsonObject;
        Assert(servers?["other"] != null, $"Existing server lost on remove in {jsonPath}");
        Assert(servers?["screen-snip"] == null, $"screen-snip still present in {jsonPath}");
    }

    // ChatPasteHelper unit tests
    Assert(ChatPasteHelper.FormatNoteForPaste(null, "hello") == null, "Null note should return null plan");
    Assert(ChatPasteHelper.FormatNoteForPaste("   \r\n  ", "hello") == null, "Whitespace note should return null plan");

    ChatPastePlan? pEmpty = ChatPasteHelper.FormatNoteForPaste("check this", "");
    Assert(pEmpty != null && !pEmpty.NeedsNewline && pEmpty.TextToPaste == "check this", "Empty chat should not need newline");

    ChatPastePlan? pNullExisting = ChatPasteHelper.FormatNoteForPaste("check this", null);
    Assert(pNullExisting != null && !pNullExisting.NeedsNewline && pNullExisting.TextToPaste == "check this", "Unknown/null chat text should not need newline");

    ChatPastePlan? pExisting = ChatPasteHelper.FormatNoteForPaste("check this", "already typing");
    Assert(pExisting != null && pExisting.NeedsNewline && pExisting.TextToPaste == "check this", "Existing chat text without newline should need newline");

    ChatPastePlan? pTrailingSpace = ChatPasteHelper.FormatNoteForPaste("check this", " ");
    Assert(pTrailingSpace != null && pTrailingSpace.NeedsNewline, "Trailing space character should still trigger a newline");

    ChatPastePlan? pTrailingChar = ChatPasteHelper.FormatNoteForPaste("check this", "g");
    Assert(pTrailingChar != null && pTrailingChar.NeedsNewline, "Single trailing char from probe should trigger a newline");

    ChatPastePlan? pTrailingLf = ChatPasteHelper.FormatNoteForPaste("check this", "line 1\n");
    Assert(pTrailingLf != null && !pTrailingLf.NeedsNewline, "Chat text ending with LF should not need extra newline");

    ChatPastePlan? pTrailingCrlf = ChatPasteHelper.FormatNoteForPaste("line 1\r\nline 2  ", "prev\r\n");
    Assert(pTrailingCrlf != null && !pTrailingCrlf.NeedsNewline && pTrailingCrlf.TextToPaste == "line 1\nline 2", "CRLF note should normalize to LF and trim");

    Assert(ChatPasteHelper.ParseCaptureNote("{\"status\":\"ok\",\"note\":\" fix bug \\r\\nnow \"}\n") == "fix bug \nnow", "ParseCaptureNote should parse and normalize note");
    Assert(ChatPasteHelper.ParseCaptureNote("{\"status\":\"ok\"}\n") == null, "ParseCaptureNote without note should return null");
    Assert(ChatPasteHelper.ParseCaptureNote("not json\n{\"status\":\"ok\",\"note\":\"hello\"}\n") == "hello", "ParseCaptureNote should parse last JSON line");

    Console.WriteLine("ALL INTEGRATION TESTS PASSED");
    return 0;
}
finally
{
    try
    {
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
    }
    catch { }
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException("ASSERTION FAILED: " + message);
    }
}
