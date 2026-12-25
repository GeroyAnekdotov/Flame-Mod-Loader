// A mod as an archive: what is in it, whether it may be installed, and its description mod.json.
// docs\MOD_FORMAT.md describes the format. An archive is somebody else's file: every name in it is checked before use.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace FlameModManager {

    public class Requirement {
        public string Id, Version;   // Version: at least this one, or null
        public string Below;         // older than this one, or null. Only of a configurator that comes separately
    }

    public class Manifest {
        public string Id, Name, Version, Author = "", Description = "", Website = "", License = "", Loader = "";
        public string Readme = "";   // a document in the archive, with /. Empty: the manager looks for one itself
        public List<Requirement> Requires = new List<Requirement>();
        public List<string> Conflicts = new List<string>();
        public string Configurator;   // what Configure opens: a path in the folder configurator or settings, with /. Or null
        public Requirement For;       // this archive is only the configurator of that mod. Or null

        // What Configure may open. A program is started, everything else is opened with the player's own program for it.
        static readonly string[] Documents = { ".html", ".htm", ".pdf", ".md", ".txt" };
        static readonly string[] TextFiles = { ".ini", ".toml", ".json", ".cfg", ".conf", ".xml", ".yaml", ".yml", ".txt", ".csv", ".properties" };
        public bool IsProgram { get { return Configurator != null && Configurator.EndsWith(".exe", StringComparison.OrdinalIgnoreCase); } }
        public bool OpensSettings { get { return Configurator != null && Configurator.StartsWith("settings/", StringComparison.OrdinalIgnoreCase); } }

        public static bool ValidId(string id) { return id != null && Regex.IsMatch(id, @"\A[a-z0-9][a-z0-9_.-]{0,31}\z") && !id.EndsWith(".") && !Archive.Reserved(id); }

        public static Manifest Parse(string json) {
            IDictionary<string, object> o;
            try { o = new JavaScriptSerializer().DeserializeObject(json.TrimStart('\uFEFF')) as IDictionary<string, object>; }
            catch (ArgumentException e) { throw new ModError("archive.manifest_unreadable", "reason", e.Message); }
            catch (InvalidOperationException e) { throw new ModError("archive.manifest_unreadable", "reason", e.Message); }
            if (o == null) throw new ModError("archive.manifest_unreadable", "reason", "{ }");
            object format;
            if (!o.TryGetValue("format", out format) || !(format is int)) throw new ModError("archive.manifest_field", "field", "format");
            if ((int) format != 1) throw new ModError("archive.manifest_newer", "format", format);
            var m = new Manifest {
                Id = Field(o, "id", true), Name = Field(o, "name", true), Version = Field(o, "version", true), Author = Field(o, "author", false),
                Description = Field(o, "description", false), Website = Field(o, "website", false), License = Field(o, "license", false),
                Loader = Field(o, "loader", false), Readme = Field(o, "readme", false).Replace('\\', '/')
            };
            if (!ValidId(m.Id)) throw new ModError("archive.manifest_field", "field", "id");
            if (m.Readme != "" && !(Archive.SafeName(m.Readme) && Documents.Contains(TypeOf(m.Readme)))) throw new ModError("archive.manifest_field", "field", "readme");
            foreach (object item in List(o, "requires")) {
                var r = item as IDictionary<string, object>;   // "id" or {"id": ..., "version": ...}
                var need = r == null ? new Requirement { Id = item as string } : new Requirement { Id = Field(r, "id", true), Version = Field(r, "version", false) };
                if (!ValidId(need.Id) || need.Id == m.Id) throw new ModError("archive.manifest_field", "field", "requires");
                if (need.Version == "") need.Version = null;
                m.Requires.Add(need);
            }
            foreach (object item in List(o, "conflicts")) {
                if (!ValidId(item as string) || (string) item == m.Id) throw new ModError("archive.manifest_field", "field", "conflicts");
                m.Conflicts.Add((string) item);
            }
            var configurator = Table(o, "configurator");
            if (configurator != null) {
                m.Configurator = Field(configurator, "entrypoint", true).Replace('\\', '/');
                string type = TypeOf(m.Configurator);
                bool own = m.Configurator.StartsWith("configurator/", StringComparison.OrdinalIgnoreCase) && (type == ".exe" || Documents.Contains(type));
                if (!Archive.SafeName(m.Configurator) || !(own || (m.OpensSettings && TextFiles.Contains(type)))) throw new ModError("archive.manifest_field", "field", "configurator");
            }
            var target = Table(o, "for");
            if (target != null) {
                m.For = new Requirement { Id = Field(target, "id", true), Version = Field(target, "version", false), Below = Field(target, "below", false) };
                if (m.For.Version == "") m.For.Version = null;
                if (m.For.Below == "") m.For.Below = null;
                if (!ValidId(m.For.Id) || m.For.Id == m.Id || m.Configurator == null || m.OpensSettings) throw new ModError("archive.manifest_field", "field", "for");
            }
            return m;
        }

        static string TypeOf(string path) { return Path.GetExtension(path.Substring(path.LastIndexOf('/') + 1)).ToLowerInvariant(); }   // whatever is in it: checked later

        /// <summary>The website, if it is one a browser may be sent to. Null otherwise.</summary>
        public string Link {
            get {
                Uri link;
                return Uri.TryCreate(Website, UriKind.Absolute, out link) && (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp) ? link.AbsoluteUri : null;
            }
        }

        /// <summary>The document of an installed mod: the one it names, or a readme beside its mod.json. Null: there is none.</summary>
        public string FindReadme(string folder) {
            foreach (string name in Readme != "" ? new[] { Readme } : Documents.Reverse().Select(type => "readme" + type)) {
                string file = Path.Combine(folder, name.Replace('/', '\\'));
                if (File.Exists(file)) return file;
            }
            return null;
        }

        /// <summary>Fills in what mod.json does not say from Flame's own description of a resource pack, resource.toml.</summary>
        public void Complete(string folder) {
            string file = Path.Combine(folder, "resource.toml");
            if (!File.Exists(file) || new FileInfo(file).Length > 1 << 16) return;
            string text = File.ReadAllText(file);
            if (Author == "") Author = Said(text, "authors", 200).Replace(";", ", ");
            if (Description == "") Description = Said(text, "description", 4000);
            string version = Said(text, "version", 200);
            if (Version == Archive.NoVersion && version != "") Version = version;
        }
        static string Said(string toml, string name, int most) {
            var said = Regex.Match(toml, "^[ \\t]*" + name + "[ \\t]*=[ \\t]*(?:\"\"\"(.*?)\"\"\"|\"([^\"\\r\\n]*)\")", RegexOptions.Multiline | RegexOptions.Singleline);
            string text = (said.Groups[1].Value + said.Groups[2].Value).Trim();
            return text.Length > most ? text.Substring(0, most) : text;
        }

        static IDictionary<string, object> Table(IDictionary<string, object> o, string name) {
            object value;
            if (!o.TryGetValue(name, out value) || value == null) return null;
            if (!(value is IDictionary<string, object>)) throw new ModError("archive.manifest_field", "field", name);
            return (IDictionary<string, object>) value;
        }

        static string Field(IDictionary<string, object> o, string name, bool needed) {
            object value;
            if (!o.TryGetValue(name, out value) || value == null) value = "";
            string text = value as string;
            if (text == null || (needed && text.Trim() == "") || text.Length > (name == "description" ? 4000 : 200)) throw new ModError("archive.manifest_field", "field", name);
            return text.Trim();
        }
        static IEnumerable List(IDictionary<string, object> o, string name) {
            object value;
            if (!o.TryGetValue(name, out value) || value == null) return new object[0];
            if (!(value is object[])) throw new ModError("archive.manifest_field", "field", name);
            return (object[]) value;
        }

        /// <summary>For an archive that had none, so that every installed mod has one.</summary>
        public string ToJson() {
            return new JavaScriptSerializer().Serialize(new Dictionary<string, object> {
                { "format", 1 }, { "id", Id }, { "name", Name }, { "version", Version }, { "author", Author }, { "description", Description },
                { "website", Website }, { "loader", Loader }, { "conflicts", Conflicts },
                { "requires", Requires.Select(r => new Dictionary<string, object> { { "id", r.Id }, { "version", r.Version } }).ToArray() }
            });
        }

        /// <summary>1.10 is newer than 1.9: numbers are compared as numbers, everything else as text.</summary>
        public static int CompareVersions(string a, string b) {
            string[] x = Regex.Split(a, @"[.\-+_ ]"), y = Regex.Split(b, @"[.\-+_ ]");
            for (int i = 0; i < Math.Max(x.Length, y.Length); ++i) {
                string l = i < x.Length ? x[i] : "0", r = i < y.Length ? y[i] : "0";
                long m, n;
                bool lNumber = long.TryParse(l, out m), rNumber = long.TryParse(r, out n);
                if (lNumber != rNumber) return lNumber ? 1 : -1;   // 1.0 is newer than 1.0-beta
                int order = lNumber ? m.CompareTo(n) : string.CompareOrdinal(l, r);
                if (order != 0) return order;
            }
            return 0;
        }
    }

    public static class Archive {
        public const string NoVersion = "-";   // of a resource pack without mod.json
        const int MostFiles = 20000;
        const long MostBytes = 4L << 30;
        static readonly HashSet<string> Programs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".exe", ".dll", ".com", ".bat", ".cmd", ".ps1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".msi", ".msp", ".scr", ".pif", ".cpl",
            ".asi", ".ocx", ".sys", ".drv", ".lnk", ".url", ".reg", ".jar"
        };
        static readonly string[] InConfigurator = { ".exe", ".dll", ".js" };   // of those, what a configurator may consist of

        /// <summary>Unpacks an archive into an empty folder, laid out as mod.json, modules, resources, game, configurator, settings. Returns the description.</summary>
        public static Manifest Unpack(string archive, string folder) {
            try {
                using (var zip = ZipFile.OpenRead(archive)) return Unpack(zip, Path.GetFileNameWithoutExtension(archive), folder);
            } catch (InvalidDataException) {
                throw new ModError("archive.not_a_zip", "file", Path.GetFileName(archive));
            }
        }

        static Manifest Unpack(ZipArchive zip, string archiveName, string folder) {
            var files = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            long bytes = 0;
            foreach (var entry in zip.Entries) {
                string name = entry.FullName.Replace('\\', '/');
                if (name.EndsWith("/") || name.StartsWith("__MACOSX/") || Path.GetExtension(name).Equals(".DS_Store", StringComparison.OrdinalIgnoreCase)) continue;
                if (!SafeName(name) || files.ContainsKey(name)) throw new ModError("archive.bad_name", "name", name);
                files.Add(name, entry);
                bytes += entry.Length;
                if (files.Count > MostFiles || bytes > MostBytes) throw new ModError("archive.too_large");
            }
            if (files.Count == 0) throw new ModError("archive.nothing_known");
            if (files.Keys.Any(n => Regex.IsMatch(n, @"(^|/)(Flame|PATCH|DKII)\.dll$", RegexOptions.IgnoreCase))) throw new ModError("archive.whole_flame");

            var plan = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);   // where in the mod's folder -> from
            string top = files.Keys.Select(n => n.Contains("/") ? n.Substring(0, n.IndexOf('/') + 1) : "").Aggregate((a, b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) ? a : "");
            string root = files.ContainsKey("mod.json") ? "" : top != "" && files.ContainsKey(top + "mod.json") ? top : null;
            Manifest manifest = null;
            if (root != null) {
                foreach (var file in files) plan.Add(file.Key.Substring(root.Length), file.Value);
                manifest = Manifest.Parse(Encoding.UTF8.GetString(Bytes(plan["mod.json"], 1 << 20)));
            } else {
                manifest = Recognise(files, archiveName, plan);
            }

            bool useful = false;
            foreach (string name in plan.Keys) {
                string part = name.Contains("/") ? name.Substring(0, name.IndexOf('/')).ToLowerInvariant() : "";
                bool module = part == "modules" && Regex.IsMatch(name, @"^[^/]+/[^/]+\.dll$", RegexOptions.IgnoreCase);
                bool configurator = part == "configurator" && manifest.Configurator != null && InConfigurator.Contains(Path.GetExtension(name).ToLowerInvariant());
                if (!module && !configurator && Programs.Contains(Path.GetExtension(name))) throw new ModError("archive.program", "name", name);
                if (part == "resources" && !Regex.IsMatch(name, "^[^/]+/(Data|DK2TextureCache)/", RegexOptions.IgnoreCase)) throw new ModError("archive.resource_layout", "name", name);
                if (part == "game" && !AllowedInGame(name.Substring(5))) throw new ModError("archive.game_layout", "name", name);
                if (manifest.For != null && (part == "modules" || part == "resources" || part == "game" || part == "settings")) throw new ModError("archive.only_configurator", "name", name);
                useful |= module || part == "resources" || part == "game" || manifest.For != null;
            }
            if (manifest.Configurator != null) {
                ZipArchiveEntry entry;
                if (!plan.TryGetValue(manifest.Configurator, out entry)) throw new ModError("archive.no_configurator", "name", manifest.Configurator);
                if (manifest.IsProgram && !IsWindowsProgram(entry)) throw new ModError("archive.no_program", "name", manifest.Configurator);
            }
            if (!useful) throw new ModError("archive.nothing_known");
            if (manifest.Readme != "" && !plan.ContainsKey(manifest.Readme)) throw new ModError("archive.no_readme", "name", manifest.Readme);

            foreach (var file in plan) {
                string target = Path.Combine(folder, file.Key.Replace('/', '\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                // the size was only what the archive claims: never write more
                using (var from = file.Value.Open()) using (var to = File.Create(target)) Copy(from, to, file.Value.Length);
            }
            foreach (string dll in Modules(folder)) {
                string damage = ModuleFile.Read(dll).Damage;
                if (damage != null) throw new ModError("archive.module", "reason", damage);
            }
            if (root == null) {
                if (manifest.Id == null) {   // a single module: it names itself
                    var module = ModuleFile.Read(Modules(folder)[0]);
                    manifest.Id = module.Id;
                    manifest.Name = module.Id;
                    manifest.Version = module.Version;
                }
                File.WriteAllText(Path.Combine(folder, "mod.json"), manifest.ToJson());
            }
            return manifest;
        }

        // An archive without mod.json: one module, or a resource pack as Flame has always taken them.
        static Manifest Recognise(Dictionary<string, ZipArchiveEntry> files, string archiveName, Dictionary<string, ZipArchiveEntry> plan) {
            var dlls = files.Keys.Where(n => n.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToList();
            var packs = files.Keys.Select(n => Regex.Match(n, "^(|.*?/)(Data|DK2TextureCache)/", RegexOptions.IgnoreCase)).Where(m => m.Success)
                .Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (dlls.Count + packs.Count > 1) throw new ModError("archive.several");
            if (dlls.Count == 1) {
                foreach (var file in files) {
                    string name = file.Key.Substring(file.Key.LastIndexOf('/') + 1);
                    if (file.Key == dlls[0]) plan.Add("modules/" + name, file.Value);
                    else if (!plan.ContainsKey(name)) plan.Add(name, file.Value);
                }
                return new Manifest();
            }
            if (packs.Count == 0) throw new ModError("archive.nothing_known");
            foreach (var file in files) {
                if (file.Key.StartsWith(packs[0], StringComparison.OrdinalIgnoreCase)) {
                    string inside = file.Key.Substring(packs[0].Length);
                    plan.Add(Regex.IsMatch(inside, "^(Data|DK2TextureCache)/", RegexOptions.IgnoreCase) ? "resources/" + inside : inside, file.Value);
                }
            }
            foreach (var file in files) {   // a readme beside the folder of the pack
                string name = file.Key.Substring(file.Key.LastIndexOf('/') + 1);
                if (packs[0].StartsWith(file.Key.Substring(0, file.Key.Length - name.Length), StringComparison.OrdinalIgnoreCase)
                    && Regex.IsMatch(name, @"^readme\.(txt|md|pdf|html?)$", RegexOptions.IgnoreCase) && !plan.ContainsKey(name)) plan.Add(name, file.Value);
            }
            string pack = packs[0] == "" ? archiveName : packs[0].TrimEnd('/').Split('/').Last();
            string id = Regex.Replace(pack.ToLowerInvariant(), "[^a-z0-9_.-]+", "-").Trim('-', '.', '_');
            if (id.Length > 32) id = id.Substring(0, 32).Trim('-', '.', '_');
            if (!Manifest.ValidId(id)) id = "resource-pack";
            return new Manifest { Id = id, Name = pack.Length > 200 ? id : pack, Version = NoVersion };
        }

        public static string[] Modules(string folder) {
            string modules = Path.Combine(folder, "modules");
            return Directory.Exists(modules) ? Directory.GetFiles(modules, "*.dll").OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0];
        }

        // A relative path that Windows takes as it is written.
        public static bool SafeName(string name) {
            if (name.Length == 0 || name.Length > 180) return false;
            foreach (string part in name.Split('/')) {
                if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") || part.StartsWith(" ")) return false;   // "..", too
                if (part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Reserved(part)) return false;
            }
            return true;
        }
        public static bool Reserved(string name) { return Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)", RegexOptions.IgnoreCase); }

        // Not the loader's and the manager's own folder, not the player's saved games and settings.
        static bool AllowedInGame(string name) { return !Regex.IsMatch(name, "^(flame|Data/Save|Data/Settings)(/|$)", RegexOptions.IgnoreCase); }

        static bool IsWindowsProgram(ZipArchiveEntry entry) {
            using (var from = entry.Open()) return from.ReadByte() == 'M' && from.ReadByte() == 'Z';
        }
        static byte[] Bytes(ZipArchiveEntry entry, long most) {
            if (entry.Length > most) throw new ModError("archive.too_large");
            using (var from = entry.Open()) using (var to = new MemoryStream()) {
                Copy(from, to, entry.Length);
                return to.ToArray();
            }
        }
        static void Copy(Stream from, Stream to, long most) {
            var buffer = new byte[81920];
            for (int got; (got = from.Read(buffer, 0, buffer.Length)) > 0; to.Write(buffer, 0, got))
                if ((most -= got) < 0) throw new InvalidDataException();
        }
    }
}
