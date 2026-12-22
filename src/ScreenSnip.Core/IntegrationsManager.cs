using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ScreenSnip.Core;

public sealed class IntegrationStatus
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string ConfigPath { get; set; } = string.Empty;
    public bool Detected { get; set; }
    public bool Configured { get; set; }
}

public sealed class NodeCheckResult
{
    public bool Found { get; set; }
    public bool MeetsMinimum { get; set; }
    public string Version { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
}

public static class IntegrationsManager
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly string[] AllHostIds =
    [
        "antigravity",
        "deepseek",
        "claude",
        "cursor",
        "windsurf"
    ];

    public static string GetDefaultDataDir()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(localAppData))
        {
            localAppData = Path.GetTempPath();
        }
        return Path.Combine(localAppData, "Screen Snip");
    }

    public static NodeCheckResult CheckNodeJs()
    {
        var result = new NodeCheckResult();
        string? nodeExe = FindNodeExecutable();
        if (string.IsNullOrEmpty(nodeExe))
        {
            return result;
        }

        result.Found = true;
        result.ExecutablePath = nodeExe;

        string? verOut = RunProcessCapture(nodeExe, "--version");
        if (!string.IsNullOrEmpty(verOut))
        {
            string trimmed = verOut.Trim();
            result.Version = trimmed;
            Match m = Regex.Match(trimmed, @"v?(\d+)\.");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int major) && major >= 18)
            {
                result.MeetsMinimum = true;
            }
        }

        return result;
    }

    private static string? FindNodeExecutable()
    {
        string? whereOut = RunProcessCapture("where.exe", "node");
        if (!string.IsNullOrEmpty(whereOut))
        {
            string[] lines = whereOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                string candidate = line.Trim();
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        string[] fallbacks =
        [
            @"C:\Program Files\nodejs\node.exe",
            @"C:\Program Files (x86)\nodejs\node.exe"
        ];
        foreach (string fallback in fallbacks)
        {
            if (File.Exists(fallback))
            {
                return fallback;
            }
        }

        return null;
    }

    private static string? RunProcessCapture(string fileName, string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using Process? p = Process.Start(psi);
            if (p == null) return null;
            string stdout = p.StandardOutput.ReadToEnd();
            p.WaitForExit(3000);
            if (p.ExitCode == 0)
            {
                return stdout;
            }
        }
        catch
        {
        }
        return null;
    }

    private static string ResolveHome(string? userProfileOverride)
    {
        return !string.IsNullOrEmpty(userProfileOverride)
            ? userProfileOverride
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private static string ResolveAppData(string? appDataOverride)
    {
        return !string.IsNullOrEmpty(appDataOverride)
            ? appDataOverride
            : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    }

    private static string GetHostDisplayName(string hostId) => hostId switch
    {
        "antigravity" => "Antigravity",
        "deepseek" => "DeepSeek Harness",
        "claude" => "Claude Desktop",
        "cursor" => "Cursor",
        "windsurf" => "Windsurf",
        _ => hostId
    };

    private static string GetHostMarkerDir(string hostId, string home, string appData) => hostId switch
    {
        "antigravity" => Path.Combine(home, ".gemini"),
        "deepseek" => Path.Combine(home, ".dsh"),
        "claude" => Path.Combine(appData, "Claude"),
        "cursor" => Path.Combine(home, ".cursor"),
        "windsurf" => Path.Combine(home, ".codeium", "windsurf"),
        _ => throw new ArgumentException("Unknown hostId: " + hostId)
    };

    private static string GetHostConfigPath(string hostId, string home, string appData) => hostId switch
    {
        "antigravity" => Path.Combine(home, ".gemini", "config", "plugins", "screen-snip", "mcp_config.json"),
        "deepseek" => Path.Combine(home, ".dsh", "profiles", "desktop", "cordis.patch.yml"),
        "claude" => Path.Combine(appData, "Claude", "claude_desktop_config.json"),
        "cursor" => Path.Combine(home, ".cursor", "mcp.json"),
        "windsurf" => Path.Combine(home, ".codeium", "windsurf", "mcp_config.json"),
        _ => throw new ArgumentException("Unknown hostId: " + hostId)
    };

    public static List<IntegrationStatus> GetStatuses(
        string appRoot,
        string dataDir,
        string? userProfileOverride = null,
        string? appDataOverride = null)
    {
        string home = ResolveHome(userProfileOverride);
        string appData = ResolveAppData(appDataOverride);
        var list = new List<IntegrationStatus>(AllHostIds.Length);

        foreach (string id in AllHostIds)
        {
            string markerDir = GetHostMarkerDir(id, home, appData);
            string configPath = GetHostConfigPath(id, home, appData);

            list.Add(new IntegrationStatus
            {
                Id = id,
                DisplayName = GetHostDisplayName(id),
                ConfigPath = configPath,
                Detected = Directory.Exists(markerDir),
                Configured = IsHostConfigured(id, configPath)
            });
        }

        return list;
    }

    private static bool IsHostConfigured(string hostId, string configPath)
    {
        if (!File.Exists(configPath))
        {
            return false;
        }

        try
        {
            if (hostId == "antigravity")
            {
                return true;
            }

            string content = File.ReadAllText(configPath, Encoding.UTF8);
            if (hostId == "deepseek")
            {
                return Regex.IsMatch(content, @"id:\s*mcp-screen-snip");
            }

            JsonObject root = ParseJsonObject(content);
            return root["mcpServers"] is JsonObject servers && servers.ContainsKey("screen-snip");
        }
        catch
        {
            return false;
        }
    }

    public static string ApplyIntegration(
        string hostId,
        string appRoot,
        string dataDir,
        string? userProfileOverride = null,
        string? appDataOverride = null)
    {
        if (string.IsNullOrEmpty(hostId))
        {
            throw new ArgumentException("hostId is required");
        }

        string id = hostId.Trim().ToLowerInvariant();
        string home = ResolveHome(userProfileOverride);
        string appData = ResolveAppData(appDataOverride);
        string resolvedDataDir = string.IsNullOrEmpty(dataDir) ? GetDefaultDataDir() : dataDir;

        string appSlash = NormalizeSlashes(appRoot);
        string dataSlash = NormalizeSlashes(resolvedDataDir);

        if (id == "antigravity")
        {
            string pluginDir = Path.Combine(home, ".gemini", "config", "plugins", "screen-snip");
            Directory.CreateDirectory(pluginDir);

            string srcPluginJson = Path.Combine(appRoot, "plugin.json");
            if (File.Exists(srcPluginJson))
            {
                File.Copy(srcPluginJson, Path.Combine(pluginDir, "plugin.json"), true);
            }

            CopyDirectoryIfExists(Path.Combine(appRoot, "skills"), Path.Combine(pluginDir, "skills"));
            CopyDirectoryIfExists(Path.Combine(appRoot, "assets"), Path.Combine(pluginDir, "assets"));

            var root = new JsonObject
            {
                ["mcpServers"] = new JsonObject
                {
                    ["snip"] = new JsonObject
                    {
                        ["command"] = "node",
                        ["args"] = new JsonArray
                        {
                            appSlash + "/server/index.mjs",
                            "--data-dir=" + dataSlash,
                            "--plugin-root=" + appSlash
                        }
                    }
                }
            };

            string cfgPath = Path.Combine(pluginDir, "mcp_config.json");
            WriteFormattedJson(cfgPath, root);
            return "Configured Antigravity: " + cfgPath;
        }

        if (id == "deepseek")
        {
            string cfgPath = GetHostConfigPath(id, home, appData);
            string? parent = Path.GetDirectoryName(cfgPath);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            string existing = File.Exists(cfgPath) ? File.ReadAllText(cfgPath, Encoding.UTF8) : "";
            string cleaned = RemoveDeepSeekBlock(existing).TrimEnd();

            NodeCheckResult node = CheckNodeJs();
            string nodeCmd = node.Found && !string.IsNullOrEmpty(node.ExecutablePath)
                ? NormalizeSlashes(node.ExecutablePath)
                : "node";

            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(cleaned))
            {
                sb.Append(cleaned);
                sb.Append("\n\n");
            }
            sb.Append("- id: mcp-screen-snip\n");
            sb.Append("  name: \"@deepseek-ai/dsh-mcp-client\"\n");
            sb.Append("  config:\n");
            sb.Append("    serverName: screen_snip\n");
            sb.Append("    transport: stdio\n");
            sb.Append("    command: ").Append(nodeCmd).Append('\n');
            sb.Append("    args:\n");
            sb.Append("      - ").Append(appSlash).Append("/server/index.mjs\n");
            sb.Append("      - --data-dir=").Append(dataSlash).Append('\n');
            sb.Append("      - --plugin-root=").Append(appSlash).Append('\n');
            sb.Append("      - --host=deepseek-harness\n");

            File.WriteAllText(cfgPath, sb.ToString(), Utf8NoBom);
            return "Configured DeepSeek Harness: " + cfgPath;
        }

        if (id is "claude" or "cursor" or "windsurf")
        {
            string cfgPath = GetHostConfigPath(id, home, appData);
            string? parent = Path.GetDirectoryName(cfgPath);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            JsonObject root = File.Exists(cfgPath)
                ? ParseJsonObject(File.ReadAllText(cfgPath, Encoding.UTF8))
                : new JsonObject();

            if (root["mcpServers"] is not JsonObject servers)
            {
                servers = new JsonObject();
                root["mcpServers"] = servers;
            }

            servers["screen-snip"] = new JsonObject
            {
                ["command"] = "node",
                ["args"] = new JsonArray
                {
                    appSlash + "/server/index.mjs",
                    "--data-dir=" + dataSlash,
                    "--plugin-root=" + appSlash,
                    "--host=" + id
                }
            };

            WriteFormattedJson(cfgPath, root);
            return "Configured " + GetHostDisplayName(id) + ": " + cfgPath;
        }

        throw new ArgumentException("Unsupported hostId: " + hostId);
    }

    public static string RemoveIntegration(
        string hostId,
        string? userProfileOverride = null,
        string? appDataOverride = null)
    {
        if (string.IsNullOrEmpty(hostId))
        {
            throw new ArgumentException("hostId is required");
        }

        string id = hostId.Trim().ToLowerInvariant();
        string home = ResolveHome(userProfileOverride);
        string appData = ResolveAppData(appDataOverride);

        if (id == "antigravity")
        {
            string pluginDir = Path.Combine(home, ".gemini", "config", "plugins", "screen-snip");
            if (Directory.Exists(pluginDir))
            {
                Directory.Delete(pluginDir, true);
                return "Removed Antigravity plugin: " + pluginDir;
            }
            return "Antigravity not configured";
        }

        if (id == "deepseek")
        {
            string cfgPath = GetHostConfigPath(id, home, appData);
            if (!File.Exists(cfgPath))
            {
                return "DeepSeek Harness not configured";
            }
            string existing = File.ReadAllText(cfgPath, Encoding.UTF8);
            if (!Regex.IsMatch(existing, @"id:\s*mcp-screen-snip"))
            {
                return "DeepSeek Harness not configured";
            }
            string cleaned = RemoveDeepSeekBlock(existing).TrimEnd();
            if (!string.IsNullOrEmpty(cleaned))
            {
                cleaned += "\n";
            }
            File.WriteAllText(cfgPath, cleaned, Utf8NoBom);
            return "Removed from DeepSeek Harness: " + cfgPath;
        }

        if (id is "claude" or "cursor" or "windsurf")
        {
            string cfgPath = GetHostConfigPath(id, home, appData);
            if (!File.Exists(cfgPath))
            {
                return GetHostDisplayName(id) + " not configured";
            }
            JsonObject root = ParseJsonObject(File.ReadAllText(cfgPath, Encoding.UTF8));
            if (root["mcpServers"] is JsonObject servers && servers.Remove("screen-snip"))
            {
                WriteFormattedJson(cfgPath, root);
                return "Removed from " + GetHostDisplayName(id) + ": " + cfgPath;
            }
            return GetHostDisplayName(id) + " not configured";
        }

        throw new ArgumentException("Unsupported hostId: " + hostId);
    }

    public static List<string> ApplyMany(
        IEnumerable<string>? hostIds,
        string appRoot,
        string dataDir,
        string? userProfileOverride = null,
        string? appDataOverride = null)
    {
        var results = new List<string>();
        if (hostIds == null) return results;

        foreach (string raw in hostIds)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string id = raw.Trim().ToLowerInvariant();
            results.Add(ApplyIntegration(id, appRoot, dataDir, userProfileOverride, appDataOverride));
        }
        return results;
    }

    public static List<string> RemoveAll(
        string? userProfileOverride = null,
        string? appDataOverride = null)
    {
        var results = new List<string>(AllHostIds.Length);
        foreach (string id in AllHostIds)
        {
            results.Add(RemoveIntegration(id, userProfileOverride, appDataOverride));
        }
        return results;
    }

    private static string RemoveDeepSeekBlock(string yamlText)
    {
        if (string.IsNullOrEmpty(yamlText)) return "";
        return Regex.Replace(
            yamlText,
            @"(?ms)\r?\n?- id:\s*mcp-screen-snip\r?\n(?:  .*\r?\n?)*",
            "");
    }

    private static string NormalizeSlashes(string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        return path.Replace('\\', '/').TrimEnd('/');
    }

    private static void CopyDirectoryIfExists(string srcDir, string dstDir)
    {
        if (!Directory.Exists(srcDir)) return;
        Directory.CreateDirectory(dstDir);

        foreach (string file in Directory.GetFiles(srcDir))
        {
            string fileName = Path.GetFileName(file);
            File.Copy(file, Path.Combine(dstDir, fileName), true);
        }

        foreach (string dir in Directory.GetDirectories(srcDir))
        {
            string dirName = Path.GetFileName(dir);
            CopyDirectoryIfExists(dir, Path.Combine(dstDir, dirName));
        }
    }

    private static JsonObject ParseJsonObject(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new JsonObject();
        }
        return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
    }

    private static void WriteFormattedJson(string path, JsonObject obj)
    {
        string formatted = obj.ToJsonString(JsonOptions) + "\n";
        File.WriteAllText(path, formatted, Utf8NoBom);
    }
}
