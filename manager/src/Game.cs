// One installation of the game: the loader in it, its mods, and every file the manager put there.
//
//   flame\manager\state.json    what is installed and enabled, and every file the manager wrote, with its hash
//   flame\manager\mods\<id>     an installed mod, unpacked
//   flame\manager\backup        the files that were replaced, under the names they had
//   flame\manager\kept          files of ours that somebody changed since; moved here instead of being deleted
//   flame\manager\installed.toml  what is installed, for the list of mods in the game. Written here, never read
//   flame\manager\program.txt  where this program is: DKII-DX.exe opens it at a plain start (Flame\src\patches\mod_manager.cpp)
//   flame\modules\order.txt      the order in which the loader starts the modules
//
//   flame\settings\<id>         the player's settings of a mod. The manager makes the folder and puts in what the mod brings and the
//                               player does not have; from then on it is the mod's and the player's, and nothing here changes or deletes it
//
// Changing something means: say which files should be there, then make the folder so (Apply). The order in Apply keeps the
// folder repairable at every moment: originals are copied first, then the state names every file about to be written, then the
// files change, each in one step. After a crash the next Apply finishes the work.
//
// The loader's files change only when the loader is installed, updated or repaired; a change of the mods leaves them alone, so
// a player who does not want an update keeps a loader and mods that fit each other. Plan says what the loader needs.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace FlameModManager {

    public class Mod {
        public Manifest Info;
        public string Folder;
        public bool Enabled;
        public string Readme;   // the file, or null
        public List<ModuleFile> Modules = new List<ModuleFile>();
        public List<string> Resources = new List<string>(), GameFiles = new List<string>();   // paths below resources and game
        public List<string> Settings = new List<string>();   // paths below settings: what the player's folder begins with
        public string Id { get { return Info.Id; } }
        public string Name { get { return Info.Name; } }
    }

    public enum LoaderStatus { Missing, OtherVersion, Damaged, Installed }

    /// <summary>What the loader needs. Automatic: it can be put in order without asking. ReplaceFlame, Update and Repair: the player decides.
    /// Newer: a newer loader than ours is there, and stays. FinishRemoval: removing everything was cut off.</summary>
    public enum LoaderStep { None, Automatic, ReplaceFlame, Update, Repair, Newer, FinishRemoval }

    public class LoaderPlan {
        public LoaderStep Step;
        public bool KeepLoader;                               // only files of mods have to be put in order
        public string From = "";                              // the version that is there
        public List<Mod> Unfit = new List<Mod>();             // enabled mods that do not fit our loader, with those that need them
        public List<string> UnfitByHand = new List<string>(); // files in flame\modules that would keep the game from starting
        public List<string> Changed = new List<string>();     // files somebody has put in place of ours
    }

    public class Game {
        class Written { public string Path, Hash; public bool Original, Unknown; }   // Original: a file was there before. Unknown: ours already was

        public const string Executable = "DKII-DX.exe";
        // Dungeon Keeper II 1.7, the same file in the GOG and the Steam edition: the one the loader was tested with (Flame\tools\flame_loader\executable.cpp)
        const string TestedExecutable = "a5957e8c52b6dee80ddf6cc1d3ea5079aaaad4d11b40e0f067d34ff4157ce9bb";

        public readonly string Folder;
        /// <summary>In the player's order, which is the order the game takes them in: modules are started from the first to the last, and
        /// the game looks for a file in the resource packs from the first to the last.</summary>
        public readonly List<Mod> Mods = new List<Mod>();
        /// <summary>The mods the player sees. A configurator that came separately is not one of them: it is installed like a mod, but
        /// is never enabled, puts nothing into the game, and shows itself only as the button of the mod it belongs to.</summary>
        public List<Mod> Listed { get { return Mods.Where(m => m.Info.For == null).ToList(); } }
        readonly string package;                            // the loader that came with this manager
        readonly List<Written> written = new List<Written>();
        bool loaderWanted, unfinished;
        string task = "";   // what an unfinished change was about: "loader", "remove", or "" for mods
        string loaderVersion = "";

        string Own { get { return Path.Combine(Folder, @"flame\manager"); } }
        string StateFile { get { return Path.Combine(Own, "state.json"); } }
        string In(string path) { return Path.Combine(Folder, path); }
        string Backup(string path) { return Path.Combine(Own, "backup", path); }

        public static bool IsGame(string folder) {
            try { return File.Exists(Path.Combine(folder, Executable)) && Directory.Exists(Path.Combine(folder, "Data")); }
            catch (ArgumentException) { return false; }
        }

        // ---- finding it: only what the shops wrote down is read, no disk is searched ----

        const string SteamNumber = "2616460", GogNumber = "1207658959";   // Dungeon Keeper II in the two shops
        const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\";

        /// <summary>Installations that GOG or Steam has registered on this computer, each once.</summary>
        public static List<string> Find() {
            var roots = new List<RegistryKey>();
            try {
                foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 }) roots.Add(RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view));
                roots.Add(RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default));
                return Find(roots);
            } finally { foreach (var root in roots) root.Dispose(); }
        }
        /// <summary>The same with other keys in place of HKEY_LOCAL_MACHINE and HKEY_CURRENT_USER, for the tests.</summary>
        public static List<string> Find(IEnumerable<RegistryKey> roots) {
            var candidates = new List<string>();
            var steams = new List<string>();
            foreach (var root in roots) {
                IfReadable(() => {
                    using (var games = root.OpenSubKey(@"SOFTWARE\GOG.com\Games"))
                        if (games != null) foreach (string name in games.GetSubKeyNames()) candidates.Add(Registered(games, name, "path"));
                });
                candidates.Add(Registered(root, Uninstall + GogNumber + "_is1", "InstallLocation"));
                candidates.Add(Registered(root, Uninstall + "Steam App " + SteamNumber, "InstallLocation"));
                steams.Add(Registered(root, @"SOFTWARE\Valve\Steam", "InstallPath"));
                steams.Add(Registered(root, @"SOFTWARE\Valve\Steam", "SteamPath"));
            }
            foreach (string steam in Folders(steams)) candidates.AddRange(InSteam(steam));
            return Folders(candidates).Where(IsGame).ToList();
        }
        // Steam lists its libraries, its own folder among them, and every library holds one file for each game in it.
        static List<string> InSteam(string steam) {
            var libraries = new[] { steam }.Concat(SteamValues(steam, "libraryfolders.vdf", "path"));
            return Folders(libraries).SelectMany(library => SteamValues(library, "appmanifest_" + SteamNumber + ".acf", "installdir")
                .Select(name => library + @"\steamapps\common\" + name)).ToList();
        }
        // "name"  "value", with \\ for \ in the value
        static List<string> SteamValues(string library, string file, string name) {
            var values = new List<string>();
            IfReadable(() => values.AddRange(Regex.Matches(File.ReadAllText(library + @"\steamapps\" + file), "\"" + name + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase)
                .Cast<Match>().Select(m => Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1"))));
            return values;
        }
        static string Registered(RegistryKey root, string key, string value) {
            string text = null;
            IfReadable(() => { using (var opened = root.OpenSubKey(key)) if (opened != null) text = opened.GetValue(value) as string; });
            return text;
        }
        // Full paths, written one way, each once. What is no full path is left out.
        static List<string> Folders(IEnumerable<string> paths) {
            var folders = new List<string>();
            foreach (string path in paths) IfReadable(() => {
                if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path)) return;
                string folder = Path.GetFullPath(path).TrimEnd('\\');
                if (!folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) folders.Add(folder);
            });
            return folders;
        }
        // An entry that cannot be read or makes no sense is passed over: the player can always choose the folder.
        static void IfReadable(Action read) {
            try { read(); }
            catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { } catch (IOException) { }
            catch (ArgumentException) { } catch (NotSupportedException) { }
        }

        public Game(string folder, string loaderPackage) {
            if (!IsGame(folder)) throw new ModError("game.not_a_game", "folder", folder, "file", Executable);
            Folder = Path.GetFullPath(folder).TrimEnd('\\');
            package = loaderPackage;
            Load();
        }

        // ---- what is there ----

        public bool TestedEdition { get { return HashOf(In(Executable)) == TestedExecutable; } }
        public string PackageVersion { get { return VersionOf(package); } }
        /// <summary>The version of the loader in the game, also of one that was installed by hand.</summary>
        public string LoaderVersion { get { return loaderWanted ? loaderVersion : VersionOf(Folder); } }
        public LoaderBuild Loader { get { return LoaderBuild.Read(loaderWanted ? In(@"flame\Flame.dll") : Path.Combine(package, @"flame\Flame.dll")); } }
        public bool OtherFlame { get { return !loaderWanted && File.Exists(In(@"flame\Flame.dll")) && !ByHand(PackageFiles()); } }
        // exactly our loader, put there by the player as its readme says
        bool ByHand(Dictionary<string, string> files) {
            var programs = files.Keys.Where(IsProgram).ToList();
            return !loaderWanted && programs.Count > 0 && programs.All(path => HashOf(In(path)) == HashOf(files[path]));
        }

        public LoaderStatus Status {
            get {
                if (!loaderWanted) return LoaderStatus.Missing;
                if (unfinished || Damaged().Count > 0) return LoaderStatus.Damaged;
                return IsOurs(PackageFiles()) ? LoaderStatus.Installed : LoaderStatus.OtherVersion;
            }
        }
        List<Written> Damaged() { return written.Where(w => IsProgram(w.Path) ? HashOf(In(w.Path)) != w.Hash : !File.Exists(In(w.Path))).ToList(); }
        // what was installed is what came with this program (or this program has come without a loader)
        bool IsOurs(Dictionary<string, string> files) {
            return files.Count == 0 || (loaderVersion == PackageVersion && files.Where(f => IsProgram(f.Key)).All(f => HashOf(f.Value) == HashIn(f.Key)));
        }
        // files of mods are in modules, resources, or outside of flame
        static bool IsLoaders(string path) {
            return path.Equals("PATCH.dll", StringComparison.OrdinalIgnoreCase) || (path.StartsWith(@"flame\", StringComparison.OrdinalIgnoreCase)
                && !path.StartsWith(@"flame\modules\", StringComparison.OrdinalIgnoreCase) && !path.StartsWith(@"flame\resources\", StringComparison.OrdinalIgnoreCase));
        }
        static bool IsProgram(string path) { return path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase); }
        string HashIn(string path) {
            var w = Find(path);
            return w == null ? null : w.Hash;
        }
        Written Find(string path) { return written.FirstOrDefault(w => w.Path.Equals(path, StringComparison.OrdinalIgnoreCase)); }

        static string VersionOf(string loader) {
            string file = Path.Combine(loader, @"flame\modloader\VERSION.txt");
            return File.Exists(file) ? File.ReadAllText(file).Trim() : "";
        }

        /// <summary>Module DLLs that somebody put into flame\modules by hand. The manager leaves them alone, but the loader loads them.</summary>
        public List<ModuleFile> ForeignModules() {
            string folder = In(@"flame\modules");
            if (!Directory.Exists(folder)) return new List<ModuleFile>();
            return Directory.GetFiles(folder, "*.dll").Where(f => Find(@"flame\modules\" + Path.GetFileName(f)) == null).Select(ModuleFile.Read).ToList();
        }

        /// <summary>Resource packs that somebody put into flame\resources and named in Flame's settings by hand. The game asks them after ours.</summary>
        public List<string> ForeignPacks() {
            return (Config.Packs(ConfigFile) ?? new List<string>()).Where(p => p.IndexOfAny(Path.GetInvalidPathChars()) < 0 && !Mods.Any(m => m.Id.Equals(p, StringComparison.OrdinalIgnoreCase))
                && Directory.Exists(In(@"flame\resources\" + p))).ToList();
        }

        public bool Running {
            get {
                foreach (string name in new[] { "DKII-DX", "DKII" }) foreach (var process in Process.GetProcessesByName(name)) using (process) {
                    if (RunsHere(process.Id)) return true;
                }
                return false;
            }
        }

        // Asks Windows itself: Process.MainModule of .NET fails, in several ways, for a program that begins or ends just now.
        bool RunsHere(int id) {
            const uint Query = 0x1000, Synchronize = 0x100000;
            IntPtr process = OpenProcess(Query | Synchronize, false, id);
            if (process == IntPtr.Zero) return Marshal.GetLastWin32Error() != 87;   // 87: there is no such program any more. Otherwise be careful
            try {
                if (WaitForSingleObject(process, 0) == 0) return false;              // it has ended
                var path = new StringBuilder(32768);
                int length = path.Capacity;
                if (QueryFullProcessImageName(process, 0, path, ref length)) return path.ToString().StartsWith(Folder + "\\", StringComparison.OrdinalIgnoreCase);
                return WaitForSingleObject(process, 2000) != 0;                      // it is ending; if not, be careful
            } finally { CloseHandle(process); }
        }

        // Files of a running program cannot be replaced or deleted.
        void NoneRunsIn(Mod mod) {
            if (!mod.Info.IsProgram) return;
            foreach (var process in Process.GetProcesses()) using (process) {
                string path = PathOf(process.Id);
                if (path != null && path.StartsWith(mod.Folder + "\\", StringComparison.OrdinalIgnoreCase)) throw new ModError("configure.running", "mod", mod.Name);
            }
        }
        static string PathOf(int id) {
            IntPtr process = OpenProcess(0x1000, false, id);
            if (process == IntPtr.Zero) return null;
            try {
                var path = new StringBuilder(32768);
                int length = path.Capacity;
                return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : null;
            } finally { CloseHandle(process); }
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int id);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int length);

        // ---- what does not go together ----

        /// <summary>Everything that keeps this set of mods from running, with the mods it is about.</summary>
        public List<Problem> Check(ICollection<Mod> enabled) { return Check(enabled, Loader, ForeignModules()); }
        List<Problem> Check(ICollection<Mod> enabled, LoaderBuild loader, List<ModuleFile> byHand) {
            var problems = new List<Problem>();
            foreach (var mod in enabled) problems.AddRange(CheckAlone(mod, loader));
            var foreign = new Mod { Info = new Manifest { Id = "", Name = Texts.Get("mods.by_hand") } };
            foreign.Modules = byHand;
            foreach (var module in foreign.Modules) {
                string misfit = module.Misfit(loader);
                if (misfit != null) problems.Add(new Problem(misfit, foreign));
            }
            foreach (var mod in enabled) foreach (var need in mod.Info.Requires) {
                var found = enabled.FirstOrDefault(m => m.Id == need.Id);
                if (found == null || TooOld(found, need)) problems.Add(new Problem(Missing(mod, need), mod) { Need = need });
            }
            var all = enabled.ToList();
            if (foreign.Modules.Count > 0) all.Add(foreign);
            for (int i = 0; i < all.Count; ++i) for (int j = i; j < all.Count; ++j) Compare(all[i], all[j], problems);
            int count = all.Sum(m => m.Modules.Count);
            if (count > ModuleFile.Most) problems.Add(new Problem(Texts.Get("check.too_many", "count", count, "max", ModuleFile.Most)));
            return problems;
        }

        public List<Problem> CheckAlone(Mod mod, LoaderBuild loader) {
            var problems = new List<Problem>();
            foreach (var module in mod.Modules) {
                string misfit = module.Misfit(loader);
                if (misfit == null) continue;
                if (mod.Info.Loader != "" && module.Damage == null) misfit += " " + Texts.Get("module.made_for", "version", mod.Info.Loader);
                problems.Add(new Problem(misfit, mod));
            }
            // Flame keeps paths of a pack in buffers of 260 characters
            foreach (string file in mod.Resources) if (In(@"flame\resources\" + mod.Id + "\\" + file).Length > 250) {
                problems.Add(new Problem(Texts.Get("check.path_too_long", "file", file), mod));
                break;
            }
            return problems;
        }

        static void Compare(Mod a, Mod b, List<Problem> problems) {
            for (int i = 0; i < a.Modules.Count; ++i) for (int j = a == b ? i + 1 : 0; j < b.Modules.Count; ++j) {
                ModuleFile x = a.Modules[i], y = b.Modules[j];
                if (x.Damage != null || y.Damage != null) continue;
                string first = a.Id == "" ? x.Name : a.Name, second = b.Id == "" ? y.Name : b.Name;   // by hand: there is only the file
                if (x.Id == y.Id) {
                    problems.Add(new Problem(Texts.Get("check.same_id", "mod", first, "other", second, "id", x.Id), a, b));
                    continue;   // of course they replace the same functions
                }
                if (x.Name.Equals(y.Name, StringComparison.OrdinalIgnoreCase)) problems.Add(new Problem(Texts.Get("check.same_file", "mod", first, "other", second, "file", x.Name), a, b));
                var both = x.Replaces.Intersect(y.Replaces).Select(ModuleFile.Readable).ToList();
                if (both.Count > 0) problems.Add(new Problem(Texts.Get("check.same_function", "mod", first, "other", second, "function", Some(both)), a, b));
            }
            if (a == b) return;
            if (a.Info.Conflicts.Contains(b.Id) || b.Info.Conflicts.Contains(a.Id)) problems.Add(new Problem(Texts.Get("check.declared", "mod", a.Name, "other", b.Name), a, b));
            var files = a.GameFiles.Intersect(b.GameFiles, StringComparer.OrdinalIgnoreCase).ToList();
            if (files.Count > 0) problems.Add(new Problem(Texts.Get("check.same_game_file", "mod", a.Name, "other", b.Name, "file", Some(files)), a, b));
        }

        /// <summary>Resource packs that both bring a file. Not a mistake: the one higher in the list is used.</summary>
        public List<string> Overlaps() {
            var notes = new List<string>();
            var packs = Mods.Where(m => m.Enabled && m.Resources.Count > 0).ToList();
            for (int i = 0; i < packs.Count; ++i) for (int j = i + 1; j < packs.Count; ++j) {
                int count = packs[i].Resources.Intersect(packs[j].Resources, StringComparer.OrdinalIgnoreCase).Count();
                if (count > 0) notes.Add(Texts.Get("check.overlap", "mod", packs[i].Name, "other", packs[j].Name, "count", count));
            }
            return notes;
        }

        /// <summary>How the mods stand together: what the line beside "Start Game" says, and what lies behind it.</summary>
        public Compatibility Compatibility() {
            var all = new Compatibility();
            var status = Status;
            var loader = Loader;
            var byHand = ForeignModules();
            all.Problems = Check(Mods.Where(m => m.Enabled).ToList(), loader, byHand);
            if (status == LoaderStatus.Damaged) all.Errors.Add(Texts.Get("loader.damaged"));
            // without the loader the game starts, only without mods
            if (status == LoaderStatus.Missing) all.Warnings.Add(Texts.Get("compat.no_loader"));
            (status == LoaderStatus.Missing ? all.Warnings : all.Errors).AddRange(all.Problems.Select(p => p.Message).Distinct());
            foreach (var mod in Listed.Where(m => !m.Enabled)) {
                var blocked = Enabling(mod, loader, byHand).Blocked;
                if (blocked.Count == 0) continue;
                all.Unusable.Add(mod);
                all.Warnings.Add(Texts.Get("compat.unusable", "mod", mod.Name, "reason", string.Join(" ", blocked.Select(p => p.Message).Distinct())));
            }
            all.Notes = Overlaps();
            return all;
        }

        static string Some(List<string> items) { return items.Count <= 3 ? string.Join(", ", items) : string.Join(", ", items.Take(3)) + Texts.Get("check.and_more", "count", items.Count - 3); }
        static bool TooOld(Mod mod, Requirement need) { return need.Version != null && Manifest.CompareVersions(mod.Info.Version, need.Version) < 0; }
        static string Missing(Mod mod, Requirement need) {
            return need.Version == null ? Texts.Get("check.requires", "mod", mod.Name, "needed", need.Id) : Texts.Get("check.requires_version", "mod", mod.Name, "needed", need.Id, "version", need.Version);
        }

        // ---- choosing ----

        /// <summary>What enabling a mod means: what comes along, what has to go, and what makes it impossible.</summary>
        public Choice Enabling(Mod mod) { return Enabling(mod, Loader, ForeignModules()); }
        Choice Enabling(Mod mod, LoaderBuild loader, List<ModuleFile> byHand) {
            var choice = new Choice();
            var set = new List<Mod>(Mods.Where(m => m.Enabled && m != mod));
            var open = new Queue<Mod>(new[] { mod });
            var wanted = new List<Mod>();
            while (open.Count > 0) {
                var next = open.Dequeue();
                if (wanted.Contains(next)) continue;
                wanted.Add(next);
                if (!set.Contains(next)) set.Add(next);
                foreach (var need in next.Info.Requires) {
                    var found = Mods.FirstOrDefault(m => m.Id == need.Id && m.Info.For == null);
                    if (found == null || TooOld(found, need)) choice.Blocked.Add(new Problem(Missing(next, need), next) { Need = need });
                    else open.Enqueue(found);
                }
            }
            choice.Also = wanted.Where(m => m != mod && !m.Enabled).ToList();
            if (choice.Blocked.Count > 0) return choice;
            foreach (var problem in Check(set, loader, byHand)) {
                if (!problem.Mods.Any(wanted.Contains) && problem.Mods.Count > 0) continue;   // it was there before and is not about this mod
                var others = problem.Mods.Where(m => !wanted.Contains(m) && set.Contains(m)).ToList();
                if (others.Count == 0) choice.Blocked.Add(problem);
                else {
                    choice.Reasons.Add(problem);
                    foreach (var other in others) foreach (var gone in With(other, set)) if (!choice.Instead.Contains(gone)) choice.Instead.Add(gone);
                }
            }
            // the mod itself, or something it needs, stands on a mod that would have to go
            if (choice.Instead.Any(wanted.Contains)) { choice.Blocked.AddRange(choice.Reasons); choice.Instead.Clear(); }
            choice.Result = set.Where(m => !choice.Instead.Contains(m)).ToList();
            return choice;
        }

        /// <summary>The enabled mods that cannot be without this one, and itself.</summary>
        public List<Mod> With(Mod mod, IEnumerable<Mod> among = null) {
            var gone = new List<Mod> { mod };
            var enabled = (among ?? Mods.Where(m => m.Enabled)).ToList();
            for (int i = 0; i < gone.Count; ++i)
                gone.AddRange(enabled.Where(m => !gone.Contains(m) && m.Info.Requires.Any(r => r.Id == gone[i].Id)).ToList());
            return gone;
        }

        // ---- configuring ----

        /// <summary>The player's settings of a mod. It outlives updates, disabling and the removal of the mod.</summary>
        public string SettingsOf(Mod mod) { return In(@"flame\settings\" + mod.Id); }

        /// <summary>The mod a separate configurator is for, if it is installed in a version that fits. Null otherwise.</summary>
        public Mod TargetOf(Mod configurator) {
            var need = configurator.Info.For;
            var mod = need == null ? null : Mods.FirstOrDefault(m => m.Id == need.Id && m.Info.For == null);
            return mod == null || TooOld(mod, need) || (need.Below != null && Manifest.CompareVersions(mod.Info.Version, need.Below) >= 0) ? null : mod;
        }

        /// <summary>What configures this mod: a separate configurator that fits (the one installed last) goes before that of the mod itself.
        /// Null: there is none.</summary>
        public Mod ConfiguratorOf(Mod mod) {
            if (mod.Info.For != null) return null;
            return Mods.LastOrDefault(m => TargetOf(m) == mod) ?? (mod.Info.Configurator == null ? null : mod);
        }

        /// <summary>The separate configurators that name this mod, also those for another version of it.</summary>
        public List<Mod> ConfiguratorsFor(Mod mod) { return Mods.Where(m => m.Info.For != null && m.Info.For.Id == mod.Id).ToList(); }

        /// <summary>The separate configurators whose mod is not installed.</summary>
        public List<Mod> Waiting { get { return Mods.Where(m => m.Info.For != null && !Listed.Any(l => l.Id == m.Info.For.Id)).ToList(); } }

        /// <summary>Opens the configurator. A program is told by its environment which mod it is for; it runs with the rights of the player.</summary>
        public Process Configure(Mod mod) {
            var by = ConfiguratorOf(mod);
            if (by == null) throw new ModError("configure.none", "mod", mod.Name);
            try { PutSettings(mod); }
            catch (UnauthorizedAccessException) { throw new ModError("game.no_access", "folder", Folder); }
            string path = by.Info.Configurator.Replace('/', '\\');
            string file = by.Info.OpensSettings ? Path.Combine(SettingsOf(mod), path.Substring("settings\\".Length)) : Path.Combine(by.Folder, path);
            if (!File.Exists(file)) throw new ModError("configure.missing", "mod", by.Name, "file", file);
            var start = new ProcessStartInfo(file) { WorkingDirectory = Path.GetDirectoryName(file), UseShellExecute = false };
            if (by.Info.IsProgram) {
                start.EnvironmentVariables["FLAME_MOD_ID"] = mod.Id;
                start.EnvironmentVariables["FLAME_MOD_VERSION"] = mod.Info.Version;
                start.EnvironmentVariables["FLAME_MOD_FOLDER"] = mod.Folder;
                start.EnvironmentVariables["FLAME_MOD_SETTINGS"] = SettingsOf(mod);
                start.EnvironmentVariables["FLAME_GAME_FOLDER"] = Folder;
            }
            try { return by.Info.IsProgram ? Process.Start(start) : OpenDocument(file); }
            catch (System.ComponentModel.Win32Exception e) {
                if (e.NativeErrorCode == 740) throw new ModError("configure.elevation", "mod", by.Name);
                throw new ModError("configure.failed", "mod", by.Name, "reason", e.Message);
            }
        }

        /// <summary>Opens the readme of a mod in the player's own program for it.</summary>
        public static Process ShowReadme(Mod mod) {
            if (!File.Exists(mod.Readme)) throw new ModError("mods.no_file", "mod", mod.Name, "file", mod.Readme);
            return OpenDocument(mod.Readme);
        }
        static Process OpenDocument(string file) {
            try { return Process.Start(new ProcessStartInfo(file) { WorkingDirectory = Path.GetDirectoryName(file) }); }
            catch (System.ComponentModel.Win32Exception e) {
                string[] plain = { ".pdf", ".html", ".htm" };
                if (e.NativeErrorCode != 1155 || plain.Contains(Path.GetExtension(file).ToLowerInvariant())) throw;   // 1155: no program is set for this kind of file
                return Process.Start(new ProcessStartInfo("notepad.exe", "\"" + file + "\"") { UseShellExecute = false });
            }
        }

        // The player's folder begins with the files the mod brings. What is there is never written again.
        void PutSettings(Mod mod) {
            Directory.CreateDirectory(SettingsOf(mod));
            foreach (string file in mod.Settings) {
                string target = Path.Combine(SettingsOf(mod), file);
                if (!File.Exists(target)) Put(Path.Combine(mod.Folder, "settings", file), target);
            }
        }

        // ---- the loader ----

        /// <summary>Looks at the loader and changes nothing.</summary>
        public LoaderPlan Plan() {
            var plan = new LoaderPlan { From = LoaderVersion };
            var files = PackageFiles();
            bool newer = files.Count > 0 && plan.From != "" && Manifest.CompareVersions(plan.From, PackageVersion) > 0;
            var damaged = Damaged();
            bool loaderHurt = damaged.Any(w => IsLoaders(w.Path));
            if (task == "remove") plan.Step = LoaderStep.FinishRemoval;
            else if (!loaderWanted) {
                if (unfinished) { plan.Step = LoaderStep.Automatic; plan.KeepLoader = true; }
                else if (files.Count == 0 || !OtherFlame) plan.Step = LoaderStep.Automatic;
                else plan.Step = plan.From == "" ? LoaderStep.ReplaceFlame : newer ? LoaderStep.Newer : LoaderStep.Update;
            } else if (unfinished) {
                plan.KeepLoader = task != "loader";
                plan.Step = newer && !plan.KeepLoader ? LoaderStep.Newer : LoaderStep.Automatic;
            } else if (damaged.Count > 0 && (!loaderHurt || files.Count == 0 || IsOurs(files))) {
                plan.KeepLoader = !loaderHurt;
                // missing, or the original again (GOG's repair does that): nobody's work is lost
                plan.Changed = damaged.Select(w => w.Path).Where(p => File.Exists(In(p)) && HashOf(In(p)) != HashOf(Backup(p))).ToList();
                plan.Step = plan.Changed.Count == 0 ? LoaderStep.Automatic : LoaderStep.Repair;
            } else if (!IsOurs(files)) plan.Step = newer ? LoaderStep.Newer : LoaderStep.Update;
            else if (OutOfStep) { plan.Step = LoaderStep.Automatic; plan.KeepLoader = true; }

            if (plan.Step == LoaderStep.Update || plan.Step == LoaderStep.ReplaceFlame) {
                var build = PackageBuild;
                plan.Unfit = Unfit(build);
                plan.UnfitByHand = ForeignModules().Where(m => m.Misfit(build) != null).Select(m => m.Name).ToList();
            }
            return plan;
        }
        LoaderBuild PackageBuild { get { return LoaderBuild.Read(Path.Combine(package, @"flame\Flame.dll")); } }
        List<Mod> Unfit(LoaderBuild build) {
            var enabled = Mods.Where(m => m.Enabled).ToList();
            return enabled.Where(m => CheckAlone(m, build).Count > 0).SelectMany(m => With(m)).Distinct().ToList();
        }

        /// <summary>Does what the plan says. Returns the mods that do not fit the loader and were therefore disabled.</summary>
        public List<Mod> CarryOut(LoaderPlan plan) {
            if (!plan.KeepLoader) return InstallLoader();
            SetEnabled(Mods.Where(m => m.Enabled).ToList());
            return new List<Mod>();
        }

        // ---- changing ----

        /// <summary>Installs, updates or repairs the loader. Returns the mods that do not fit it and were therefore disabled.</summary>
        public List<Mod> InstallLoader() {
            Ready();
            if (PackageFiles().Count == 0) throw new ModError("loader.package_missing", "folder", package);
            // the settings of another Flame come back with it
            if (!loaderWanted && OtherFlame) Keep(@"flame\config.toml");
            var unfit = Unfit(PackageBuild);
            Change(true, Mods.Where(m => m.Enabled && !unfit.Contains(m)).ToList(), true);
            return unfit;
        }

        /// <summary>Removes the loader and all mods and puts every replaced file back. Returns what could not be put back.</summary>
        public List<string> RemoveEverything() {
            Ready();
            foreach (var mod in Mods) NoneRunsIn(mod);
            var unknown = written.Where(w => w.Unknown).Select(w => w.Path).ToList();
            task = "remove";
            Change(false, new List<Mod>());
            string settings = Backup(@"flame\config.toml");
            if (File.Exists(settings)) Put(settings, In(@"flame\config.toml"));
            else Config.RemoveIfOnlyOurs(In(@"flame\config.toml"));
            foreach (var mod in Mods.ToList()) Delete(mod.Folder);
            Mods.Clear();
            foreach (string rest in new[] { "mods", "backup" }) Delete(Path.Combine(Own, rest));
            File.Delete(ListFile);
            File.Delete(ProgramFile);
            File.Delete(StateFile);
            loaderVersion = task = "";
            RemoveEmpty(Own);
            foreach (string folder in new[] { @"flame\modules", @"flame\resources", @"flame\text", "flame" }) RemoveEmpty(In(folder));
            return unknown;
        }

        public void SetEnabled(ICollection<Mod> enabled) {
            Ready();
            Change(loaderWanted, enabled);
        }

        /// <summary>There is something RemoveEverything would remove.</summary>
        public bool HasTraces { get { return File.Exists(StateFile) || Mods.Count > 0; } }

        /// <summary>A change was cut off, for example by a crash or a power failure. Plan says how it goes on.</summary>
        public bool Unfinished { get { return unfinished; } }

        /// <summary>Unpacks and examines an archive. Nothing is installed until Install.</summary>
        public Mod Open(string archive) {
            Ready();
            string folder = Path.Combine(Own, "incoming");
            Delete(folder);
            Directory.CreateDirectory(folder);
            try {
                Archive.Unpack(archive, folder);
                return ReadMod(folder);
            } catch { Delete(folder); throw; }
        }
        public void Forget(Mod opened) { Delete(opened.Folder); }

        /// <summary>Puts an opened mod among the installed ones, in place of an older version of it.</summary>
        public Mod Install(Mod opened) {
            Ready();
            string folder = Path.Combine(Own, "mods", opened.Id), old = Path.Combine(Own, "mods", opened.Id + ".old~");
            var before = Mods.FirstOrDefault(m => m.Id == opened.Id);
            if (before != null) NoneRunsIn(before);
            Directory.CreateDirectory(Path.GetDirectoryName(folder));
            Delete(old);
            if (Directory.Exists(folder)) Directory.Move(folder, old);
            Directory.Move(opened.Folder, folder);
            var mod = ReadMod(folder);
            int at = before == null ? Mods.Count : Mods.IndexOf(before);
            if (before != null) Mods.RemoveAt(at);
            Mods.Insert(at, mod);
            Settle();
            var enabled = Mods.Where(m => m.Enabled).ToList();
            if (before != null && before.Enabled && mod.Info.For == null) {
                enabled.Add(mod);
                // a new version that does not fit any more is installed, but not enabled; nor is what stands on it
                if (Check(enabled).Count > 0) enabled = enabled.Except(With(mod, enabled)).ToList();
            }
            try { Change(loaderWanted, enabled); }
            catch (ModError) {   // back to the version that was there, enabled as it was
                Delete(folder);
                if (Directory.Exists(old)) Directory.Move(old, folder);
                Load();
                if (!unfinished) Change(loaderWanted, Mods.Where(m => m.Enabled || (before != null && before.Enabled && m.Id == before.Id)).ToList());
                throw;
            }
            Delete(old);
            return mod;
        }

        /// <summary>Removes a mod, and the separate configurators that belong to it: without the mod nobody would see them.</summary>
        public void Remove(Mod mod) {
            Ready();
            var removed = new List<Mod> { mod };
            if (mod.Info.For == null) removed.AddRange(ConfiguratorsFor(mod));
            foreach (var one in removed) NoneRunsIn(one);
            var gone = With(mod);
            Mods.RemoveAll(removed.Contains);
            Change(loaderWanted, Mods.Where(m => m.Enabled && !gone.Contains(m)).ToList());
            foreach (var one in removed) Delete(one.Folder);
        }

        /// <summary>Gives a mod another place among the listed ones. What a module needs is started before it and moves along with it. Returns
        /// the mods that kept this one above them for that reason.</summary>
        public List<Mod> Move(Mod mod, int to) {
            var listed = Listed;
            int from = listed.IndexOf(mod);
            if (from < 0 || to < 0 || to >= listed.Count || to == from) return new List<Mod>();
            Ready();
            var before = Mods.ToList();
            listed.Remove(mod);
            listed.Insert(to, mod);
            var above = listed.Take(to).Where(m => m.Modules.Count > 0 && mod.Modules.Count > 0 && m.Info.Requires.Any(r => r.Id == mod.Id)).ToList();
            to = Mods.IndexOf(Listed[to]);   // what is not listed does not count
            Mods.Remove(mod);
            Mods.Insert(to, mod);
            Settle();
            if (unfinished) { Change(loaderWanted, Mods.Where(m => m.Enabled).ToList()); return above; }
            try { TellOrder(loaderWanted); Save(); }   // no file of a mod changes, however large they are
            catch (Exception e) {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                Mods.Clear();
                Mods.AddRange(before);
                throw new ModError("change.undone", "reason", e.Message);   // whatever was written is put right by the next Plan
            }
            WriteList();
            return above;
        }

        // A module that needs another one is started after it, wherever the player has put the two.
        void Settle() {
            var settled = new List<Mod>();
            var seen = new HashSet<Mod>();
            Action<Mod> put = null;
            put = mod => {
                if (!seen.Add(mod)) return;   // also of two that need each other
                if (mod.Modules.Count > 0) foreach (var need in mod.Info.Requires) {
                    var first = Mods.FirstOrDefault(m => m.Id == need.Id && m.Info.For == null && m.Modules.Count > 0);
                    if (first != null) put(first);
                }
                settled.Add(mod);
            };
            foreach (var mod in Mods) put(mod);
            Mods.Clear();
            Mods.AddRange(settled);
        }

        // ---- the order, as the game reads it ----

        string ConfigFile { get { return In(@"flame\config.toml"); } }
        string OrderFile { get { return In(@"flame\modules\order.txt"); } }
        string Order() {
            var ids = Mods.Where(m => m.Enabled).SelectMany(m => m.Modules).Where(m => m.Id != null).Select(m => m.Id).ToList();
            return ids.Count == 0 ? "" : "# Written by the Flame Mod Manager: the order in which the modules are started.\r\n" + string.Join("\r\n", ids) + "\r\n";
        }
        List<string> Packs() { return Mods.Where(m => m.Enabled && m.Resources.Count > 0).Select(m => m.Id).ToList(); }

        void TellOrder(bool loader) {
            Config.SetPacks(ConfigFile, loader ? Packs() : new List<string>(), knownPacks);
            knownPacks = Mods.Where(m => m.Resources.Count > 0).Select(m => m.Id).ToList();
            string order = loader ? Order() : "";
            if (order == (File.Exists(OrderFile) ? File.ReadAllText(OrderFile) : "")) return;
            if (order == "") { Step(); File.Delete(OrderFile); RemoveEmpty(Path.GetDirectoryName(OrderFile)); return; }
            File.WriteAllText(OrderFile + ".new~", order);
            Replace(OrderFile + ".new~", OrderFile);
        }

        /// <summary>The settings of Flame list the resource packs, too, and the player can change them there. What was done there counts: the
        /// order, and a pack that was switched off.</summary>
        public void FollowFlame() {
            var named = !loaderWanted || unfinished ? null : Config.Packs(ConfigFile);
            if (named == null) return;
            Func<Mod, int> at = m => named.FindIndex(p => p.Equals(m.Id, StringComparison.OrdinalIgnoreCase));
            var packs = Mods.Where(m => m.Enabled && m.Resources.Count > 0).ToList();
            foreach (var off in packs.Where(m => at(m) < 0 && m.Modules.Count == 0 && m.GameFiles.Count == 0)) { off.Enabled = false; followed = true; }
            packs.RemoveAll(m => at(m) < 0);
            var sorted = packs.OrderBy(at).ToList();
            if (sorted.SequenceEqual(packs)) return;
            var places = packs.Select(m => Mods.IndexOf(m)).ToList();
            for (int i = 0; i < places.Count; ++i) Mods[places[i]] = sorted[i];
            Settle();
            followed = true;
        }
        bool followed;   // the files of the game are still those from before

        // The game would not take the mods in the order of the list, or not all of them.
        bool OutOfStep {
            get {
                if (followed || Order() != (File.Exists(OrderFile) ? File.ReadAllText(OrderFile) : "")) return true;
                var packs = Packs();
                var named = Config.Packs(ConfigFile) ?? new List<string>();
                return !named.Where(p => knownPacks.Contains(p, StringComparer.OrdinalIgnoreCase)).SequenceEqual(packs, StringComparer.OrdinalIgnoreCase);
            }
        }

        // ---- starting ----

        /// <summary>Starts the game with the saved settings, past Flame's own window and past this program, or says why the loader would
        /// refuse to. The options are those the game was started with when it opened this program.</summary>
        public Process Start(string options = "") {
            return Launch((options + (loaderWanted ? " -skip-launcher" : "")).Trim());   // whatever else is there may not know that
        }

        string ProgramFile { get { return Path.Combine(Own, "program.txt"); } }
        /// <summary>From now on a plain start of the game opens the manager at this path. An older manager leaves the place to a newer one that
        /// is still there. Without the file Flame's own launcher opens, so a failure here is no failure of anything else.</summary>
        public void TellWhereWeAre(string program) {
            if (!loaderWanted) return;
            try {
                string known = File.Exists(ProgramFile) ? File.ReadAllText(ProgramFile).Trim() : "";
                if (known == program || (PackageVersion != "" && Manifest.CompareVersions(loaderVersion, PackageVersion) > 0 && File.Exists(known))) return;
                File.WriteAllText(ProgramFile, program + "\r\n", new UTF8Encoding(false));
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>Opens Flame's own settings, for the window, the resolution and everything else that is not a mod's. The resource packs
        /// are not shown there then, and saving leaves them as they are: a Flame that does not know -mod-manager shows them.</summary>
        public Process ConfigureFlame() {
            if (!loaderWanted) throw new ModError("loader.missing");
            return Launch("-settings -mod-manager");
        }

        Process Launch(string arguments) {
            if (Running) throw new ModError("game.running");
            if (loaderWanted) {
                if (Status == LoaderStatus.Damaged) throw new ModError("loader.damaged");
                var problems = Check(Mods.Where(m => m.Enabled).ToList());
                if (problems.Count > 0) throw new ModError("start.problems", "problems", string.Join(Environment.NewLine + Environment.NewLine, problems.Select(p => p.Message)));
            }
            return Process.Start(new ProcessStartInfo(In(Executable), arguments) { WorkingDirectory = Folder, UseShellExecute = true });
        }

        void Ready() {
            if (Running) throw new ModError("game.running");
            try {
                Directory.CreateDirectory(Own);
                string probe = Path.Combine(Own, "probe.tmp"), beside = In("flame-manager-probe.tmp");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                File.WriteAllText(beside, "");
                File.Delete(beside);
            } catch (UnauthorizedAccessException) { throw new ModError("game.no_access", "folder", Folder); }
        }

        void Change(bool loader, ICollection<Mod> enabled, bool renew = false) {
            bool loaderBefore = loaderWanted;
            var before = Mods.Where(m => m.Enabled).ToList();
            renew |= loader && task == "loader";   // the loader's files are in between: they are finished along with it
            try { Apply(loader, enabled, renew); }
            catch (Exception e) {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                // the loader that was there cannot be put back if it is not the one we bring: then the change is finished later
                if (loaderBefore && (renew || (!loader && !IsOurs(PackageFiles())))) {
                    if (!unfinished) task = "";
                    throw new ModError(unfinished ? "change.half_done" : "change.undone", "reason", e.Message);
                }
                task = "";
                try { Apply(loaderBefore, before, loaderBefore && !loader); }
                catch (IOException) { throw new ModError("change.half_done", "reason", e.Message); }
                catch (UnauthorizedAccessException) { throw new ModError("change.half_done", "reason", e.Message); }
                throw new ModError("change.undone", "reason", e.Message);
            }
        }

        // Makes the game's folder hold exactly the loader (or not) and the files of the enabled mods. The loader's own files are
        // written only with renew; otherwise they stay as they are.
        void Apply(bool loader, ICollection<Mod> enabled, bool renew) {
            var wanted = loader && renew ? PackageFiles() : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var byHand = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // the loader's files the player has put there; they stay
            if (loader && renew && ByHand(wanted)) byHand.UnionWith(wanted.Keys.Where(path => File.Exists(In(path))));
            if (loader) foreach (var mod in Mods.Where(enabled.Contains)) {
                foreach (var module in mod.Modules) wanted[@"flame\modules\" + module.Name] = Path.Combine(mod.Folder, "modules", module.Name);
                foreach (string file in mod.Resources) wanted[@"flame\resources\" + mod.Id + "\\" + file] = Path.Combine(mod.Folder, "resources", file);
                foreach (string file in mod.GameFiles) wanted[file] = Path.Combine(mod.Folder, "game", file);
            }
            Func<Written, bool> stays = w => wanted.ContainsKey(w.Path) || (loader && !renew && IsLoaders(w.Path));
            var hashes = wanted.ToDictionary(f => f.Key, f => HashOf(f.Value), StringComparer.OrdinalIgnoreCase);

            // 0. the settings of the mods; a change that fails leaves them there
            if (loader) foreach (var mod in Mods.Where(m => enabled.Contains(m) && m.Settings.Count > 0)) PutSettings(mod);
            // 1. the originals of files that are about to be replaced
            var added = new List<Written>();
            foreach (string path in wanted.Keys) {
                if (Find(path) != null) continue;
                var w = new Written { Path = path, Hash = hashes[path], Original = File.Exists(In(path)) };
                string original = In(path);
                if (w.Original && path.Equals("PATCH.dll", StringComparison.OrdinalIgnoreCase) && HashOf(original) == w.Hash) {
                    // the loader was installed by hand: its readme has the player keep the game's own file under this name
                    original = In("PATCH.dll.original");
                    if (!File.Exists(original)) { w.Original = false; w.Unknown = true; }
                }
                else if (byHand.Contains(path)) w.Original = false;   // part of the loader, not of the game
                if (w.Original) Put(original, Backup(path));
                added.Add(w);
            }
            // 2. from here on every file that may be ours is known
            written.AddRange(added);
            foreach (var mod in Mods) mod.Enabled = enabled.Contains(mod) && mod.Info.For == null;
            loaderWanted = loader;
            if (loader && renew) { loaderVersion = PackageVersion; task = "loader"; }
            unfinished = true;
            Save();
            // 3. the files
            foreach (string path in wanted.Keys) {
                var w = Find(path);
                string now = HashOf(In(path));
                if (now != hashes[path] && !byHand.Contains(path)) {
                    if (now != null && now != w.Hash && now != HashOf(Backup(path))) KeepChanged(path);
                    Put(wanted[path], In(path));
                }
                w.Hash = hashes[path];
            }
            foreach (var w in written.Where(w => !stays(w) && !w.Unknown).ToList()) {
                string now = HashOf(In(w.Path)), kept = Backup(w.Path);
                if (now != null && now != w.Hash && now != HashOf(kept)) KeepChanged(w.Path);
                if (w.Original && File.Exists(kept)) {
                    if (now != HashOf(kept)) Put(kept, In(w.Path));   // else it was never replaced, or is back already
                }
                else if (File.Exists(In(w.Path))) { Step(); File.Delete(In(w.Path)); }
                RemoveEmpty(Path.GetDirectoryName(In(w.Path)));
            }
            TellOrder(loader);
            followed = false;
            // 4. done: what is no longer ours is forgotten, and then its backup
            var over = written.Where(w => !stays(w)).ToList();
            written.RemoveAll(w => over.Contains(w));
            unfinished = false;
            if (task == "loader") task = "";   // "remove" goes on until the last file of the manager is gone
            Save();
            WriteList();
            foreach (var w in over) if (File.Exists(Backup(w.Path))) { File.Delete(Backup(w.Path)); RemoveEmpty(Path.GetDirectoryName(Backup(w.Path))); }
        }
        List<string> knownPacks = new List<string>();   // names in alt-resources that are the manager's to change

        Dictionary<string, string> PackageFiles() {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(package)) foreach (string file in Below(package)) files.Add(file, Path.Combine(package, file));
            return files;
        }

        // ---- the state ----

        void Load() {
            Mods.Clear();
            written.Clear();
            loaderWanted = unfinished = followed = false;
            loaderVersion = task = "";
            knownPacks.Clear();
            var replaced = Recover();
            var enabled = new List<string>();
            var order = new List<string>();
            if (File.Exists(StateFile)) {
                try {
                    var o = (IDictionary<string, object>) new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(StateFile));
                    if ((int) o["format"] != 1) throw new ModError("state.newer", "file", StateFile);
                    loaderWanted = (bool) o["loader"];
                    unfinished = (bool) o["unfinished"];
                    loaderVersion = (string) o["loader_version"];
                    object what;
                    if (o.TryGetValue("task", out what)) task = (string) what;   // the first builds of 0.3.0 did not write it
                    knownPacks = ((object[]) o["packs"]).Cast<string>().ToList();
                    foreach (IDictionary<string, object> m in (object[]) o["mods"]) {
                        order.Add((string) m["id"]);
                        if ((bool) m["enabled"]) enabled.Add((string) m["id"]);
                    }
                    foreach (IDictionary<string, object> f in (object[]) o["files"])
                        written.Add(new Written { Path = Inside((string) f["path"]), Hash = (string) f["sha256"], Original = (bool) f["original"], Unknown = (bool) f["unknown"] });
                } catch (Exception e) {
                    if (e is ArgumentException || e is InvalidCastException || e is KeyNotFoundException || e is InvalidOperationException || e is NullReferenceException)
                        throw new ModError("state.unreadable", "file", StateFile);
                    throw;
                }
            }
            string mods = Path.Combine(Own, "mods");
            if (!Directory.Exists(mods)) return;
            foreach (string folder in Directory.GetDirectories(mods).OrderBy(f => { int at = order.IndexOf(Path.GetFileName(f)); return at < 0 ? int.MaxValue : at; })) {
                Mod mod;
                try { mod = ReadMod(folder); } catch (ModError) { continue; } catch (IOException) { continue; }   // not one of ours
                if (!mod.Id.Equals(Path.GetFileName(folder), StringComparison.OrdinalIgnoreCase)) continue;
                mod.Enabled = enabled.Contains(mod.Id) && mod.Info.For == null;
                Mods.Add(mod);
            }
            Settle();
            FollowFlame();
            if (replaced.Count == 0) return;
            unfinished = true;   // the game may still hold the files of the old version
            Save();
            foreach (string old in replaced) Delete(old);
        }

        // the state is a file anybody can edit: it must not lead out of the game's folder
        string Inside(string path) {
            if (Path.IsPathRooted(path) || path.Split('\\', '/').Contains("..")) throw new ArgumentException();
            return path;
        }

        // An update of a mod that was cut off leaves its old version behind. Without the new one it takes its place again;
        // otherwise it is returned, to be deleted.
        List<string> Recover() {
            var replaced = new List<string>();
            string mods = Path.Combine(Own, "mods");
            if (!Directory.Exists(mods)) return replaced;
            foreach (string old in Directory.GetDirectories(mods, "*.old~")) {
                string folder = old.Substring(0, old.Length - ".old~".Length);
                if (!Directory.Exists(folder)) Directory.Move(old, folder);
                else replaced.Add(old);
            }
            return replaced;
        }

        void Save() {
            var state = new Dictionary<string, object> {
                { "format", 1 }, { "loader", loaderWanted }, { "loader_version", loaderVersion }, { "unfinished", unfinished }, { "task", task }, { "packs", knownPacks },
                { "mods", Mods.Select(m => new Dictionary<string, object> { { "id", m.Id }, { "enabled", m.Enabled } }).ToArray() },
                { "files", written.Select(w => new Dictionary<string, object> { { "path", w.Path }, { "sha256", w.Hash }, { "original", w.Original }, { "unknown", w.Unknown } }).ToArray() }
            };
            Directory.CreateDirectory(Own);
            string next = StateFile + ".new";
            File.WriteAllText(next, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(state));
            Replace(next, StateFile);
        }

        string ListFile { get { return Path.Combine(Own, "installed.toml"); } }
        // Only names and versions for the list in the game, which knows by itself what it has loaded: a failure here is no failure of the change.
        void WriteList() {
            var text = new StringBuilder("# Written by the Flame Mod Manager for the list of mods in the game. Changing it changes nothing else.\r\n");
            foreach (var mod in Listed) {
                text.Append("\r\n[[mod]]\r\nid = " + Quoted(mod.Id) + "\r\nname = " + Quoted(mod.Name) + "\r\nversion = " + Quoted(mod.Info.Version == Archive.NoVersion ? "" : mod.Info.Version));
                text.Append("\r\nenabled = " + (mod.Enabled ? "true" : "false") + "\r\nresources = " + (mod.Resources.Count > 0 ? "true" : "false"));
                text.Append("\r\nmodules = [" + string.Join(", ", mod.Modules.Where(m => m.Id != null).Select(m => Quoted(m.Id))) + "]\r\n");
            }
            try { File.WriteAllText(ListFile, text.ToString(), new UTF8Encoding(false)); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        static string Quoted(string text) {
            var quoted = new StringBuilder("\"");
            foreach (char c in text) {
                if (c == '"' || c == '\\') quoted.Append('\\').Append(c);
                else if (c < ' ' || c == 127 || char.IsSurrogate(c)) quoted.Append(' ');
                else quoted.Append(c);
            }
            return quoted.Append('"').ToString();
        }

        static Mod ReadMod(string folder) {
            string file = Path.Combine(folder, "mod.json");
            if (!File.Exists(file)) throw new ModError("archive.nothing_known");
            var info = Manifest.Parse(File.ReadAllText(file));
            info.Complete(folder);
            return new Mod {
                Info = info, Readme = info.FindReadme(folder), Folder = folder, Modules = Archive.Modules(folder).Select(ModuleFile.Read).ToList(),
                Resources = Below(Path.Combine(folder, "resources")), GameFiles = Below(Path.Combine(folder, "game")),
                Settings = Below(Path.Combine(folder, "settings"))
            };
        }

        // ---- files ----

        /// <summary>Called before every change of a file. The tests cut the work off here.</summary>
        [ThreadStatic] public static Action CutHere;
        static void Step() { if (CutHere != null) CutHere(); }

        static List<string> Below(string folder) {
            if (!Directory.Exists(folder)) return new List<string>();
            return Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => f.Substring(folder.Length + 1)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static string HashOf(string file) {
            if (!File.Exists(file)) return null;
            using (var sha = SHA256.Create()) using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return string.Concat(sha.ComputeHash(stream).Select(b => b.ToString("x2")));
        }
        // the file is there whole or not at all, never in part
        static void Put(string from, string to) {
            Step();
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            string next = to + ".new~";
            try {
                File.Copy(from, next, true);
                File.SetAttributes(next, FileAttributes.Normal);
                Replace(next, to);
            } catch (Exception e) {
                if ((e is IOException || e is UnauthorizedAccessException) && File.Exists(next)) File.Delete(next);
                throw;
            }
        }
        static void Replace(string next, string to) {
            Step();
            if (File.Exists(to)) {
                File.SetAttributes(to, FileAttributes.Normal);
                File.Replace(next, to, null, true);
            } else File.Move(next, to);
        }
        void Keep(string path) { if (File.Exists(In(path)) && !File.Exists(Backup(path))) Put(In(path), Backup(path)); }
        void KeepChanged(string path) { Put(In(path), Path.Combine(Own, "kept", DateTime.Now.ToString("yyyyMMdd-HHmmss"), path)); }

        static void Delete(string folder) {
            if (!Directory.Exists(folder)) return;
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(folder, true);
        }
        void RemoveEmpty(string folder) {
            while (folder.Length > Folder.Length && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) {
                Directory.Delete(folder);
                folder = Path.GetDirectoryName(folder);
            }
        }
    }

    public class Problem {
        public readonly string Message;
        public readonly List<Mod> Mods;
        public Requirement Need;
        public Problem(string message, params Mod[] mods) { Message = message; Mods = mods.Distinct().ToList(); }
    }

    public enum Level { Unchecked, Fine, Warning, Blocked }

    public class Compatibility {
        public List<Problem> Problems = new List<Problem>();   // of the enabled mods
        public List<Mod> Unusable = new List<Mod>();           // disabled mods that cannot be enabled as things are
        public List<string> Errors = new List<string>(), Warnings = new List<string>(), Notes = new List<string>();
        public Level Level { get { return Errors.Count > 0 ? Level.Blocked : Warnings.Count > 0 ? Level.Warning : Level.Fine; } }
    }

    public class Choice {
        public List<Mod> Also = new List<Mod>(), Instead = new List<Mod>(), Result = new List<Mod>();
        public List<Problem> Blocked = new List<Problem>(), Reasons = new List<Problem>();
    }

    /// <summary>The one line of Flame's flame\config.toml that belongs to the resource packs. Everything else stays byte for byte.</summary>
    public static class Config {
        static readonly Encoding Bytes = Encoding.GetEncoding(28591);   // one character for each byte

        /// <summary>The packs named there, in their order. Null: there is no such line, or no file.</summary>
        public static List<string> Packs(string file) {
            if (!File.Exists(file)) return null;
            int from;
            string body;
            var line = Find(File.ReadAllText(file, Bytes), out from, out body);
            return line == null || !line.Success ? null : Named(line);
        }

        // The line in the table [flame], which begins at from. Null: there is no such table.
        static Match Find(string text, out int from, out string body) {
            var table = Regex.Match(text, @"(?m)^[ \t]*\[flame\][^\n]*(\n|\z)");
            from = table.Index + table.Length;
            body = "";
            if (!table.Success) return null;
            var next = Regex.Match(text.Substring(from), @"(?m)^[ \t]*\[");
            body = text.Substring(from, next.Success ? next.Index : text.Length - from);
            return Regex.Match(body, "(?m)^[ \\t]*alt-resources[ \\t]*=[ \\t]*(?:\"([^\"\\n]*)\"|'([^'\\n]*)')[^\\r\\n]*");
        }
        static List<string> Named(Match line) { return (line.Groups[1].Value + line.Groups[2].Value).Split(';').Where(p => p != "").ToList(); }

        public static void SetPacks(string file, List<string> packs, List<string> ours) {
            if (packs.Count == 0 && ours.Count == 0) return;
            if (!File.Exists(file)) {
                if (packs.Count == 0) return;   // Flame writes the file at its first start
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, "[flame]\r\n" + Line(packs) + "\r\n", Bytes);
                return;
            }
            string text = File.ReadAllText(file, Bytes);
            string end = text.Contains("\r\n") ? "\r\n" : "\n";
            int from;
            string body;
            var line = Find(text, out from, out body);
            if (line == null) {
                if (packs.Count == 0) return;
                text += (text.Length > 0 && !text.EndsWith("\n") ? end : "") + "[flame]" + end + Line(packs) + end;
            } else {
                int length = body.Length;
                var theirs = !line.Success ? new List<string>() : Named(line)
                    .Where(p => !packs.Contains(p, StringComparer.OrdinalIgnoreCase) && !ours.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList();
                string changed = Line(packs.Concat(theirs).ToList());
                if (line.Success) body = body.Substring(0, line.Index) + changed + body.Substring(line.Index + line.Length);
                else if (packs.Count > 0) body = changed + end + body;
                text = text.Substring(0, from) + (text[from - 1] == '\n' ? "" : end) + body + text.Substring(from + length);
            }
            if (text == File.ReadAllText(file, Bytes)) return;
            File.WriteAllText(file + ".new~", text, Bytes);
            File.Replace(file + ".new~", file, null, true);
        }
        /// <summary>The file SetPacks made for a game that was never started since.</summary>
        public static void RemoveIfOnlyOurs(string file) {
            if (File.Exists(file) && File.ReadAllText(file, Bytes).Trim() == "[flame]\r\n" + Line(new List<string>())) File.Delete(file);
        }
        static string Line(List<string> packs) { return "alt-resources = \"" + string.Join(";", packs) + "\""; }
    }
}
