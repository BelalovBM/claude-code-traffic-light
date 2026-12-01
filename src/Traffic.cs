using System;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Semaphore
{
    // CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC keeps Claude Code from asking Anthropic for anything but the model's
    // replies, and the figures of /usage count as non-essential: with it, /usage prints only its header and saves
    // nothing, so the limits have no exact figures. The program's own /usage is run without it (see UsageRefresh.Run):
    // that one run asks for the figures, as a /usage typed by hand would, and nothing else; the user's other sessions
    // keep the setting. An organization's policy (managed settings) is above anything the program may pass, and is
    // left as it is.
    static class Traffic
    {
        internal const string Variable = "CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC";

        // VSCode: only in the settings of VS Code (or an editor built on it), which pass it to the Claude Code of the
        // extension: the extension's own /usage gets no figures, the program's /usage is not affected.
        internal enum Source { None, VSCode, Environment, Settings, Policy }

        // Where the setting comes from, the strongest first; None when it is not set. Read again at most once a minute.
        public static Source Find()
        {
            DateTime now = DateTime.UtcNow;
            if (now - foundAt < TimeSpan.FromMinutes(1)) return found;
            Source s = Source.None;
            try { s = Look(); }
            catch (Exception ex) { Log.Write("Could not look for " + Variable + ": " + ex.Message); }
            if (s != found) Log.Write(s == Source.None ? Variable + " is not set" : Variable + " is set (" + s.ToString().ToLowerInvariant() + ")");
            found = s;
            foundAt = now;
            return s;
        }

        static Source found;
        static DateTime foundAt = DateTime.MinValue;

        static Source Look()
        {
            // Managed settings on Windows: the policy keys in the registry and the files under Program Files.
            foreach (RegistryKey root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                using (RegistryKey k = root.OpenSubKey(@"SOFTWARE\Policies\ClaudeCode"))
                    if (k != null && IsOn(ValueIn(k.GetValue("Settings") as string))) return Source.Policy;
            string managed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ClaudeCode");
            if (IsOn(ValueIn(Read(Path.Combine(managed, "managed-settings.json"))))) return Source.Policy;
            string drop = Path.Combine(managed, "managed-settings.d");
            if (Directory.Exists(drop))
                foreach (string f in Directory.GetFiles(drop, "*.json"))
                    if (IsOn(ValueIn(Read(f)))) return Source.Policy;

            // The user's own settings: the "env" block of Claude Code's settings file.
            if (IsOn(ValueIn(Read(Path.Combine(ClaudeHome.Dir, "settings.json"))))) return Source.Settings;

            // A variable of Windows: this program's environment, or the user's set after it started.
            if (IsOn(Environment.GetEnvironmentVariable(Variable))) return Source.Environment;
            if (IsOn(Environment.GetEnvironmentVariable(Variable, EnvironmentVariableTarget.User))) return Source.Environment;

            // The settings of VS Code and the editors built on it: "claudeCode.environmentVariables".
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            foreach (string editor in new[] { "Code", "Code - Insiders", "Cursor", "VSCodium" })
                if (IsOn(ValueInEditor(Read(Path.Combine(appData, editor, "User", "settings.json"))))) return Source.VSCode;
            return Source.None;
        }

        // The value an editor's settings give the variable in the list "claudeCode.environmentVariables" of
        // { "name": ..., "value": ... } entries (in either order), or null.
        static readonly Regex EditorRx = new Regex(
            "\\{[^{}]*\"name\"\\s*:\\s*\"" + Variable + "\"[^{}]*\\}", RegexOptions.Compiled);
        static readonly Regex EditorValueRx = new Regex("\"value\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.Compiled);

        internal static string ValueInEditor(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int list = json.IndexOf("\"claudeCode.environmentVariables\"", StringComparison.Ordinal);
            if (list < 0) return null;
            Match entry = EditorRx.Match(json, list);
            if (!entry.Success) return null;
            Match value = EditorValueRx.Match(entry.Value);
            return value.Success ? value.Groups[1].Value : null;
        }

        static string Read(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : null; }
            catch (Exception) { return null; }
        }

        static readonly Regex ValueRx = new Regex("\"" + Variable + "\"\\s*:\\s*(?:\"([^\"]*)\"|([^,}\\s]+))", RegexOptions.Compiled);

        // The value the variable is given in a settings file (JSON), or null when it is not there.
        internal static string ValueIn(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            Match m = ValueRx.Match(json);
            if (!m.Success) return null;
            if (m.Groups[1].Success) return m.Groups[1].Value;
            return m.Groups[2].Value == "null" ? null : m.Groups[2].Value;
        }

        // Claude Code tests this variable for being non-empty, not for a "true": "0" and "false" switch it on as well.
        // Only an empty value, the one the program passes for its own /usage, leaves it off.
        internal static bool IsOn(string value)
        {
            return !string.IsNullOrEmpty(value);
        }
    }
}
