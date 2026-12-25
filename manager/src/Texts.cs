// The texts of the Mod Manager: text\<language>.toml beside the program, the same kind of file as the loader's own texts.
// English is also built in, so that a missing file or line never leaves the player without a message.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace FlameModManager {

    /// <summary>A problem the player is told about: a text by its key, with what fills its {names}.</summary>
    public class ModError : Exception {
        public readonly string Key;
        public ModError(string key, params object[] args) : base(Texts.Get(key, args)) { Key = key; }
    }

    public static class Texts {
        static Dictionary<string, string> english = new Dictionary<string, string>();
        static Dictionary<string, string> chosen = new Dictionary<string, string>();
        public static string Language { get; private set; }
        public static string Folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "text");

        static Texts() {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("en.toml"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                english = Parse(reader.ReadToEnd());
            Language = "en";
        }

        /// <summary>Chooses the language: the one named, else that of Windows, else English.</summary>
        public static void Load(string wanted) {
            string windows = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            foreach (string language in new[] { wanted, windows, "en" }) {
                if (string.IsNullOrEmpty(language) || !Regex.IsMatch(language, "^[a-z0-9_-]{1,16}$")) continue;
                string file = Path.Combine(Folder, language + ".toml");
                try {
                    if (!File.Exists(file)) continue;
                    chosen = Parse(File.ReadAllText(file, new UTF8Encoding(false, true)));
                    Language = language;
                    return;
                } catch (Exception e) {
                    if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw;   // unreadable: the next one
                }
            }
            chosen = new Dictionary<string, string>();
            Language = "en";
        }

        /// <summary>The languages there are files for: name of the file without .toml, and what the language calls itself.</summary>
        public static List<KeyValuePair<string, string>> Languages() {
            var found = new List<KeyValuePair<string, string>>();
            if (!Directory.Exists(Folder)) return found;
            foreach (string file in Directory.GetFiles(Folder, "*.toml")) {
                string code = Path.GetFileNameWithoutExtension(file), name;
                try {
                    if (!Parse(File.ReadAllText(file)).TryGetValue("language.name", out name)) name = code;
                } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
                found.Add(new KeyValuePair<string, string>(code, name));
            }
            return found;
        }

        /// <summary>Texts.Get("mod.removed", "name", mod.Name): the text with {name} filled in.</summary>
        public static string Get(string key, params object[] args) {
            string source, text;
            if (!english.TryGetValue(key, out source)) source = key;
            if (!chosen.TryGetValue(key, out text) || text.Trim().Length == 0 || !KeepsNames(text, source)) text = source;
            var values = new Dictionary<string, string>();
            for (int i = 0; i + 1 < args.Length; i += 2) values[(string) args[i]] = Convert.ToString(args[i + 1], CultureInfo.CurrentCulture);
            // one pass: braces inside a value, for example in a file name, are left alone
            return Regex.Replace(text, @"\{([a-z_]+)\}", m => values.ContainsKey(m.Groups[1].Value) ? values[m.Groups[1].Value] : m.Value);
        }

        public static IEnumerable<string> Keys { get { return english.Keys; } }

        // a translation that leaves out a {name} would hide something from the player: English is used instead
        static bool KeepsNames(string translated, string source) {
            foreach (Match name in Regex.Matches(source, @"\{[a-z_]+\}"))
                if (translated.IndexOf(name.Value, StringComparison.Ordinal) < 0) return false;
            return true;
        }

        /// <summary>Lines  name = "text"  under  [table].  Everything else is passed over.</summary>
        public static Dictionary<string, string> Parse(string data) {
            var result = new Dictionary<string, string>();
            string table = "";
            foreach (string raw in data.Split('\n')) {
                string line = raw.Trim().TrimStart('\uFEFF');
                var head = Regex.Match(line, @"^\[([A-Za-z0-9_.-]+)\]");
                if (head.Success) { table = head.Groups[1].Value + "."; continue; }
                var text = Regex.Match(line, "^([A-Za-z0-9_-]+)\\s*=\\s*\"((?:[^\"\\\\]|\\\\.)*)\"\\s*(#.*)?$");
                if (!text.Success || result.ContainsKey(table + text.Groups[1].Value)) continue;
                result.Add(table + text.Groups[1].Value, Regex.Replace(text.Groups[2].Value, @"\\(.)", Unescape));
            }
            return result;
        }

        static string Unescape(Match m) {
            switch (m.Groups[1].Value) {
                case "n": return Environment.NewLine;
                case "t": return "\t";
                default: return m.Groups[1].Value;
            }
        }
    }
}
