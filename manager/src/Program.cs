using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("Flame Mod Manager")]
[assembly: AssemblyProduct("Flame Mod Manager")]
[assembly: AssemblyCopyright("Copyright (c) 2026 the authors of the Flame Mod Loader. MIT licence")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace FlameModManager {

    /// <summary>What the manager remembers for the player, in %APPDATA%\FlameModManager. Nothing depends on it.</summary>
    public class Settings {
        static readonly string File = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"FlameModManager\settings.json");
        public List<string> Folders = new List<string>();   // the last one used first
        public string Open = "";                            // the game to open at the start; none after "Remove everything"
        public string Language = "";
        public int Details = 30;                            // how much of the window the description below the list takes, in percent

        public static Settings Load() {
            try { return new JavaScriptSerializer().Deserialize<Settings>(System.IO.File.ReadAllText(File)) ?? new Settings(); }
            catch (Exception e) {
                if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException) return new Settings();
                throw;
            }
        }
        public void Remember(string folder) {
            Open = folder;
            Folders = new[] { folder }.Concat(Folders.Where(f => !f.Equals(folder, StringComparison.OrdinalIgnoreCase))).Take(10).ToList();
            Save();
        }
        public void Save() {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(File));
                System.IO.File.WriteAllText(File, new JavaScriptSerializer().Serialize(this));
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static class Program {
        /// <summary>FlameModManager.exe [folder of the game]. The game itself also says that it is the one who calls; see Call.</summary>
        [STAThread]
        static void Main(string[] args) {
            var call = Call.Read(args);
            call.WaitForStarter();
            var settings = Settings.Load();
            Texts.Load(settings.Language);
            string package = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "loader");
            bool own;
            using (var instance = Instance.Claim(call, out own)) {
                if (instance == null && !own) return;   // the window that is open already has taken the call
                if (call.Start) {
                    call = Shortcut.Start(call, package, Application.ExecutablePath);
                    if (call == null) return;
                    if (instance == null) { using (Instance.Claim(call, out own)) return; }   // the window that is open says why
                }
                if (call.Folder != "") settings.Remember(call.Folder);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var form = new MainForm(settings, package, call);
                form.Load += (s, e) => instance.Listen(later => (bool) form.Invoke((Func<bool>) (() => form.Called(later))));
                Application.Run(form);
            }
        }
    }
}
