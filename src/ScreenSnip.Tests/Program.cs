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
    Assert(ChatPasteHelper.NormalizeNote(null) == null, "Null note should normalize to null");
    Assert(ChatPasteHelper.NormalizeNote("   \r\n  ") == null, "Whitespace note should normalize to null");
    Assert(ChatPasteHelper.NormalizeNote("line 1\r\nline 2  ") == "line 1\nline 2", "CRLF note should normalize to LF and trim");

    string tag = ChatPasteHelper.GenerateNoteTag();
    Assert(Regex.IsMatch(tag, @"^#[ABCDEFGHJKMNPQRSTUVWXYZ23456789]{3}$"), $"Unexpected tag format: {tag}");

    Assert(ChatPasteHelper.FormatNoteWithTag("fix header", "#K7M") == "[#K7M] fix header", "FormatNoteWithTag should prefix [#TAG]");
    Assert(ChatPasteHelper.FormatNoteWithTag("no prefix", "") == "no prefix", "Empty tag should omit prefix");
    Assert(ChatPasteHelper.FormatNoteWithTag("   ", "#K7M") == null, "Empty note with tag should return null");
    Assert(
        ChatPasteHelper.FormatNoteWithTag("line 1\nline 2", "#K7M") == "[#K7M]\n> line 1\n> line 2",
        "Multi-line FormatNoteWithTag should render as Markdown blockquote");
    Assert(
        ChatPasteHelper.FormatNoteWithTag("line 1\r\n   \r\n  indented", "#K7M") == "[#K7M]\n> line 1\n>\n>   indented",
        "Multi-line FormatNoteWithTag should keep blank lines as bare > and preserve indentation");
    Assert(
        ChatPasteHelper.FormatNoteWithTag("line 1\nline 2", "") == "line 1\nline 2",
        "Multi-line FormatNoteWithTag with empty tag should omit blockquote");

    Assert(ChatPasteHelper.ParseCaptureNote("{\"status\":\"ok\",\"note\":\"[#K7M] fix bug \\r\\nnow \"}\n") == "[#K7M] fix bug \nnow", "ParseCaptureNote should parse and normalize note");
    Assert(ChatPasteHelper.ParseCaptureNote("{\"status\":\"ok\"}\n") == null, "ParseCaptureNote without note should return null");
    Assert(ChatPasteHelper.ParseCaptureNote("not json\n{\"status\":\"ok\",\"note\":\"hello\"}\n") == "hello", "ParseCaptureNote should parse last JSON line");

    // Multi-capture ChatPasteHelper tests
    string uniqueTag = ChatPasteHelper.GenerateUniqueNoteTag(["#AAA", "#BBB"]);
    Assert(uniqueTag != "#AAA" && uniqueTag != "#BBB", "GenerateUniqueNoteTag should avoid collisions");

    Assert(ChatPasteHelper.FormatNotesBlock(["[#A1B] first", null, "  ", "[#C2D] second\r\n"]) == "[#A1B] first\n[#C2D] second",
        "FormatNotesBlock should join single-line notes with single newline");
    Assert(
        ChatPasteHelper.FormatNotesBlock(["[#A1B]\n> line 1\n> line 2", "[#C2D] second"]) == "[#A1B]\n> line 1\n> line 2\n[#C2D] second",
        "FormatNotesBlock should join mixed single-line and multi-line notes with single newline");
    Assert(
        ChatPasteHelper.FormatNotesBlock(["[#A1B]\n> a\n> b", "[#C2D]\n> c\n> d"]) == "[#A1B]\n> a\n> b\n[#C2D]\n> c\n> d",
        "FormatNotesBlock should join adjacent multi-line blockquotes with single newline");
    Assert(ChatPasteHelper.FormatNotesBlock([null, "   "]) == null, "FormatNotesBlock should return null when all empty");

    string multiStdout = "{\"status\":\"ok\",\"path\":\"C:\\\\a_1.png\",\"captures\":[{\"path\":\"C:\\\\a_1.png\",\"width\":100,\"height\":50,\"tag\":\"#A1B\",\"note\":\"[#A1B] top\"},{\"path\":\"C:\\\\a_2.png\",\"width\":200,\"height\":80,\"tag\":\"#C2D\"}]}\n";
    List<CapturedItem> parsedMulti = ChatPasteHelper.ParseCaptureResults(multiStdout);
    Assert(parsedMulti.Count == 2, $"Expected 2 captures, got {parsedMulti.Count}");
    Assert(parsedMulti[0].Path == "C:\\a_1.png" && parsedMulti[0].Width == 100 && parsedMulti[0].Height == 50 && parsedMulti[0].Tag == "#A1B" && parsedMulti[0].Note == "[#A1B] top", "First multi capture mismatch");
    Assert(parsedMulti[1].Path == "C:\\a_2.png" && parsedMulti[1].Width == 200 && parsedMulti[1].Height == 80 && parsedMulti[1].Tag == "#C2D" && parsedMulti[1].Note == null, "Second multi capture mismatch");
    Assert(ChatPasteHelper.ParseCaptureNote(multiStdout) == "[#A1B] top", "ParseCaptureNote should read notes from captures[]");

    string singleLegacyStdout = "{\"status\":\"ok\",\"path\":\"C:\\\\single.png\",\"width\":300,\"height\":150,\"note\":\"[#Z9X] solo\"}\n";
    List<CapturedItem> parsedSingle = ChatPasteHelper.ParseCaptureResults(singleLegacyStdout);
    Assert(parsedSingle.Count == 1 && parsedSingle[0].Path == "C:\\single.png" && parsedSingle[0].Note == "[#Z9X] solo", "Legacy single-capture fallback mismatch");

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
