// Tests the Mod Manager without its window, on a made-up game folder: manager\Build-Manager.ps1 -Test -Fixtures <folder>.
//
// The fixtures are real files: loader\ is an unpacked loader, modules\ holds module DLLs built for it (alpha, beta, gamma,
// match_log, my_mod, recorder) and some it has to refuse. gamma and beta replace the same function of the game.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace FlameModManager {

    static class ManagerTest {
        class Cut : Exception { }

        [ThreadStatic] static string work;   // every test has a folder of its own: they run at the same time
        static string fixtures, loader, sources;
        static int checks, failed;

        static void Check(string what, bool ok, object seen = null) {
            Interlocked.Increment(ref checks);
            if (ok) return;
            Interlocked.Increment(ref failed);
            Console.WriteLine("FAILED  " + what + (seen == null ? "" : "\n        " + seen));
        }
        static void Refused(string what, string key, Action action) {
            try { action(); Check(what, false, "nothing was refused"); }
            catch (ModError e) { Check(what, e.Key == key, e.Key + ": " + e.Message); }
        }

        // ---- material ----

        [ThreadStatic] static int number;
        static string NewGame(bool otherFlame = false) {
            string folder = Path.Combine(work, "game " + ++number);
            Write(folder, Game.Executable, "the game");
            Write(folder, "PATCH.dll", "the game's own PATCH.dll");
            Write(folder, @"Data\editor\maps\Test.kwd", "a map of the game");
            Write(folder, @"Data\Save\mine.SAV", "a saved game");
            if (!otherFlame) return folder;
            Write(folder, @"flame\Flame.dll", "another Flame");
            Write(folder, @"flame\config.toml", "[flame]\nalt-resources = \"Theirs;Old\"\nwindowed = true\n\n[theirs]\nlevel = 3\n");
            return folder;
        }
        static void Write(string folder, string file, string text) {
            file = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, text);
        }
        static byte[] Module(string name) { return File.ReadAllBytes(Path.Combine(fixtures, "modules", name + ".dll")); }
        static string Json(string id, string more = "", string version = "1.0") {
            return "{\"format\": 1, \"id\": \"" + id + "\", \"name\": \"" + id.ToUpperInvariant() + "\", \"version\": \"" + version + "\"" + more + "}";
        }
        // name, content, name, content ...: content is a text or bytes
        static string Zip(string name, params object[] files) {
            string file = Path.Combine(work, "archives", name + ".zip");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.Delete(file);
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Create)) for (int i = 0; i < files.Length; i += 2) {
                byte[] data = files[i + 1] as byte[] ?? Encoding.UTF8.GetBytes((string) files[i + 1]);
                using (var to = zip.CreateEntry((string) files[i]).Open()) to.Write(data, 0, data.Length);
            }
            return file;
        }
        static string ModuleZip(string id, string dll, string more = "", string version = "1.0") { return Zip(id, "mod.json", Json(id, more, version), "modules/" + dll + ".dll", Module(dll)); }
        static Dictionary<string, string> Snapshot(string folder, bool withManager = true) {
            return Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => f.Substring(folder.Length + 1))
                .Where(f => withManager || !f.StartsWith(@"flame\manager")).ToDictionary(f => f, f => Game.HashOf(Path.Combine(folder, f)));
        }
        static string Difference(Dictionary<string, string> a, Dictionary<string, string> b) {
            return string.Join(", ", a.Keys.Union(b.Keys).Where(k => !a.ContainsKey(k) || !b.ContainsKey(k) || a[k] != b[k]).OrderBy(k => k));
        }
        static void Same(string what, Dictionary<string, string> a, Dictionary<string, string> b) { Check(what, Difference(a, b) == "", Difference(a, b)); }
        static Mod Add(Game game, string archive) { return game.Install(game.Open(archive)); }
        static Mod AddEnabled(Game game, string archive) {
            var mod = Add(game, archive);
            var choice = game.Enabling(mod);
            Check(mod.Id + " can be enabled", choice.Blocked.Count == 0 && choice.Instead.Count == 0, string.Join("; ", choice.Blocked.Concat(choice.Reasons).Select(p => p.Message)));
            if (choice.Blocked.Count == 0) game.SetEnabled(choice.Result);
            return game.Mods.First(m => m.Id == mod.Id);
        }
        static string Packs(string folder) {
            string file = Path.Combine(folder, @"flame\config.toml");
            return File.Exists(file) ? File.ReadAllLines(file).First(l => l.StartsWith("alt-resources")).Split('"')[1] : null;
        }

        // Does what the program does when a game is opened and the player agrees to everything.
        static void Arrange(Game game) {
            for (int step = 0; step < 3; ++step) {
                var plan = game.Plan();
                if (plan.Step == LoaderStep.None || plan.Step == LoaderStep.Newer) return;
                if (plan.Step == LoaderStep.FinishRemoval) { game.RemoveEverything(); return; }
                game.CarryOut(plan);
            }
        }
        // a loader of another version, with or without a build of its own, which no module fits
        static string Loader(string name, string version, bool otherBuild) {
            string folder = Path.Combine(work, name);
            CopyFolder(loader, folder);
            Write(folder, @"flame\modloader\VERSION.txt", version);
            if (!otherBuild) return folder;
            string dll = Path.Combine(folder, @"flame\Flame.dll");
            var bytes = Encoding.GetEncoding(28591);
            string revision = LoaderBuild.Read(dll).Revision;
            File.WriteAllText(dll, File.ReadAllText(dll, bytes).Replace(revision, (revision[0] == 'a' ? 'b' : 'a') + revision.Substring(1)), bytes);
            return folder;
        }

        // ---- tests ----

        static void LoaderByItself() {
            string folder = NewGame();
            var before = Snapshot(folder);
            var game = new Game(folder, loader);
            Check("by itself: a clean game needs no question", game.Plan().Step == LoaderStep.Automatic);
            Same("by itself: looking changes nothing", before, Snapshot(folder));
            Arrange(game);
            Check("by itself: the loader is installed", game.Status == LoaderStatus.Installed && game.LoaderVersion == game.PackageVersion);
            var installed = Snapshot(folder);
            game = new Game(folder, loader);
            Check("by itself: the right loader needs nothing", game.Plan().Step == LoaderStep.None);
            Arrange(game);
            Same("by itself: the right loader is left as it is", installed, Snapshot(folder));

            File.Delete(Path.Combine(folder, @"flame\Flame.dll"));
            File.WriteAllText(Path.Combine(folder, "PATCH.dll"), "the game's own PATCH.dll");
            Check("by itself: a missing and an original file are no question", game.Plan().Step == LoaderStep.Automatic);
            Arrange(game);
            Same("by itself: it is whole again", installed, Snapshot(folder));
            File.WriteAllText(Path.Combine(folder, "PATCH.dll"), "somebody's own");
            var plan = game.Plan();
            Check("by itself: a file of somebody else is a question", plan.Step == LoaderStep.Repair && plan.Changed.Single() == "PATCH.dll");
            game.CarryOut(plan);
            Check("by itself: that file is kept", game.Status == LoaderStatus.Installed && Directory.GetFiles(Path.Combine(folder, @"flame\manager\kept"), "PATCH.dll", SearchOption.AllDirectories).Length == 1);

            string none = Path.Combine(work, "no loader");
            Directory.CreateDirectory(none);
            Check("by itself: without a bundled loader an installed one stays", new Game(folder, none).Plan().Step == LoaderStep.None);
            folder = NewGame();
            before = Snapshot(folder);
            game = new Game(folder, none);
            Refused("by itself: without a bundled loader it says so", "loader.package_missing", () => Arrange(game));
            Check("by itself: and changes no file", Difference(before, Snapshot(folder)) == "");
        }

        static void InstalledByHand() {
            string folder = NewGame();
            File.Move(Path.Combine(folder, "PATCH.dll"), Path.Combine(folder, "PATCH.dll.original"));
            var original = Snapshot(folder);
            CopyFolder(loader, folder);
            Write(folder, @"flame\text\en.toml", "changed by the player");
            Write(folder, @"flame\config.toml", "[flame]\nalt-resources = 'mine'\n");
            Directory.CreateDirectory(Path.Combine(folder, @"flame\modules"));
            File.WriteAllBytes(Path.Combine(folder, @"flame\modules\alpha.dll"), Module("alpha"));
            var before = Snapshot(folder);
            var game = new Game(folder, loader);
            Check("by hand: our loader is no other Flame", !game.OtherFlame && game.LoaderVersion == game.PackageVersion && game.Plan().Step == LoaderStep.Automatic);
            Arrange(game);
            Check("by hand: it counts as installed", game.Status == LoaderStatus.Installed && game.Plan().Step == LoaderStep.None, game.Status);
            Same("by hand: no file of it was changed", before, Snapshot(folder, false));
            AddEnabled(game, ModuleZip("beta", "beta"));
            game.RemoveEverything();
            Check("by hand: the original is back", File.ReadAllText(Path.Combine(folder, "PATCH.dll")) == "the game's own PATCH.dll");
            var left = Snapshot(folder).Keys.Except(original.Keys).OrderBy(k => k).ToList();
            Check("by hand: the player's own files stay, the loader does not", left.Count == 4 && left.Contains("PATCH.dll") && left.Contains(@"flame\config.toml")
                && left.Contains(@"flame\modules\alpha.dll") && left.Any(k => k.StartsWith(@"flame\manager\kept\") && k.EndsWith("en.toml")), string.Join(", ", left));

            // another version, by hand
            string old = Loader("old", "0.0.1", true), next = Loader("next", "9.9.9", true);
            foreach (string there in new[] { old, next }) {
                folder = NewGame();
                CopyFolder(there, folder);
                Directory.CreateDirectory(Path.Combine(folder, @"flame\modules"));
                File.WriteAllBytes(Path.Combine(folder, @"flame\modules\stale.dll"), Module("stale_revision"));
                before = Snapshot(folder);
                game = new Game(folder, loader);
                var plan = game.Plan();
                Check("by hand: another version is recognised", game.OtherFlame && plan.From == (there == old ? "0.0.1" : "9.9.9") && plan.Step == (there == old ? LoaderStep.Update : LoaderStep.Newer), plan.Step);
                if (there == old) Check("by hand: a file that will not fit is named", plan.UnfitByHand.SequenceEqual(new[] { "stale.dll" }));
                Same("by hand: nothing is changed without the player", before, Snapshot(folder));
            }
        }

        static void LoaderUpdate() {
            string next = Loader("next", "9.9.9", true), same = Loader("same", "9.9.8", false);
            string folder = NewGame();
            var before = Snapshot(folder);
            var game = new Game(folder, loader);
            Arrange(game);
            AddEnabled(game, ModuleZip("alpha", "alpha"));
            AddEnabled(game, Zip("needy", "mod.json", Json("needy", ", \"requires\": [\"alpha\"]"), "resources/Data/n.png", "n"));
            AddEnabled(game, Zip("pack", "mod.json", Json("pack"), "resources/Data/a.png", "x"));
            Check("update: mods that fit are no obstacle", new Game(folder, same).Plan().Step == LoaderStep.Update && new Game(folder, same).Plan().Unfit.Count == 0);

            var state = Snapshot(folder);
            var newer = new Game(folder, next);
            var plan = newer.Plan();
            Check("update: what will not fit is said before", plan.Step == LoaderStep.Update && plan.From == game.PackageVersion && plan.Unfit.Select(m => m.Id).OrderBy(i => i).SequenceEqual(new[] { "alpha", "needy" }),
                string.Join(",", plan.Unfit.Select(m => m.Id)));
            Same("update: looking changes nothing", state, Snapshot(folder));

            // not wanted: the mods go on with the loader that is there
            string dll = Path.Combine(folder, @"flame\Flame.dll"), ours = Game.HashOf(dll);
            newer.SetEnabled(newer.Mods.Where(m => m.Id != "pack").ToList());
            AddEnabled(newer, ModuleZip("beta", "beta"));
            newer.Move(newer.Mods[0], 1);
            newer.Remove(newer.Mods.First(m => m.Id == "beta"));
            Check("update: declined, no change of a mod brings the new loader", Game.HashOf(dll) == ours && newer.LoaderVersion == game.PackageVersion && newer.Status == LoaderStatus.OtherVersion, newer.Status);
            Check("update: declined, the mods still fit", newer.Check(newer.Mods.Where(m => m.Enabled).ToList()).Count == 0 && newer.Mods.Count(m => m.Enabled) == 2);
            File.Delete(Path.Combine(folder, @"flame\modules\alpha.dll"));
            plan = newer.Plan();
            Check("update: a mod's missing file is put back without an update", plan.Step == LoaderStep.Automatic && plan.KeepLoader);
            newer.CarryOut(plan);
            Check("update: and then it is offered again", Game.HashOf(dll) == ours && File.Exists(Path.Combine(folder, @"flame\modules\alpha.dll")) && newer.Plan().Step == LoaderStep.Update);

            // in the middle of it a file is in use; afterwards it is finished
            using (File.Open(dll, FileMode.Open, FileAccess.Read, FileShare.Read)) Refused("update: a file in use stops it", "change.half_done", () => Arrange(newer));
            Refused("update: half done it is not started", "loader.damaged", () => newer.Start());
            newer = new Game(folder, next);
            Check("update: it goes on by itself", newer.Plan().Step == LoaderStep.Automatic && !newer.Plan().KeepLoader);
            Check("update: an older program does not go on with it", new Game(folder, loader).Plan().Step == LoaderStep.Newer);
            Arrange(newer);
            Check("update: wanted, what does not fit is disabled", newer.Status == LoaderStatus.Installed && newer.LoaderVersion == "9.9.9" && newer.Mods.All(m => !m.Enabled) && newer.Mods.Count == 3);

            var older = new Game(folder, loader);
            Check("update: a newer loader stays", older.Status == LoaderStatus.OtherVersion && older.Plan().Step == LoaderStep.Newer);
            older.SetEnabled(older.Mods.Where(m => m.Id == "pack").ToList());
            Check("update: and its mods can be managed", older.LoaderVersion == "9.9.9" && Packs(folder) == "pack" && Game.HashOf(dll) == Game.HashOf(Path.Combine(next, @"flame\Flame.dll")));

            // removing with a program that cannot put this loader back: a file in use makes it go on later
            using (File.Open(dll, FileMode.Open, FileAccess.Read, FileShare.Read)) Refused("removal: a file in use stops it", "change.half_done", () => older.RemoveEverything());
            older = new Game(folder, loader);
            Check("removal: it is finished, not undone", older.Plan().Step == LoaderStep.FinishRemoval);
            Arrange(older);
            var after = Snapshot(folder);
            after.Remove(@"flame\config.toml");   // was made for the pack; settings stay
            Same("removal: everything is as it was", before, after);
        }

        static void WholeWay() {
            string folder = NewGame();
            var before = Snapshot(folder);
            var game = new Game(folder, loader);
            Check("way: no loader at first", game.Status == LoaderStatus.Missing && !game.OtherFlame);
            game.InstallLoader();
            Check("way: the loader is installed", game.Status == LoaderStatus.Installed, game.Status);
            Check("way: PATCH.dll is the loader's", Game.HashOf(Path.Combine(folder, "PATCH.dll")) == Game.HashOf(Path.Combine(loader, "PATCH.dll")));
            AddEnabled(game, ModuleZip("alpha", "alpha"));
            AddEnabled(game, ModuleZip("beta", "beta"));
            AddEnabled(game, Zip("pack-one", "mod.json", Json("pack-one"), "resources/Data/EngineTextures/a.png", "one a", "resources/Data/EngineTextures/b.png", "one b"));
            AddEnabled(game, Zip("Pack Two", "Pack Two/Data/EngineTextures/a.png", "two a", "Pack Two/readme.txt", "hello"));
            AddEnabled(game, Zip("map", "mod.json", Json("map"), "game/Data/editor/maps/Test.kwd", "a better map", "game/Data/editor/maps/New.kwd", "a new map"));
            Check("way: both modules are in place", File.Exists(Path.Combine(folder, @"flame\modules\alpha.dll")) && File.Exists(Path.Combine(folder, @"flame\modules\beta.dll")));
            Check("way: both packs are named, in order", Packs(folder) == "pack-one;pack-two", Packs(folder));
            Check("way: the map was replaced", File.ReadAllText(Path.Combine(folder, @"Data\editor\maps\Test.kwd")) == "a better map");
            Check("way: overlapping packs are mentioned", game.Overlaps().Count == 1);
            Check("way: nothing conflicts", game.Check(game.Mods).Count == 0);
            game.Move(game.Mods.First(m => m.Id == "pack-two"), 2);
            Check("way: the order can be changed", Packs(folder) == "pack-two;pack-one", Packs(folder));

            game = new Game(folder, loader);   // the program is started again
            Check("way: everything is remembered", game.Mods.Count == 5 && game.Mods.All(m => m.Enabled) && game.Status == LoaderStatus.Installed && game.Mods[2].Id == "pack-two");
            game.SetEnabled(game.Mods.Where(m => m.Id != "alpha" && m.Id != "map").ToList());
            Check("way: a disabled module is gone from the game", !File.Exists(Path.Combine(folder, @"flame\modules\alpha.dll")));
            Check("way: the original map is back", File.ReadAllText(Path.Combine(folder, @"Data\editor\maps\Test.kwd")) == "a map of the game" && !File.Exists(Path.Combine(folder, @"Data\editor\maps\New.kwd")));
            game.Remove(game.Mods.First(m => m.Id == "pack-one"));
            Check("way: a removed pack is gone", Packs(folder) == "pack-two" && !Directory.Exists(Path.Combine(folder, @"flame\resources\pack-one")) && game.Mods.Count == 4, Packs(folder));
            Check("way: nothing is left over to say", game.RemoveEverything().Count == 0);
            Same("way: after removing everything the folder is as it was", before, Snapshot(folder));
            Check("way: no empty folder stays", !Directory.Exists(Path.Combine(folder, "flame")));
        }

        static void Conflicts() {
            string folder = NewGame();
            var game = new Game(folder, loader);
            game.InstallLoader();
            AddEnabled(game, ModuleZip("beta", "beta"));
            var gamma = Add(game, ModuleZip("gamma", "gamma"));
            var choice = game.Enabling(gamma);
            Check("conflict: two modules on one function are noticed", choice.Blocked.Count == 0 && choice.Instead.Single().Id == "beta" && choice.Reasons.Single().Message.Contains("::"),
                string.Join("; ", choice.Reasons.Select(p => p.Message)));
            game.SetEnabled(choice.Result);
            Check("conflict: one takes the place of the other", !File.Exists(Path.Combine(folder, @"flame\modules\beta.dll")) && File.Exists(Path.Combine(folder, @"flame\modules\gamma.dll")));

            var needy = Add(game, ModuleZip("needy", "alpha", ", \"requires\": [\"base\"]"));
            Check("needs: a missing mod is named", game.Enabling(needy).Blocked.Single().Message.Contains("\"base\""));
            Add(game, Zip("base", "mod.json", Json("base", "", "1.9"), "resources/Data/x.png", "x"));
            var newer = Add(game, Zip("newer", "mod.json", Json("newer", ", \"requires\": [{\"id\": \"base\", \"version\": \"1.10\"}]"), "resources/Data/n.png", "n"));
            Check("needs: an old version is not enough", game.Enabling(newer).Blocked.Count == 1);
            choice = game.Enabling(needy);
            Check("needs: what is needed comes along", choice.Blocked.Count == 0 && choice.Also.Single().Id == "base");
            game.SetEnabled(choice.Result);
            Check("needs: a needed mod takes its dependents with it", game.With(game.Mods.First(m => m.Id == "base")).Select(m => m.Id).SequenceEqual(new[] { "base", "needy" }));

            var rival = Add(game, Zip("rival", "mod.json", Json("rival", ", \"conflicts\": [\"base\"]"), "resources/Data/r.png", "r"));
            choice = game.Enabling(rival);
            Check("conflict: a declared one takes both away", choice.Instead.Select(m => m.Id).OrderBy(i => i).SequenceEqual(new[] { "base", "needy" }), string.Join(",", choice.Instead.Select(m => m.Id)));
            var twin = Add(game, ModuleZip("twin", "alpha"));
            Check("conflict: the same module twice is noticed", game.Enabling(twin).Reasons.Count == 1);
            Add(game, Zip("map-a", "mod.json", Json("map-a"), "game/Data/m.kwd", "a"));
            game.SetEnabled(game.Enabling(game.Mods.First(m => m.Id == "map-a")).Result);
            Check("conflict: the same game file twice is noticed", game.Enabling(Add(game, Zip("map-b", "mod.json", Json("map-b"), "game/data/M.kwd", "b"))).Instead.Single().Id == "map-a");

            File.WriteAllBytes(Path.Combine(folder, @"flame\modules\beta.dll"), Module("beta"));   // by hand
            game = new Game(folder, loader);
            Check("conflict: a module added by hand counts", game.ForeignModules().Count == 1 && game.Check(game.Mods.Where(m => m.Enabled).ToList()).Count == 1);
            Check("conflict: it is named by its file", game.Check(game.Mods.Where(m => m.Enabled).ToList()).Single().Message.Contains("\"beta.dll\""));
            Refused("start: a set that cannot run is not started", "start.problems", () => game.Start());
            game.RemoveEverything();
            Check("conflict: a module added by hand is left alone", File.Exists(Path.Combine(folder, @"flame\modules\beta.dll")));

            foreach (string bad in new[] { "stale_revision", "stale_interface", "other_abi", "other_compiler", "newer_compiler" }) {
                var module = ModuleFile.Read(Path.Combine(fixtures, "modules", bad + ".dll"));
                Check("fit: " + bad + " is refused", module.Damage == null && module.Misfit(game.Loader) != null, module.Damage);
            }
            foreach (string good in new[] { "alpha", "beta", "gamma", "match_log", "my_mod", "recorder" }) {
                var module = ModuleFile.Read(Path.Combine(fixtures, "modules", good + ".dll"));
                Check("fit: " + good + " fits", module.Misfit(game.Loader) == null, module.Misfit(game.Loader));
            }
        }

        static void Archives() {
            string folder = NewGame();
            var game = new Game(folder, loader);
            var before = Snapshot(folder);
            Action<string, string, string> refuse = (what, key, file) => Refused("archive: " + what, key, () => game.Open(file));
            string broken = Path.Combine(work, "archives", "broken.zip");
            Zip("x", "a", "b");
            File.WriteAllText(broken, "not an archive");
            refuse("not a ZIP", "archive.not_a_zip", broken);
            refuse("a way out of the folder", "archive.bad_name", Zip("out", "mod.json", Json("out"), "resources/Data/../../../../evil.txt", "x"));
            refuse("an absolute name", "archive.bad_name", Zip("abs", "mod.json", Json("abs"), "C:/evil.txt", "x"));
            refuse("a device name", "archive.bad_name", Zip("dev", "mod.json", Json("dev"), "resources/Data/nul.png", "x"));
            refuse("a second stream", "archive.bad_name", Zip("ads", "mod.json", Json("ads"), "resources/Data/a.png:b", "x"));
            refuse("a program outside modules", "archive.program", Zip("exe", "mod.json", Json("exe"), "game/run.EXE", "x"));
            refuse("a DLL for the game folder", "archive.program", Zip("ddraw", "mod.json", Json("ddraw"), "game/ddraw.dll", "x"));
            refuse("a file for the loader's folder", "archive.game_layout", Zip("cfg", "mod.json", Json("cfg"), "game/flame/config.toml", "x"));
            refuse("a saved game", "archive.game_layout", Zip("sav", "mod.json", Json("sav"), "game/data/save/mine.SAV", "x"));
            refuse("a wrong resource folder", "archive.resource_layout", Zip("res", "mod.json", Json("res"), "resources/Textures/a.png", "x"));
            refuse("a whole Flame", "archive.whole_flame", Zip("flame", "PATCH.dll", "x", "flame/Flame.dll", "x"));
            refuse("nothing useful", "archive.nothing_known", Zip("none", "readme.txt", "x"));
            refuse("several packs", "archive.several", Zip("two", "p/A/Data/x.png", "x", "p/B/Data/x.png", "x"));
            refuse("a DLL that is no module", "archive.module", Zip("plain", "plain.dll", Module("plain")));
            refuse("a damaged DLL", "archive.module", Zip("cut", "mod.json", Json("cut"), "modules/a.dll", Module("alpha").Take(5000).ToArray()));
            refuse("a broken description", "archive.manifest_unreadable", Zip("j1", "mod.json", "{\"format\": 1,", "resources/Data/a.png", "x"));
            refuse("a description without an id", "archive.manifest_field", Zip("j2", "mod.json", "{\"format\": 1, \"name\": \"a\", \"version\": \"1\"}", "resources/Data/a.png", "x"));
            refuse("an id that is a path", "archive.manifest_field", Zip("j3", "mod.json", Json("../x"), "resources/Data/a.png", "x"));
            refuse("a newer format", "archive.manifest_newer", Zip("j4", "mod.json", "{\"format\": 2}", "resources/Data/a.png", "x"));
            Check("archive: refusals leave nothing behind", Snapshot(folder).Keys.All(before.ContainsKey) && !Directory.Exists(Path.Combine(folder, @"flame\manager\incoming")));

            var single = Add(game, Zip("some download", "alpha.dll", Module("alpha"), "readme.txt", "hello"));
            Check("archive: a single module names itself", single.Id == "alpha" && single.Info.Version == "1.0" && single.Modules.Count == 1);
            var pack = Add(game, Zip("Quality_Pack", "data/EngineTextures/a.png", "x"));
            Check("archive: a pack is named after its archive", pack.Id == "quality_pack" && pack.Name == "Quality_Pack");
            var wrapped = Add(game, Zip("wrapped", "Mod/mod.json", "\uFEFF" + Json("wrapped", ", \"description\": \"Grüße\""), "Mod/resources/Data/a.png", "x", "Mod/readme.md", "x"));
            Check("archive: one folder around the mod is fine", wrapped.Id == "wrapped" && wrapped.Resources.Count == 1 && wrapped.Info.Description == "Grüße");
            Check("versions", Manifest.CompareVersions("1.10", "1.9") > 0 && Manifest.CompareVersions("1.0", "1") == 0 && Manifest.CompareVersions("1.0-beta", "1.0") < 0);
        }

        static void Updates() {
            string folder = NewGame();
            var before = Snapshot(folder);
            var game = new Game(folder, loader);
            game.InstallLoader();
            AddEnabled(game, Zip("map", "mod.json", Json("map"), "game/Data/editor/maps/Test.kwd", "version 1", "game/Data/old.txt", "old"));
            var mod = Add(game, Zip("map", "mod.json", Json("map", "", "2.0"), "game/Data/editor/maps/Test.kwd", "version 2"));
            Check("update: the new version is in place and enabled", mod.Enabled && game.Mods.Count == 1 && File.ReadAllText(Path.Combine(folder, @"Data\editor\maps\Test.kwd")) == "version 2");
            Check("update: a file only the old one had is gone", !File.Exists(Path.Combine(folder, @"Data\old.txt")));
            File.WriteAllText(Path.Combine(folder, @"Data\editor\maps\Test.kwd"), "changed by the player");
            game.Remove(mod);
            Check("changed file: the original is back", File.ReadAllText(Path.Combine(folder, @"Data\editor\maps\Test.kwd")) == "a map of the game");
            string kept = Path.Combine(folder, @"flame\manager\kept");
            Check("changed file: the player's version is kept", Directory.GetFiles(kept, "Test.kwd", SearchOption.AllDirectories).Select(File.ReadAllText).SequenceEqual(new[] { "changed by the player" }));
            Directory.Delete(kept, true);

            AddEnabled(game, ModuleZip("alpha", "alpha"));
            var worse = Add(game, ModuleZip("alpha", "stale_revision", "", "3.0"));
            Check("update: a version that does not fit is disabled", !worse.Enabled && worse.Info.Version == "3.0" && !File.Exists(Path.Combine(folder, @"flame\modules\alpha.dll")));

            string next = Path.Combine(work, "next loader");
            CopyFolder(loader, next);
            Write(next, @"flame\modloader\VERSION.txt", "9.9.9");
            Write(next, @"flame\modloader\NEW.txt", "new");
            var newer = new Game(folder, next);
            Check("loader update: another version is noticed", newer.Status == LoaderStatus.OtherVersion && newer.PackageVersion == "9.9.9");
            newer.InstallLoader();
            Check("loader update: it is installed", newer.Status == LoaderStatus.Installed && newer.LoaderVersion == "9.9.9");
            File.Delete(Path.Combine(folder, @"flame\Flame.dll"));
            Check("repair: a missing file is noticed", newer.Status == LoaderStatus.Damaged);
            Refused("repair: a damaged loader is not started", "loader.damaged", () => newer.Start());
            File.WriteAllText(Path.Combine(folder, "PATCH.dll"), "the game's own PATCH.dll");   // GOG's repair does this
            newer.InstallLoader();
            Check("repair: it is whole again", newer.Status == LoaderStatus.Installed && !Directory.Exists(kept));
            newer.RemoveEverything();
            Same("update: after removing everything the folder is as it was", before, Snapshot(folder));
        }

        static void OtherFlame() {
            string folder = NewGame(true);
            var before = Snapshot(folder);
            var game = new Game(folder, loader);
            Check("other Flame: it is noticed", game.OtherFlame && game.Status == LoaderStatus.Missing);
            game.InstallLoader();
            AddEnabled(game, Zip("pack", "mod.json", Json("pack"), "resources/Data/a.png", "x"));
            Check("other Flame: its packs stay in the list", Packs(folder) == "pack;Theirs;Old", Packs(folder));
            Check("other Flame: the rest of its settings stays", File.ReadAllText(Path.Combine(folder, @"flame\config.toml")).EndsWith("\nwindowed = true\n\n[theirs]\nlevel = 3\n"));
            File.WriteAllText(Path.Combine(folder, @"flame\config.toml"), "[flame]\r\nalt-resources = \"pack\"\r\n");   // Flame writes its own
            game.RemoveEverything();
            Same("other Flame: it is back as it was, settings too", before, Snapshot(folder));

            folder = NewGame();   // the loader was installed by hand, as its readme says
            before = Snapshot(folder);
            File.Move(Path.Combine(folder, "PATCH.dll"), Path.Combine(folder, "PATCH.dll.original"));
            CopyFolder(loader, folder);
            game = new Game(folder, loader);
            game.InstallLoader();
            game.RemoveEverything();
            Check("installed by hand: the original is found", File.ReadAllText(Path.Combine(folder, "PATCH.dll")) == "the game's own PATCH.dll");
            File.Delete(Path.Combine(folder, "PATCH.dll.original"));
            CopyFolder(loader, folder);
            game.InstallLoader();
            Check("installed by hand: a lost original is reported and the file stays", game.RemoveEverything().SequenceEqual(new[] { "PATCH.dll" }) && File.Exists(Path.Combine(folder, "PATCH.dll")));
        }

        // Cuts the work off before every single change of a file, starts the program again and lets it finish.
        static void CutOff(int w) {
            string small = Path.Combine(work, "small loader");
            foreach (string file in new[] { "PATCH.dll", @"flame\Flame.dll", @"flame\text\en.toml", @"flame\modloader\VERSION.txt" }) Write(small, file, "small " + file);
            string one = Zip("one", "mod.json", Json("one"), "game/Data/editor/maps/Test.kwd", "one", "resources/Data/a.png", "one"),
                two = Zip("two", "mod.json", Json("two"), "game/Data/new.kwd", "two", "resources/Data/b.png", "two");
            Action<Game>[] works = {
                g => g.InstallLoader(),
                g => g.SetEnabled(g.Mods.Where(m => m.Id == "two").ToList()),
                g => { g.SetEnabled(new List<Mod>()); g.SetEnabled(g.Mods); },
                g => g.Remove(g.Mods.First(m => m.Id == "one")),
                g => g.Install(g.Open(Zip("one", "mod.json", Json("one", "", "2"), "game/Data/editor/maps/Test.kwd", "one, second version"))),
                g => g.InstallLoader(),
                g => g.RemoveEverything()
            };
            string next = Path.Combine(work, "next small loader");
            foreach (string file in new[] { "PATCH.dll", @"flame\Flame.dll", @"flame\NEW.dll", @"flame\modloader\VERSION.txt" }) Write(next, file, "9 " + file);
            int cuts = 0;
            for (int at = 1; ; ++at) {
                string folder = NewGame();
                var before = Snapshot(folder);
                Zip("one", "mod.json", Json("one"), "game/Data/editor/maps/Test.kwd", "one", "resources/Data/a.png", "one");
                var game = new Game(folder, small);
                Add(game, one);
                Add(game, two);
                if (w > 0) { game.InstallLoader(); game.SetEnabled(w == 1 ? game.Mods.Where(m => m.Id == "one").ToList() : game.Mods.ToList()); }
                string now = w == 5 ? next : small;
                if (w == 5) game = new Game(folder, next);
                int left = at;
                bool cut = false;
                Game.CutHere = () => { if (--left == 0) throw new Cut(); };
                try { works[w](game); } catch (Cut) { cut = true; }
                Game.CutHere = null;
                if (!cut) { Directory.Delete(folder, true); break; }
                ++cuts;
                string name = "cut off: work " + w + ", change " + at;
                game = new Game(folder, now);
                if (w == 6 && game.Plan().Step == LoaderStep.FinishRemoval) {
                    Arrange(game);
                    Same(name + ": the removal is finished", before, Snapshot(folder));
                    Directory.Delete(folder, true);
                    continue;
                }
                Arrange(game);
                Check(name + ": the loader is whole", Directory.GetFiles(now, "*", SearchOption.AllDirectories).All(f => Game.HashOf(f) == Game.HashOf(Path.Combine(folder, f.Substring(now.Length + 1)))));
                Check(name + ": in order afterwards", game.Status == LoaderStatus.Installed, game.Status);
                foreach (var mod in game.Mods) {
                    bool there = mod.GameFiles.All(f => Game.HashOf(Path.Combine(folder, f)) == Game.HashOf(Path.Combine(mod.Folder, "game", f)));
                    Check(name + ": " + mod.Id + " is wholly there or not at all", there == mod.Enabled);
                }
                Check(name + ": the packs are those enabled", (Packs(folder) ?? "") == string.Join(";", game.Mods.Where(m => m.Enabled && m.Resources.Count > 0).Select(m => m.Id)), Packs(folder));
                game.RemoveEverything();
                Same(name + ": everything can be put back", before, Snapshot(folder));
                Directory.Delete(folder, true);
            }
            Console.WriteLine("work " + w + " was cut off at " + cuts + " places");
            Check("cut off: there were places to cut", cuts >= 5, cuts);
        }

        static void FileInUse() {
            string one = Zip("one", "mod.json", Json("one"), "game/Data/editor/maps/Test.kwd", "one", "resources/Data/a.png", "one"),
                two = Zip("two", "mod.json", Json("two"), "game/Data/new.kwd", "two", "resources/Data/b.png", "two");
            string locked = NewGame();
            var g2 = new Game(locked, loader);
            g2.InstallLoader();
            Add(g2, two);
            Add(g2, one);
            var sound = Snapshot(locked, false);
            using (File.Open(Path.Combine(locked, @"Data\editor\maps\Test.kwd"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Refused("locked: a file in use stops the change", "change.undone", () => g2.SetEnabled(g2.Mods));
            sound[@"flame\config.toml"] = Snapshot(locked, false).ContainsKey(@"flame\config.toml") ? Snapshot(locked, false)[@"flame\config.toml"] : null;
            if (sound[@"flame\config.toml"] == null) sound.Remove(@"flame\config.toml");
            Same("locked: nothing was changed", sound, Snapshot(locked, false));
            Check("locked: nothing counts as enabled", g2.Mods.All(m => !m.Enabled) && !g2.Unfinished);

            g2.SetEnabled(g2.Mods);
            sound = Snapshot(locked, false);
            using (File.Open(Path.Combine(locked, @"Data\editor\maps\Test.kwd"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Refused("locked: an update is stopped, too", "change.half_done", () => Add(g2, Zip("one", "mod.json", Json("one", "", "2.0"), "game/Data/editor/maps/Test.kwd", "one, second version")));
            g2 = new Game(locked, loader);
            Arrange(g2);
            Check("locked: afterwards one version is wholly there", g2.Mods.All(m => m.GameFiles.All(f => !m.Enabled || Game.HashOf(Path.Combine(locked, f)) == Game.HashOf(Path.Combine(m.Folder, "game", f)))) && !g2.Unfinished);
        }

        // A program with the name of the game's, in its folder: Windows' ping, which waits by itself.
        static void GameRunning() {
            string folder = NewGame();
            var game = new Game(folder, loader);
            game.InstallLoader();
            string exe = Path.Combine(folder, Game.Executable);
            File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe, true);
            using (var process = Process.Start(new ProcessStartInfo(exe, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) {
                try {
                    Check("running: it is noticed", game.Running);
                    Refused("running: nothing is changed meanwhile", "game.running", () => game.RemoveEverything());
                    Refused("running: it is not started twice", "game.running", () => game.Start());
                } finally { process.Kill(); process.WaitForExit(); }
            }
            Check("running: afterwards it goes on", !game.Running && game.Status == LoaderStatus.Installed);

            // Looking at the very moment the game begins or ends must not fail, and an ended game is not a running one.
            string thrown = "";
            int looks = 0, late = 0;
            for (int i = 0; i < 60; i++) using (var process = Process.Start(new ProcessStartInfo(exe, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) {
                var end = System.Threading.Tasks.Task.Run(() => { System.Threading.Thread.Sleep(i % 12); process.Kill(); });
                try { for (; !end.IsCompleted || !process.HasExited; looks++) { bool unused = game.Running; } } catch (Exception e) { thrown = e.GetType().Name; }
                end.Wait();
                process.WaitForExit();
                try { if (game.Running) late++; } catch (Exception e) { thrown = e.GetType().Name; }
            }
            Check("running: no fault while it begins or ends", thrown == "" && looks > 0, thrown);
            Check("running: an ended game is not a running one", late == 0, late + " of 60");
        }

        // What the game is started with. This program takes its place and writes that down.
        static void Starting() {
            string folder = NewGame(), told = Path.Combine(folder, "told.txt");
            File.Copy(Process.GetCurrentProcess().MainModule.FileName, Path.Combine(folder, Game.Executable), true);
            var game = new Game(folder, loader);
            Func<Func<Process>, string> run = start => {
                File.Delete(told);
                using (var process = start()) process.WaitForExit();
                return File.Exists(told) ? File.ReadAllText(told) : "nothing";
            };
            Check("start: without the loader the game gets no argument", run(() => game.Start()) == folder + "|", File.ReadAllText(told));
            game.InstallLoader();
            Check("start: the game starts past Flame's window", run(() => game.Start()) == folder + "|-skip-launcher", File.ReadAllText(told));
            Check("start: with what the shortcut had", run(() => game.Start("-windowed -level=x")) == folder + "|-windowed -level=x -skip-launcher", File.ReadAllText(told));
            Check("start: only Configure Flame opens the settings", run(game.ConfigureFlame) == folder + "|-settings -mod-manager", File.ReadAllText(told));
        }

        // The game opens the manager: how it finds it, what it says, and that there is one window.
        static void OpenedByTheGame() {
            string folder = NewGame(), record = Path.Combine(folder, @"flame\manager\program.txt");
            string here = Path.Combine(work, "\u041c\u043e\u0434\u044b one", "FlameModManager.exe"), there = Path.Combine(work, "two", "FlameModManager.exe");
            foreach (string file in new[] { here, there }) Write(Path.GetDirectoryName(file), Path.GetFileName(file), "");
            var before = Snapshot(folder);
            var game = new Game(folder, loader);
            game.TellWhereWeAre(here);
            Same("opened: a game without the loader learns nothing", before, Snapshot(folder));
            Arrange(game);
            game.TellWhereWeAre(here);
            Check("opened: the game knows the manager, in UTF-8 without a mark", Encoding.UTF8.GetString(File.ReadAllBytes(record)) == here + "\r\n");
            game.TellWhereWeAre(there);
            Check("opened: the manager used last counts", File.ReadAllText(record).Trim() == there);
            var older = new Game(folder, Loader("older", "0.0.1", false));
            older.TellWhereWeAre(here);
            Check("opened: an older manager leaves it to the newer one", File.ReadAllText(record).Trim() == there);
            File.Delete(there);
            older.TellWhereWeAre(here);
            Check("opened: but not to one that is gone", File.ReadAllText(record).Trim() == here);
            game.RemoveEverything();
            Same("opened: nothing of it stays after removing everything", before, Snapshot(folder));
            game.TellWhereWeAre(here);
            Same("opened: and nothing comes back", before, Snapshot(folder));

            var call = Call.Read(new[] { "-from-game", "77", folder + @"\.", "-windowed", "-name=a b" });
            Check("opened: the call of the game is understood", call.Starter == 77 && call.Folder == folder && call.Options == "-windowed \"-name=a b\"", call.Folder + "|" + call.Options);
            call = Call.Read(new[] { folder });
            Check("opened: so is a folder alone", call.Starter == 0 && call.Folder == folder && call.Options == "");
            call = Call.Read(new[] { work, "x" });
            Check("opened: another folder is none, and nor are its options", call.Folder == "" && call.Options == "" && Call.Read(new string[0]).Folder == "");
            foreach (string odd in new[] { "", "a b", "say \"x\"", @"c:\a b\", @"\\" + "\"", @"plain\", "tab\there" }) {
                string told = Path.Combine(work, "odd.txt");
                using (var process = Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "-echo " + Call.Quoted(told) + " " + Call.Quoted(odd) + " end") { UseShellExecute = false })) process.WaitForExit();
                Check("opened: an option arrives as it was: " + odd, File.ReadAllText(told) == odd + "|end", File.ReadAllText(told));
            }

            // the game ends only after it has started the manager
            string exe = Path.Combine(folder, Game.Executable);
            File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe, true);
            using (var process = Process.Start(new ProcessStartInfo(exe, "-n 2 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) {
                new Call { Starter = process.Id }.WaitForStarter();
                Check("opened: the manager waits for the game that started it", process.HasExited && !game.Running);
            }
            new Call { Starter = 4 }.WaitForStarter();         // a process one may not wait for, and one that is gone
            new Call { Starter = int.MaxValue }.WaitForStarter();

            string name = "FlameModManager-test-" + Guid.NewGuid();
            var heard = new List<string>();
            bool own;
            var first = Instance.Claim(new Call(), name, out own);
            Check("one window: the first has it", first != null);
            Task.Run(() => { Thread.Sleep(300); first.Listen(c => { lock (heard) heard.Add(c.Folder + "|" + c.Options + c.Reason); return !c.Start; }); });   // it is still beginning
            var others = Enumerable.Range(0, 5).Select(i => Task.Run(() => { bool mine; return Instance.Claim(new Call { Folder = folder, Options = "\u0436", Reason = i + "" }, name, out mine) ?? (mine ? first : null); })).ToArray();
            Task.WaitAll(others);
            Check("one window: five more at once open none", others.All(o => o.Result == null), others.Count(o => o.Result != null));
            Check("one window: and each is heard", heard.OrderBy(h => h).SequenceEqual(Enumerable.Range(0, 5).Select(i => folder + "|\u0436" + i)), string.Join("; ", heard));
            Check("one window: a start it does not take is left to the caller", Instance.Claim(new Call { Folder = folder, Start = true }, name, out own) == null && own);
            first.Dispose();
            using (var next = Instance.Claim(new Call(), name, out own)) Check("one window: after it is closed the next one opens", next != null);
        }

        // The shortcut on the desktop, and the start it makes.
        static void ByShortcut() {
            string folder = NewGame(), told = Path.Combine(folder, "told.txt"), desktop = Path.Combine(work, "\u0420\u0430\u0431\u043e\u0447\u0438\u0439 \u0441\u0442\u043e\u043b"), here = Path.Combine(work, "\u041c\u043e\u0434\u044b one", "FlameModManager.exe");
            Directory.CreateDirectory(desktop);
            Write(Path.GetDirectoryName(here), Path.GetFileName(here), "");
            string program, arguments, icon, other = NewGame();
            string link = Shortcut.Create(desktop, here, folder);
            Check("shortcut: it leads to the manager with this game", Shortcut.Read(link, out program, out arguments, out icon) && program == here && Call.Read(new[] { "-start", folder }).Folder == folder && arguments == "-start " + Call.Quoted(folder), program + " " + arguments);
            Check("shortcut: with the icon of the game's own file", icon == Path.Combine(folder, Game.Executable) + ",0", icon);
            Check("shortcut: made again it is the same file", Shortcut.Create(desktop, here, folder) == link && Directory.GetFiles(desktop).Length == 1);
            string second = Shortcut.Create(desktop, here, other);
            Check("shortcut: another game gets one of its own", second != link && Directory.GetFiles(desktop).Length == 2);
            File.WriteAllText(link, "not a shortcut");
            string third = Shortcut.Create(desktop, here, folder);
            Check("shortcut: a file of somebody else stays", File.ReadAllText(link) == "not a shortcut" && third != link && third != second);

            File.Copy(Process.GetCurrentProcess().MainModule.FileName, Path.Combine(folder, Game.Executable), true);
            var game = new Game(folder, loader);
            Func<string, Call> start = package => {
                File.Delete(told);
                var call = Shortcut.Start(Call.Read(new[] { "-start", folder, "-nosound" }), package, here);
                for (int i = 0; call == null && i < 100 && (!File.Exists(told) || new Game(folder, loader).Running); ++i) Thread.Sleep(50);
                return call;
            };
            var before = Snapshot(folder);
            var answer = start(loader);
            Check("shortcut: without the loader it installs nothing and names no game to open", answer != null && answer.Folder == "" && answer.Reason.Contains(folder) && Difference(before, Snapshot(folder)) == "", answer == null ? "started" : answer.Reason);
            Arrange(game);
            AddEnabled(game, ModuleZip("alpha", "alpha"));
            var ready = Snapshot(folder);
            answer = start(loader);
            Check("shortcut: the game starts past Flame's window, with the options of the shortcut", answer == null && File.ReadAllText(told) == folder + "|-nosound -skip-launcher", answer == null ? File.ReadAllText(told) : answer.Reason);
            File.Delete(told);
            File.Delete(Path.Combine(folder, @"flame\modules\alpha.dll"));
            answer = start(loader);
            File.Delete(told);
            File.Delete(Path.Combine(folder, @"flame\manager\program.txt"));
            Check("shortcut: a missing file is put back first", answer == null);
            Same("shortcut: and all is as it was", ready, Snapshot(folder));
            answer = start(Loader("next", "99.0", true));
            Check("shortcut: an update that waits does not keep the game from starting", answer == null && new Game(folder, loader).Status == LoaderStatus.Installed);
            File.Delete(told);
            File.Copy(Path.Combine(fixtures, @"modules\beta.dll"), Path.Combine(folder, @"flame\modules\beta.dll"));
            File.Copy(Path.Combine(fixtures, @"modules\gamma.dll"), Path.Combine(folder, @"flame\modules\gamma.dll"));
            answer = start(loader);
            Check("shortcut: a conflict opens the window with the reason", answer != null && answer.Folder == folder && answer.Reason.Contains("beta") && answer.Reason.Contains("gamma") && !File.Exists(told), answer == null ? "started" : answer.Reason);
            foreach (string file in new[] { "beta", "gamma" }) File.Delete(Path.Combine(folder, @"flame\modules\" + file + ".dll"));
            File.WriteAllText(Path.Combine(folder, "PATCH.dll"), "somebody's own");
            answer = start(loader);
            Check("shortcut: a file of somebody else opens the window, which asks", answer != null && answer.Folder == folder && answer.Reason == "" && !File.Exists(told));
            answer = Shortcut.Start(Call.Read(new[] { "-start", Path.Combine(work, "gone") }), loader, here);
            Check("shortcut: a game that is gone is named", answer != null && answer.Folder == "" && answer.Reason.Contains("gone"));
        }

        // This program as a configurator: it writes down what it was told, into the player's settings of the mod.
        static int AsConfigurator(string settings) {
            File.WriteAllLines(Path.Combine(settings, "told.txt"), new[] { Environment.GetEnvironmentVariable("FLAME_MOD_ID"), Environment.GetEnvironmentVariable("FLAME_MOD_VERSION"),
                Environment.GetEnvironmentVariable("FLAME_MOD_FOLDER"), settings, Environment.GetEnvironmentVariable("FLAME_GAME_FOLDER"), Environment.CurrentDirectory, Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName) });
            while (File.Exists(Path.Combine(settings, "wait"))) Thread.Sleep(20);
            return 0;
        }

        static void Configurators() {
            byte[] tool = File.ReadAllBytes(Process.GetCurrentProcess().MainModule.FileName);
            const string open = ", \"configurator\": {\"entrypoint\": \"configurator/bin/tool.exe\"}";
            string settings = ", \"configurator\": {\"entrypoint\": \"settings/a.ini\"}";
            // what is refused
            Action<string, string, string, object[]> refuse = (what, key, more, files) => Refused("configurator: " + what, key,
                () => Archive.Unpack(Zip("bad", new object[] { "mod.json", Json("bad", more), "resources/Data/a.png", "x" }.Concat(files).ToArray()), Path.Combine(work, "bad " + ++number)));
            foreach (string path in new[] { "../tool.exe", "configurator/../../tool.exe", "C:/Windows/notepad.exe", "/tool.exe", "modules/tool.exe", "configurator/run.bat", "configurator/run.lnk",
                "configurator/tool.dll", "configurator/tool.exe.", "configurator/a.exe:b.exe", "https://example.org/x.html", "settings/tool.exe", "settings/page.html", "cmd.exe /c echo", "" })
                refuse("the entry \"" + path + "\"", "archive.manifest_field", ", \"configurator\": {\"entrypoint\": \"" + path + "\"}", new object[0]);
            refuse("a text instead of an object", "archive.manifest_field", ", \"configurator\": \"configurator/tool.exe\"", new object[0]);
            refuse("one that is not there", "archive.no_configurator", open, new object[0]);
            refuse("one that is no program", "archive.no_program", open, new object[] { "configurator/bin/tool.exe", "echo" });
            refuse("a script beside it", "archive.program", open, new object[] { "configurator/bin/tool.exe", tool, "configurator/x.bat", "echo" });
            refuse("a program nobody declared", "archive.program", "", new object[] { "configurator/tool.exe", tool });
            refuse("a program among the settings", "archive.program", open, new object[] { "configurator/bin/tool.exe", tool, "settings/x.exe", tool });
            refuse("a separate one that is more than that", "archive.only_configurator", open + ", \"for\": {\"id\": \"other\"}", new object[] { "configurator/bin/tool.exe", tool });
            refuse("a separate one without a target", "archive.manifest_field", open + ", \"for\": {\"id\": \"\"}", new object[] { "configurator/bin/tool.exe", tool });
            refuse("a separate one that opens nothing", "archive.manifest_field", ", \"for\": {\"id\": \"other\"}", new object[0]);

            // a mod with its configurator, from the first installation to the last removal
            string folder = NewGame();
            var before = Snapshot(folder);
            var game = new Game(folder, loader);
            game.InstallLoader();
            Func<string, string, string> archive = (version, more) => Zip("tuned " + version, "mod.json", Json("tuned", more, version), "modules/alpha.dll", Module("alpha"),
                "configurator/bin/tool.exe", tool, "configurator/bin/part.dll", "a library", "configurator/readme.html", "<p>", "settings/a.ini", "delivered " + version, "settings/more/b.ini", "delivered");
            var plain = Add(game, Zip("plain", "mod.json", Json("plain"), "resources/Data/a.png", "x"));
            Check("configurator: a mod without one has none", game.ConfiguratorOf(plain) == null);
            Refused("configurator: and nothing opens", "configure.none", () => game.Configure(plain));
            var mod = Add(game, archive("1.0", open));
            string own = Path.Combine(folder, @"flame\settings\tuned"), ini = Path.Combine(own, "a.ini"), told = Path.Combine(own, "told.txt"), wait = Path.Combine(own, "wait");
            Check("configurator: it is found, and nothing of it is in the game", game.ConfiguratorOf(mod) == mod && !Directory.Exists(own) && !Snapshot(folder, false).Keys.Any(f => f.Contains("tool.exe")));
            using (var process = game.Configure(mod)) process.WaitForExit();
            Check("configurator: it is told what it is for", File.Exists(told) && File.ReadAllLines(told).SequenceEqual(new[] { "tuned", "1.0", mod.Folder, own, folder, Path.Combine(mod.Folder, @"configurator\bin"), "tool.exe" }), File.Exists(told) ? File.ReadAllText(told) : "nothing");
            Check("configurator: the settings begin with what the mod brings", File.ReadAllText(ini) == "delivered 1.0" && File.Exists(Path.Combine(own, @"more\b.ini")));

            File.WriteAllText(ini, "the player's");
            game.SetEnabled(new[] { mod });
            Check("settings: enabling leaves them", File.ReadAllText(ini) == "the player's");
            game.SetEnabled(new Mod[0]);
            Check("settings: so does disabling", File.ReadAllText(ini) == "the player's");
            game.SetEnabled(new[] { mod });
            File.WriteAllText(wait, "");
            using (var process = game.Configure(mod)) {
                try {
                    Refused("configurator: no update while it is open", "configure.running", () => Add(game, archive("2.0", open)));
                    Refused("configurator: no removal while it is open", "configure.running", () => game.Remove(game.Mods.First(m => m.Id == "tuned")));
                    Refused("configurator: nor of everything", "configure.running", () => game.RemoveEverything());
                } finally { File.Delete(wait); process.WaitForExit(); }
            }
            Check("configurator: the mod is as it was", game.Mods.Single(m => m.Id == "tuned").Info.Version == "1.0" && game.Mods.Single(m => m.Id == "tuned").Enabled && game.Status == LoaderStatus.Installed);
            File.Delete(Path.Combine(own, @"more\b.ini"));
            mod = Add(game, archive("2.0", open));
            Check("settings: an update leaves them, and brings what is missing", mod.Enabled && File.ReadAllText(ini) == "the player's" && File.Exists(Path.Combine(own, @"more\b.ini")));
            File.Delete(Path.Combine(mod.Folder, @"configurator\bin\tool.exe"));
            Refused("configurator: a deleted one is named", "configure.missing", () => game.Configure(mod));

            // a separate one
            Func<string, string, string> separate = (version, range) => Zip("tuner " + version, "mod.json", Json("tuner", open + ", \"for\": {\"id\": \"tuned\"" + range + "}", version), "configurator/bin/tool.exe", tool);
            var tuner = Add(game, separate("1.0", ", \"version\": \"2.0\", \"below\": \"3.0\""));
            Check("separate: installed, it goes before the mod's own", game.ConfiguratorOf(mod) == tuner && game.Check(game.Mods.Where(m => m.Enabled).ToList()).Count == 0);
            Check("separate: it is no mod of the list, and has no configurator itself", !game.Listed.Contains(tuner) && game.Listed.Count == 2 && game.ConfiguratorOf(tuner) == null);
            game.SetEnabled(game.Mods.Where(m => m.Enabled || m == tuner).ToList());
            Check("separate: it cannot be enabled", !tuner.Enabled && mod.Enabled);
            File.Delete(told);
            using (var process = game.Configure(mod)) process.WaitForExit();
            Check("separate: it is told about the mod, not about itself", File.ReadAllLines(told)[0] == "tuned" && File.ReadAllLines(told)[2] == mod.Folder && File.ReadAllLines(told)[5].StartsWith(tuner.Folder), File.ReadAllText(told));
            string list = File.ReadAllText(Path.Combine(folder, @"flame\manager\installed.toml"));
            Check("list: the mods, not the separate configurator", list.Contains("name = \"TUNED\"\r\nversion = \"2.0\"\r\nenabled = true\r\nresources = false\r\nmodules = [\"alpha\"]")
                && list.Contains("id = \"plain\"") && list.Contains("enabled = false\r\nresources = true") && !list.Contains("tuner"), list);
            mod = Add(game, archive("3.0", open));
            Check("separate: it does not serve a version outside its range", game.TargetOf(tuner) == null && game.ConfiguratorOf(mod) == mod && game.ConfiguratorsFor(mod).Single() == tuner);
            // the order of the list, with what is not listed in between
            var last = Add(game, Zip("last", "mod.json", Json("last"), "resources/Data/b.png", "x"));
            game.Move(last, 1);
            Check("separate: it is no step when a mod is moved", string.Join(" ", game.Listed.Select(m => m.Id)) == "plain last tuned", string.Join(" ", game.Mods.Select(m => m.Id)));
            game.Move(last, 2);
            Check("separate: nor in the other direction", string.Join(" ", new Game(folder, loader).Listed.Select(m => m.Id)) == "plain tuned last", string.Join(" ", game.Mods.Select(m => m.Id)));
            game.Remove(tuner);
            Check("separate: it can be removed alone", game.Mods.Contains(mod) && mod.Enabled && game.ConfiguratorOf(mod) == mod && !Directory.Exists(tuner.Folder));
            tuner = Add(game, separate("1.0", ""));
            game.Remove(mod);
            Check("separate: it goes with its mod, the settings stay", !game.Mods.Contains(tuner) && !Directory.Exists(tuner.Folder) && File.ReadAllText(ini) == "the player's");
            // the other order: first the configurator, then a mod that brings none
            tuner = Add(game, separate("1.0", ""));
            Check("separate: without its mod it waits and does no harm", game.Waiting.Single() == tuner && !game.Listed.Contains(tuner) && game.Check(game.Mods.Where(m => m.Enabled).ToList()).Count == 0);
            mod = Add(game, Zip("tuned bare", "mod.json", Json("tuned", "", "3.0"), "modules/alpha.dll", Module("alpha")));
            Check("separate: it serves a mod that comes later", game.ConfiguratorOf(mod) == tuner && game.Waiting.Count == 0 && new Game(folder, loader).ConfiguratorsFor(mod).Count == 1);
            var needy = Add(game, Zip("needy", "mod.json", Json("needy", ", \"requires\": [\"tuner\"]"), "resources/Data/c.png", "x"));
            Check("separate: no mod can need it", game.Enabling(needy).Blocked.Count == 1);
            game.RemoveEverything();
            var after = Snapshot(folder);
            Check("settings: they outlive everything else", File.ReadAllText(ini) == "the player's");
            foreach (string file in after.Keys.Where(f => f.StartsWith(@"flame\settings\")).ToList()) after.Remove(file);
            Same("configurator: the game is as it was", before, after);

            // settings that are opened themselves; the test does not open a window
            game = new Game(folder, loader);
            game.InstallLoader();
            mod = Add(game, archive("4.0", settings));
            Check("settings: a file of them can be the configurator", game.ConfiguratorOf(mod) == mod && mod.Info.OpensSettings && !mod.Info.IsProgram);
        }

        static string Started(string folder) {
            string file = Path.Combine(folder, @"flame\modules\order.txt");
            return File.Exists(file) ? string.Join(" ", File.ReadAllLines(file).Where(l => !l.StartsWith("#"))) : null;
        }
        static string Ids(Game game) { return string.Join(" ", game.Listed.Select(m => m.Id)); }

        // the line beside "Start Game"
        static void Summary() {
            string folder = NewGame();
            var game = new Game(folder, loader);
            Check("summary: without the loader there is a warning", game.Compatibility().Level == Level.Warning);
            game.InstallLoader();
            Check("summary: a game without mods is fine", game.Compatibility().Level == Level.Fine);
            AddEnabled(game, ModuleZip("beta", "beta"));
            var gamma = Add(game, ModuleZip("gamma", "gamma"));
            var found = game.Compatibility();
            Check("summary: a disabled mod that could take the place of another is no warning", found.Level == Level.Fine && found.Unusable.Count == 0, string.Join("; ", found.Warnings));
            var needy = Add(game, ModuleZip("needy", "alpha", ", \"requires\": [\"base\"]"));
            found = game.Compatibility();
            Check("summary: one that cannot be enabled is, with the reason", found.Level == Level.Warning && found.Unusable.Single() == needy && found.Warnings.Single().Contains("\"base\""), string.Join("; ", found.Warnings));
            var one = Add(game, Zip("base", "mod.json", Json("base"), "resources/Data/x.png", "x"));
            Check("summary: installing what it needs clears that", game.Compatibility().Level == Level.Fine);
            game.SetEnabled(game.Enabling(needy).Result);
            AddEnabled(game, Zip("other", "mod.json", Json("other"), "resources/Data/x.png", "y"));
            found = game.Compatibility();
            Check("summary: packs with the same file are a note", found.Level == Level.Fine && found.Notes.Single().StartsWith("\"BASE\""), string.Join("; ", found.Notes));
            game.Move(one, game.Listed.Count - 1);
            Check("summary: the note follows the order", game.Compatibility().Notes.Single().StartsWith("\"OTHER\""), string.Join("; ", game.Compatibility().Notes));
            game.Remove(one);
            Check("summary: removing what is needed brings the warning back", game.Compatibility().Unusable.Single() == needy && !needy.Enabled);
            string hand = Path.Combine(folder, @"flame\modules\gamma.dll");
            File.WriteAllBytes(hand, Module("gamma"));
            found = game.Compatibility();
            Check("summary: a conflict blocks", found.Level == Level.Blocked && found.Errors.Count == 1 && found.Problems.Single().Mods.Any(m => m.Id == "beta"), string.Join("; ", found.Errors));
            Refused("summary: and the game is not started", "start.problems", () => game.Start());
            File.Delete(hand);
            File.WriteAllText(Path.Combine(folder, @"flame\Flame.dll"), "changed");
            Check("summary: a damaged loader blocks", new Game(folder, loader).Compatibility().Level == Level.Blocked);
            Refused("summary: and the game is not started with it", "loader.damaged", () => game.Start());
            Check("summary: nothing was enabled by looking", game.Mods.Count(m => m.Enabled) == 2 && !gamma.Enabled);
        }

        static void Order() {
            string folder = NewGame();
            var before = Snapshot(folder);
            var game = new Game(folder, loader);
            game.InstallLoader();
            Check("order: without modules there is no file", Started(folder) == null);
            var needy = Add(game, ModuleZip("needy", "beta", ", \"requires\": [\"alpha\"]"));
            var log = AddEnabled(game, ModuleZip("log", "recorder"));
            Check("order: a disabled module is not in it", Started(folder) == "recorder", Started(folder));
            var alpha = Add(game, ModuleZip("alpha", "alpha"));
            Check("order: what a module needs goes before it, also when it comes later", Ids(game) == "alpha needy log", Ids(game));
            game.SetEnabled(game.Enabling(needy).Result);
            Check("order: the loader is told", Started(folder) == "alpha beta recorder", Started(folder));
            var files = Snapshot(folder, false);
            Check("order: it can be changed", game.Move(log, 0).Count == 0 && Ids(game) == "log alpha needy" && Started(folder) == "recorder alpha beta", Started(folder));
            Check("order: nothing else is written for that", Difference(files, Snapshot(folder, false)) == @"flame\modules\order.txt", Difference(files, Snapshot(folder, false)));
            Check("order: a module stays before those that need it, and they are named", game.Move(alpha, 2).Single() == needy && Ids(game) == "log alpha needy", Ids(game));
            game.Move(needy, 0);
            Check("order: what a module needs moves along with it", Ids(game) == "alpha needy log" && Started(folder) == "alpha beta recorder", Ids(game));
            game.Move(needy, 7);
            game.Move(needy, -1);
            Check("order: a place that does not exist is none", Ids(game) == "alpha needy log");
            game = new Game(folder, loader);
            Check("order: it is remembered", Ids(game) == "alpha needy log" && game.Plan().Step == LoaderStep.None);
            File.WriteAllText(Path.Combine(folder, @"flame\modules\order.txt"), "recorder");
            Check("order: a changed file is put right without a question", game.Plan().Step == LoaderStep.Automatic);
            Arrange(game);
            Check("order: and then it is right", Started(folder) == "alpha beta recorder" && game.Plan().Step == LoaderStep.None, Started(folder));
            // a change that cannot be written
            using (new FileStream(Path.Combine(folder, @"flame\modules\order.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Refused("order: a file in use stops the change", "change.undone", () => game.Move(game.Listed[2], 0));
            Check("order: and the list is as it was", Ids(game) == "alpha needy log" && Started(folder) == "alpha beta recorder", Ids(game));
            // two that need each other
            Add(game, Zip("log", "mod.json", Json("log", ", \"requires\": [\"twin\"]", "2.0"), "modules/recorder.dll", Module("recorder")));
            Add(game, ModuleZip("twin", "gamma", ", \"requires\": [\"log\"]"));
            Check("order: a circle does no harm", game.Listed.Count == 4 && new Game(folder, loader).Listed.Count == 4, Ids(game));
            game.RemoveEverything();
            Same("order: nothing of it stays", before, Snapshot(folder));
        }

        // The player changes the resource packs in the settings of Flame, which writes config.toml.
        static void FlamesSettings() {
            string folder = NewGame(), config = Path.Combine(folder, @"flame\config.toml");
            var game = new Game(folder, loader);
            Refused("flame: no settings without the loader", "loader.missing", () => game.ConfigureFlame());
            game.InstallLoader();
            foreach (string id in new[] { "a", "b", "c" }) {
                if (id == "b") AddEnabled(game, ModuleZip("code", "alpha"));
                AddEnabled(game, Zip(id, "mod.json", Json(id), "resources/Data/" + id + ".png", id));
            }
            Action<string> set = packs => File.WriteAllText(config, "[dk2]\nx = 1\n[flame]\n# packs\nalt-resources = \"" + packs + "\"\nwindowed = true\n");
            Write(folder, @"flame\resources\Mine\Data\m.png", "by hand");
            set("C;Mine;a;b;Gone");
            game.FollowFlame();
            Check("flame: the order there becomes that of the list", Ids(game) == "c code a b", Ids(game));
            Check("flame: a pack put there by hand is known, one that is missing is not", game.ForeignPacks().SequenceEqual(new[] { "Mine" }), string.Join(" ", game.ForeignPacks()));
            Check("flame: that is brought in order without a question", game.Plan().Step == LoaderStep.Automatic);
            Arrange(game);
            Check("flame: then everything fits", game.Plan().Step == LoaderStep.None && Packs(folder) == "c;a;b;Mine;Gone", Packs(folder));
            set("a;c;Mine");
            game = new Game(folder, loader);
            Check("flame: a pack switched off there is disabled here", Ids(game) == "a code c b" && !game.Mods.Single(m => m.Id == "b").Enabled && game.Mods.Count(m => m.Enabled) == 3, Ids(game));
            Arrange(game);
            Check("flame: and its files are gone from the game", !Directory.Exists(Path.Combine(folder, @"flame\resources\b")) && Packs(folder) == "a;c;Mine", Packs(folder));
            game.SetEnabled(game.Mods.ToList());
            Check("flame: it can be enabled again", Packs(folder) == "a;c;b;Mine", Packs(folder));
            File.Delete(config);
            game = new Game(folder, loader);
            Check("flame: without its file nothing is switched off", game.Mods.All(m => m.Enabled) && game.Plan().Step == LoaderStep.Automatic);
            Arrange(game);
            Check("flame: the packs are named again", Packs(folder) == "a;c;b" && game.Plan().Step == LoaderStep.None, Packs(folder));
        }

        static void Descriptions() {
            string folder = NewGame();
            var game = new Game(folder, loader);
            const string pack = "resources/Data/a.png";
            Action<string, string, string, string[]> refuse = (what, key, more, files) => Refused("mod.json: " + what, key, () => Archive.Unpack(Zip("bad", new object[] { "mod.json", Json("bad", more), pack, "x" }.Concat(files).ToArray()), Path.Combine(work, "bad " + ++number)));
            foreach (string path in new[] { "../readme.txt", "C:/readme.txt", "docs/run.exe", "docs/readme.js", "docs", "https://example.org/readme.html", "a|b.txt" })
                refuse("the readme \"" + path + "\"", "archive.manifest_field", ", \"readme\": \"" + path + "\"", new string[0]);
            refuse("a readme that is not there", "archive.no_readme", ", \"readme\": \"docs/readme.md\"", new string[0]);
            refuse("a license that is no text", "archive.manifest_field", ", \"license\": 3", new string[0]);
            var mod = Add(game, Zip("full", "mod.json", Json("full", ", \"author\": \"Somebody\", \"license\": \"MIT\", \"website\": \"https://example.org/a b\", \"readme\": \"docs/guide.md\", \"unknown\": {\"x\": 1}"),
                pack, "x", "docs/guide.md", "guide", "readme.txt", "the other one"));
            Check("mod.json: the optional fields are read", mod.Info.License == "MIT" && mod.Info.Link == "https://example.org/a%20b" && mod.Readme == Path.Combine(mod.Folder, @"docs\guide.md"), mod.Readme);
            File.Delete(mod.Readme);
            Refused("mod.json: a readme deleted since is named", "mods.no_file", () => Game.ShowReadme(mod));
            foreach (string site in new[] { "file:///C:/Windows/notepad.exe", "C:\\\\Windows\\\\notepad.exe", "example.org", "javascript:alert(1)", "" })
                Check("mod.json: a browser is not sent to \"" + site + "\"", Manifest.Parse(Json("x", ", \"website\": \"" + site + "\"")).Link == null);
            mod = Add(game, Zip("small", "mod.json", Json("small"), pack, "x"));
            Check("mod.json: four fields are enough", mod.Readme == null && mod.Info.Link == null && mod.Info.Author == "" && mod.Info.License == "");
            // without mod.json
            mod = Add(game, Zip("Old Pack", "Old/Pack/Data/a.png", "x", "Old/ReadMe.TXT", "hello", "Old/Pack/resource.toml",
                "[resource]\nname = \"Better things\"\nversion = \"2.1\"\nauthors = \"One;Two\"\ndescription = \"\"\"\nFirst line\nsecond\n\"\"\"\n", "other/readme.md", "not this"));
            Check("old pack: described by its resource.toml", mod.Name == "Pack" && mod.Info.Version == "2.1" && mod.Info.Author == "One, Two" && mod.Info.Description == "First line\nsecond", mod.Info.Author + "|" + mod.Info.Description);
            Check("old pack: the readme beside it is kept", mod.Readme != null && File.ReadAllText(mod.Readme) == "hello", mod.Readme);
            mod = Add(game, Zip("module", "some/alpha.dll", Module("alpha"), "some/README.md", "about"));
            Check("old module: its readme is found", mod.Id == "alpha" && mod.Readme != null && File.ReadAllText(mod.Readme) == "about");
            var again = new Game(folder, loader).Mods.Single(m => m.Id == "pack");
            Check("old pack: the same after the next start", again.Info.Author == "One, Two" && again.Readme != null);
        }

        // Made-up shops: two keys stand for HKEY_LOCAL_MACHINE and HKEY_CURRENT_USER, folders for Steam and its libraries.
        static void Detection() {
            string name = @"SOFTWARE\FlameModManagerTest-" + Guid.NewGuid().ToString("N");
            const string uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\";
            int computers = 0;
            // what is found on a computer with these entries: key, value, text ... A key that begins with "user:" is the user's
            Func<string[], List<string>> find = entries => {
                string computer = name + "-" + ++computers;
                try {
                    using (var machine = Registry.CurrentUser.CreateSubKey(computer + @"\machine")) using (var user = Registry.CurrentUser.CreateSubKey(computer + @"\user")) {
                        for (int i = 0; i < entries.Length; i += 3) {
                            bool users = entries[i].StartsWith("user:");
                            using (var key = (users ? user : machine).CreateSubKey(users ? entries[i].Substring(5) : entries[i])) key.SetValue(entries[i + 1], entries[i + 2]);
                        }
                        return Game.Find(new[] { machine, machine, user });
                    }
                } finally { Registry.CurrentUser.DeleteSubKeyTree(computer, false); }
            };
            Action<string, List<string>, string[]> expect = (what, seen, wanted) => Check("detection: " + what, seen.OrderBy(f => f, StringComparer.Ordinal).SequenceEqual(wanted.OrderBy(f => f, StringComparer.Ordinal)), string.Join(" ; ", seen));
            Action<string> makeGame = folder => { Write(folder, Game.Executable, "the game"); Write(folder, @"Data\a.txt", "x"); };
            Func<string, string> quoted = path => "\"" + path.Replace("\\", "\\\\") + "\"";
            Action<string, string> manifest = (library, installed) => Write(library, @"steamapps\appmanifest_2616460.acf", "\"AppState\"\n{\n\t\"appid\"\t\t\"2616460\"\n\t\"name\"\t\t\"Dungeon Keeper\u2122 2\"\n\t\"installdir\"\t\t\"" + installed + "\"\n}\n");
            Action<string, string[]> libraries = (steam, all) => Write(steam, @"steamapps\libraryfolders.vdf", "\"libraryfolders\"\n{\n" + string.Concat(all.Select((l, i) => "\t\"" + i + "\"\n\t{\n\t\t\"path\"\t\t" + quoted(l)
                + "\n\t\t\"label\"\t\t\"\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"2616460\"\t\t\"0\"\n\t\t}\n\t}\n")) + "}\n");
            string main = Path.Combine(work, "Steam (x86)"), second = Path.Combine(work, "SteamLibrary"), third = Path.Combine(work, "\u0418\u0433\u0440\u044B \u00FC"), empty = Path.Combine(work, "Empty"), gone = Path.Combine(work, "Unplugged");
            string inMain = Path.Combine(main, @"steamapps\common\Dungeon Keeper 2"), inSecond = Path.Combine(second, @"steamapps\common\Dungeon Keeper 2"), inThird = Path.Combine(third, @"steamapps\common\DK2");
            string gog = Path.Combine(work, @"GOG Games\Dungeon Keeper 2"), other = Path.Combine(work, @"GOG Games\Another game");
            Directory.CreateDirectory(other);
            Directory.CreateDirectory(Path.Combine(empty, "steamapps"));
            foreach (string folder in new[] { inMain, inSecond, inThird, gog }) makeGame(folder);
            libraries(main, new[] { main, second, third, empty, gone });
            manifest(second, "Dungeon Keeper 2");
            string[] steamEntry = { @"SOFTWARE\Valve\Steam", "InstallPath", main };
            string[] gogEntry = { @"SOFTWARE\GOG.com\Games\1207658959", "path", gog };
            string[] otherEntry = { @"SOFTWARE\GOG.com\Games\1440151285", "path", other };

            expect("a computer without a shop", find(new string[0]), new string[0]);
            expect("Steam: a game in another library; a folder without Steam's entry for the game is not taken", find(steamEntry), new[] { inSecond });
            manifest(main, "Dungeon Keeper 2");
            manifest(third, "DK2");
            expect("Steam: games in several libraries, one with letters of another alphabet", find(steamEntry), new[] { inMain, inSecond, inThird });
            expect("Steam: known only from the user's entry, in small letters with slashes", find(new[] { "user:SOFTWARE\\Valve\\Steam", "SteamPath", main.Replace('\\', '/').ToLowerInvariant() }).Select(f => f.ToLowerInvariant()).ToList(),
                new[] { inMain, inSecond, inThird }.Select(f => f.ToLowerInvariant()).ToArray());
            expect("GOG: the game beside another one", find(gogEntry.Concat(otherEntry).ToArray()), new[] { gog });
            expect("GOG: only the entry for uninstalling is left", find(new[] { uninstall + "1207658959_is1", "InstallLocation", gog + "\\" }), new[] { gog });
            string[] everything = steamEntry.Concat(gogEntry).Concat(otherEntry).Concat(new[] { uninstall + "1207658959_is1", "InstallLocation", gog + "\\", uninstall + "Steam App 2616460", "InstallLocation", inSecond.ToUpperInvariant(),
                "user:SOFTWARE\\Valve\\Steam", "SteamPath", main.Replace('\\', '/').ToLowerInvariant() }).ToArray();
            expect("both shops, everything registered several times: each game once", find(everything).Select(f => f.ToLowerInvariant()).ToList(), new[] { inMain, inSecond, inThird, gog }.Select(f => f.ToLowerInvariant()).ToArray());
            File.Delete(Path.Combine(main, @"steamapps\libraryfolders.vdf"));
            expect("Steam: without the list of libraries, its own folder and the entry for uninstalling", find(steamEntry.Concat(new[] { uninstall + "Steam App 2616460", "InstallLocation", inThird }).ToArray()), new[] { inMain, inThird });
            Write(main, @"steamapps\libraryfolders.vdf", "\"path\" \"a|b<>\" \"path\" \"relative\" \"path\" \"\" \"path\" \"" + second.Replace("\\", "\\\\"));
            manifest(main, "..|..");
            expect("damaged files and entries without sense are passed over", find(steamEntry.Concat(new[] { @"SOFTWARE\GOG.com\Games\1", "path", "x:|", @"SOFTWARE\GOG.com\Games\2", "path", "", @"SOFTWARE\GOG.com\Games\3", "path", "relative", @"SOFTWARE\GOG.com\Games\4", "path", gone }).Concat(gogEntry).ToArray()), new[] { gog });
            File.Delete(Path.Combine(gog, Game.Executable));
            expect("a game deleted without the shop", find(gogEntry), new string[0]);
            var before = Snapshot(work);
            find(everything);
            Check("detection: nothing is written", before.Count == Snapshot(work).Count && Snapshot(work).All(f => before.ContainsKey(f.Key) && before[f.Key] == f.Value));
        }

        // Every text the program asks for exists, and every text that exists is asked for.
        static void TextKeys() {
            var known = new HashSet<string>(Texts.Keys);
            string source = string.Join("\n", Directory.GetFiles(sources, "*.cs").Select(File.ReadAllText));
            var used = new HashSet<string>(Regex.Matches(source, "\"([a-z]+\\.[a-z_]+)\"").Cast<Match>().Select(m => m.Groups[1].Value).Where(k => known.Contains(k) || Regex.IsMatch(k, "^(" + string.Join("|", known.Select(n => n.Split('.')[0]).Distinct()) + ")\\.")));
            used.RemoveWhere(k => k.EndsWith(".dll") || k.EndsWith(".json"));
            Check("texts: none is missing", used.All(known.Contains), string.Join(", ", used.Where(k => !known.Contains(k))));
            Check("texts: none is unused", known.All(used.Contains), string.Join(", ", known.Where(k => !used.Contains(k))));
        }

        static void Translations() {
            string folder = Path.Combine(work, "text");
            Directory.CreateDirectory(folder);
            string kept = Texts.Folder;
            Texts.Folder = folder;
            File.WriteAllText(Path.Combine(folder, "xx.toml"), "[language]\nname = \"Test\"\n[mods]\nname = \"ÄÖÜ \\\"x\\\"\"\nversion = \"\"\n[install]\nquestion = \"no names\"\nby = \"{author}!\"\n", new UTF8Encoding(false));
            Texts.Load("xx");
            Check("texts: a translation is used", Texts.Get("mods.name") == "ÄÖÜ \"x\"" && Texts.Get("install.by", "author", "{version}") == "{version}!");
            Check("texts: an empty or missing one is English", Texts.Get("mods.version") == "Version" && Texts.Get("mods.status") == "Status");
            Check("texts: one that loses a name is English", Texts.Get("install.question", "mod", "A") == "Install A?");
            Check("texts: the language names itself", Texts.Languages().Single().Value == "Test");
            File.WriteAllBytes(Path.Combine(folder, "yy.toml"), new byte[] { 0x5B, 0xFF, 0xFE });
            Texts.Load("yy");
            Check("texts: a broken file does no harm", Texts.Get("mods.name") == "Mod");
            Texts.Folder = kept;
            Texts.Load("en");
        }

        static void CopyFolder(string from, string to) {
            foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) {
                string target = Path.Combine(to, file.Substring(from.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
            }
        }

        static int Main(string[] args) {
            if (Path.GetFileName(Process.GetCurrentProcess().MainModule.FileName).Equals(Game.Executable, StringComparison.OrdinalIgnoreCase)) {
                File.WriteAllText("told.txt", Environment.CurrentDirectory + "|" + string.Join(" ", args));
                return 0;
            }
            if (args.Length > 1 && args[0] == "-echo") { File.WriteAllText(args[1], string.Join("|", args.Skip(2))); return 0; }
            string settings = Environment.GetEnvironmentVariable("FLAME_MOD_SETTINGS");
            if (settings != null) return AsConfigurator(settings);
            if (args.Length != 2 || !Directory.Exists(args[0])) { Console.WriteLine("Which fixtures? See the head of ManagerTest.cs."); return 2; }
            fixtures = Path.GetFullPath(args[0]);
            loader = Path.Combine(fixtures, "loader");
            sources = args[1];
            string all = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-work");
            if (Directory.Exists(all)) Directory.Delete(all, true);
            Texts.Load("en");
            var tests = new List<KeyValuePair<string, Action>>();
            foreach (Action test in new Action[] { WholeWay, LoaderByItself, InstalledByHand, LoaderUpdate, Conflicts, Summary, Archives, Updates, OtherFlame, Configurators, Order, FlamesSettings, Descriptions, FileInUse, GameRunning, Starting, OpenedByTheGame, ByShortcut, Detection, TextKeys }) tests.Add(new KeyValuePair<string, Action>(test.Method.Name, test));
            for (int i = 0; i < 7; ++i) { int w = i; tests.Add(new KeyValuePair<string, Action>("CutOff " + w, () => CutOff(w))); }
            Action<KeyValuePair<string, Action>> run = test => {
                work = Path.Combine(all, test.Key);
                Directory.CreateDirectory(work);
                number = 0;
                try { test.Value(); } catch (Exception e) { Check(test.Key, false, e); }
                Game.CutHere = null;
                Console.WriteLine("done    " + test.Key);
            };
            Parallel.ForEach(tests, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(6, Environment.ProcessorCount) }, run);
            run(new KeyValuePair<string, Action>("Translations", Translations));   // changes the language of the whole program
            Console.WriteLine(checks + " checks, " + failed + " failed");
            if (failed == 0) Directory.Delete(all, true);
            return failed == 0 ? 0 : 1;
        }
    }
}
