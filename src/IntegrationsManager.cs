using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ScreenSnipHotkey
{
    public class IntegrationStatus
    {
        public string Id;
        public string DisplayName;
        public string ConfigPath;
        public bool Detected;
        public bool Configured;
    }

    public class NodeCheckResult
    {
        public bool Found;
        public bool MeetsMinimum;
        public string Version;
        public string ExecutablePath;
    }

    public static class IntegrationsManager
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly string[] AllHostIds = new string[]
        {
            "antigravity",
            "deepseek",
            "claude",
            "cursor",
            "windsurf"
        };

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
            NodeCheckResult result = new NodeCheckResult();
            result.Found = false;
            result.MeetsMinimum = false;
            result.Version = "";
            result.ExecutablePath = "";

            string nodeExe = FindNodeExecutable();
            if (string.IsNullOrEmpty(nodeExe))
            {
                return result;
            }

            result.Found = true;
            result.ExecutablePath = nodeExe;

            string verOut = RunProcessCapture(nodeExe, "--version");
            if (!string.IsNullOrEmpty(verOut))
            {
                string trimmed = verOut.Trim();
                result.Version = trimmed;
                Match m = Regex.Match(trimmed, @"v?(\d+)\.");
                if (m.Success)
                {
                    int major;
                    if (int.TryParse(m.Groups[1].Value, out major) && major >= 18)
                    {
                        result.MeetsMinimum = true;
                    }
                }
            }

            return result;
        }

        private static string FindNodeExecutable()
        {
            string whereOut = RunProcessCapture("where.exe", "node");
            if (!string.IsNullOrEmpty(whereOut))
            {
                string[] lines = whereOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string candidate = lines[i].Trim();
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            string[] fallbacks = new string[]
            {
                @"C:\Program Files\nodejs\node.exe",
                @"C:\Program Files (x86)\nodejs\node.exe"
            };
            for (int i = 0; i < fallbacks.Length; i++)
            {
                if (File.Exists(fallbacks[i]))
                {
                    return fallbacks[i];
                }
            }

            return null;
        }

        private static string RunProcessCapture(string fileName, string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = fileName;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return null;
                    string stdout = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    if (p.ExitCode == 0)
                    {
                        return stdout;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static string ResolveHome(string userProfileOverride)
        {
            if (!string.IsNullOrEmpty(userProfileOverride))
            {
                return userProfileOverride;
            }
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        private static string ResolveAppData(string appDataOverride)
        {
            if (!string.IsNullOrEmpty(appDataOverride))
            {
                return appDataOverride;
            }
            return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }

        private static string GetHostDisplayName(string hostId)
        {
            switch (hostId)
            {
                case "antigravity": return "Antigravity";
                case "deepseek": return "DeepSeek Harness";
                case "claude": return "Claude Desktop";
                case "cursor": return "Cursor";
                case "windsurf": return "Windsurf";
                default: return hostId;
            }
        }

        private static string GetHostMarkerDir(string hostId, string home, string appData)
        {
            switch (hostId)
            {
                case "antigravity": return Path.Combine(home, ".gemini");
                case "deepseek": return Path.Combine(home, ".dsh");
                case "claude": return Path.Combine(appData, "Claude");
                case "cursor": return Path.Combine(home, ".cursor");
                case "windsurf": return Path.Combine(home, ".codeium", "windsurf");
                default: throw new ArgumentException("Unknown hostId: " + hostId);
            }
        }

        private static string GetHostConfigPath(string hostId, string home, string appData)
        {
            switch (hostId)
            {
                case "antigravity":
                    return Path.Combine(home, ".gemini", "config", "plugins", "screen-snip", "mcp_config.json");
                case "deepseek":
                    return Path.Combine(home, ".dsh", "profiles", "desktop", "cordis.patch.yml");
                case "claude":
                    return Path.Combine(appData, "Claude", "claude_desktop_config.json");
                case "cursor":
                    return Path.Combine(home, ".cursor", "mcp.json");
                case "windsurf":
                    return Path.Combine(home, ".codeium", "windsurf", "mcp_config.json");
                default:
                    throw new ArgumentException("Unknown hostId: " + hostId);
            }
        }

        public static List<IntegrationStatus> GetStatuses(
            string appRoot,
            string dataDir,
            string userProfileOverride = null,
            string appDataOverride = null)
        {
            string home = ResolveHome(userProfileOverride);
            string appData = ResolveAppData(appDataOverride);
            List<IntegrationStatus> list = new List<IntegrationStatus>();

            for (int i = 0; i < AllHostIds.Length; i++)
            {
                string id = AllHostIds[i];
                string markerDir = GetHostMarkerDir(id, home, appData);
                string configPath = GetHostConfigPath(id, home, appData);

                IntegrationStatus st = new IntegrationStatus();
                st.Id = id;
                st.DisplayName = GetHostDisplayName(id);
                st.ConfigPath = configPath;
                st.Detected = Directory.Exists(markerDir);
                st.Configured = IsHostConfigured(id, configPath);
                list.Add(st);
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

                Dictionary<string, object> root = ParseJsonObject(content);
                Dictionary<string, object> servers = GetNestedDict(root, "mcpServers");
                return servers != null && servers.ContainsKey("screen-snip");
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
            string userProfileOverride = null,
            string appDataOverride = null)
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

                Dictionary<string, object> snipEntry = new Dictionary<string, object>();
                snipEntry["command"] = "node";
                snipEntry["args"] = new object[]
                {
                    appSlash + "/server/index.mjs",
                    "--data-dir=" + dataSlash,
                    "--plugin-root=" + appSlash
                };

                Dictionary<string, object> mcpServers = new Dictionary<string, object>();
                mcpServers["snip"] = snipEntry;

                Dictionary<string, object> root = new Dictionary<string, object>();
                root["mcpServers"] = mcpServers;

                string cfgPath = Path.Combine(pluginDir, "mcp_config.json");
                WriteFormattedJson(cfgPath, root);
                return "Configured Antigravity: " + cfgPath;
            }

            if (id == "deepseek")
            {
                string cfgPath = GetHostConfigPath(id, home, appData);
                string parent = Path.GetDirectoryName(cfgPath);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                string existing = File.Exists(cfgPath) ? File.ReadAllText(cfgPath, Encoding.UTF8) : "";
                string cleaned = RemoveDeepSeekBlock(existing).TrimEnd();

                NodeCheckResult node = CheckNodeJs();
                string nodeCmd = (node.Found && !string.IsNullOrEmpty(node.ExecutablePath))
                    ? NormalizeSlashes(node.ExecutablePath)
                    : "node";

                StringBuilder sb = new StringBuilder();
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
                sb.Append("    command: ").Append(nodeCmd).Append("\n");
                sb.Append("    args:\n");
                sb.Append("      - ").Append(appSlash).Append("/server/index.mjs\n");
                sb.Append("      - --data-dir=").Append(dataSlash).Append("\n");
                sb.Append("      - --plugin-root=").Append(appSlash).Append("\n");
                sb.Append("      - --host=deepseek-harness\n");

                File.WriteAllText(cfgPath, sb.ToString(), Utf8NoBom);
                return "Configured DeepSeek Harness: " + cfgPath;
            }

            if (id == "claude" || id == "cursor" || id == "windsurf")
            {
                string cfgPath = GetHostConfigPath(id, home, appData);
                string parent = Path.GetDirectoryName(cfgPath);
                if (!string.IsNullOrEmpty(parent))
                {
                    Directory.CreateDirectory(parent);
                }

                Dictionary<string, object> root = File.Exists(cfgPath)
                    ? ParseJsonObject(File.ReadAllText(cfgPath, Encoding.UTF8))
                    : new Dictionary<string, object>();

                Dictionary<string, object> servers = GetNestedDict(root, "mcpServers");
                if (servers == null)
                {
                    servers = new Dictionary<string, object>();
                    root["mcpServers"] = servers;
                }

                Dictionary<string, object> entry = new Dictionary<string, object>();
                entry["command"] = "node";
                entry["args"] = new object[]
                {
                    appSlash + "/server/index.mjs",
                    "--data-dir=" + dataSlash,
                    "--plugin-root=" + appSlash,
                    "--host=" + id
                };

                servers["screen-snip"] = entry;
                WriteFormattedJson(cfgPath, root);
                return "Configured " + GetHostDisplayName(id) + ": " + cfgPath;
            }

            throw new ArgumentException("Unsupported hostId: " + hostId);
        }

        public static string RemoveIntegration(
            string hostId,
            string userProfileOverride = null,
            string appDataOverride = null)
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

            if (id == "claude" || id == "cursor" || id == "windsurf")
            {
                string cfgPath = GetHostConfigPath(id, home, appData);
                if (!File.Exists(cfgPath))
                {
                    return GetHostDisplayName(id) + " not configured";
                }
                Dictionary<string, object> root = ParseJsonObject(File.ReadAllText(cfgPath, Encoding.UTF8));
                Dictionary<string, object> servers = GetNestedDict(root, "mcpServers");
                if (servers != null && servers.ContainsKey("screen-snip"))
                {
                    servers.Remove("screen-snip");
                    WriteFormattedJson(cfgPath, root);
                    return "Removed from " + GetHostDisplayName(id) + ": " + cfgPath;
                }
                return GetHostDisplayName(id) + " not configured";
            }

            throw new ArgumentException("Unsupported hostId: " + hostId);
        }

        public static List<string> ApplyMany(
            IEnumerable<string> hostIds,
            string appRoot,
            string dataDir,
            string userProfileOverride = null,
            string appDataOverride = null)
        {
            List<string> results = new List<string>();
            if (hostIds == null) return results;

            foreach (string raw in hostIds)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string id = raw.Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(id)) continue;
                results.Add(ApplyIntegration(id, appRoot, dataDir, userProfileOverride, appDataOverride));
            }
            return results;
        }

        public static List<string> RemoveAll(
            string userProfileOverride = null,
            string appDataOverride = null)
        {
            List<string> results = new List<string>();
            for (int i = 0; i < AllHostIds.Length; i++)
            {
                results.Add(RemoveIntegration(AllHostIds[i], userProfileOverride, appDataOverride));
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

            string[] files = Directory.GetFiles(srcDir);
            for (int i = 0; i < files.Length; i++)
            {
                string fileName = Path.GetFileName(files[i]);
                File.Copy(files[i], Path.Combine(dstDir, fileName), true);
            }

            string[] dirs = Directory.GetDirectories(srcDir);
            for (int i = 0; i < dirs.Length; i++)
            {
                string dirName = Path.GetFileName(dirs[i]);
                CopyDirectoryIfExists(dirs[i], Path.Combine(dstDir, dirName));
            }
        }

        private static Dictionary<string, object> ParseJsonObject(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Trim().Length == 0)
            {
                return new Dictionary<string, object>();
            }
            JavaScriptSerializer ser = new JavaScriptSerializer();
            object parsed = ser.DeserializeObject(json);
            Dictionary<string, object> dict = parsed as Dictionary<string, object>;
            if (dict == null)
            {
                return new Dictionary<string, object>();
            }
            return dict;
        }

        private static Dictionary<string, object> GetNestedDict(Dictionary<string, object> parent, string key)
        {
            if (parent == null || !parent.ContainsKey(key)) return null;
            return parent[key] as Dictionary<string, object>;
        }

        private static void WriteFormattedJson(string path, Dictionary<string, object> obj)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            string raw = ser.Serialize(obj);
            string formatted = FormatJson(raw) + "\n";
            File.WriteAllText(path, formatted, Utf8NoBom);
        }

        private static string FormatJson(string rawJson)
        {
            StringBuilder sb = new StringBuilder();
            bool inString = false;
            bool escaped = false;
            int indent = 0;

            for (int i = 0; i < rawJson.Length; i++)
            {
                char ch = rawJson[i];
                if (inString)
                {
                    sb.Append(ch);
                    if (escaped)
                    {
                        escaped = false;
                    }
                    else if (ch == '\\')
                    {
                        escaped = true;
                    }
                    else if (ch == '"')
                    {
                        inString = false;
                    }
                    continue;
                }

                switch (ch)
                {
                    case '"':
                        inString = true;
                        sb.Append(ch);
                        break;
                    case '{':
                    case '[':
                        sb.Append(ch);
                        if (i + 1 < rawJson.Length && rawJson[i + 1] != '}' && rawJson[i + 1] != ']')
                        {
                            indent++;
                            sb.Append('\n');
                            AppendIndent(sb, indent);
                        }
                        break;
                    case '}':
                    case ']':
                        if (i > 0 && rawJson[i - 1] != '{' && rawJson[i - 1] != '[')
                        {
                            indent--;
                            sb.Append('\n');
                            AppendIndent(sb, indent);
                        }
                        sb.Append(ch);
                        break;
                    case ',':
                        sb.Append(ch);
                        sb.Append('\n');
                        AppendIndent(sb, indent);
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(ch))
                        {
                            sb.Append(ch);
                        }
                        break;
                }
            }

            return sb.ToString();
        }

        private static void AppendIndent(StringBuilder sb, int indent)
        {
            for (int i = 0; i < indent; i++)
            {
                sb.Append("  ");
            }
        }
    }
}
