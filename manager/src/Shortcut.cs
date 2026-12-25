// The shortcut on the desktop, and the start it makes: the game with its enabled mods, without a window of this program.
//
// It leads to this program and not to DKII-DX.exe, because that would start without the checks of "Start Game", or open this program.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace FlameModManager {

    public static class Shortcut {
        const string Name = "Dungeon Keeper II with mods";

        public static string Arguments(string folder) { return "-start " + Call.Quoted(folder); }

        /// <summary>Makes the shortcut in this folder, the desktop, and returns its file. The one there is for this game is made again; every other
        /// file with that name stays.</summary>
        public static string Create(string desktop, string program, string folder) {
            string file = null;
            for (int i = 1; file == null; ++i) {
                string next = Path.Combine(desktop, Name + (i == 1 ? "" : " (" + i + ")") + ".lnk");
                if (!File.Exists(next) || IsFor(next, folder)) file = next;
            }
            var link = (IShellLinkW) new ShellLink();
            try {
                link.SetPath(program);
                link.SetArguments(Arguments(folder));
                link.SetWorkingDirectory(folder);
                link.SetIconLocation(Path.Combine(folder, Game.Executable), 0);   // the game's own icon, taken from the player's own file
                link.SetDescription(Name);
                ((IPersistFile) link).Save(file, true);
            } finally { Marshal.FinalReleaseComObject(link); }
            return file;
        }

        static bool IsFor(string file, string folder) {
            string program, arguments, icon;
            return Read(file, out program, out arguments, out icon) && Path.GetFileName(program).Equals("FlameModManager.exe", StringComparison.OrdinalIgnoreCase)
                && arguments.Equals(Arguments(folder), StringComparison.OrdinalIgnoreCase);
        }
        public static bool Read(string file, out string program, out string arguments, out string icon) {
            program = arguments = icon = "";
            var link = (IShellLinkW) new ShellLink();
            try {
                ((IPersistFile) link).Load(file, 0);
                var text = new StringBuilder(4096);
                int number;
                link.GetPath(text, text.Capacity, IntPtr.Zero, 0);
                program = text.ToString();
                link.GetArguments(text, text.Capacity);
                arguments = text.ToString();
                link.GetIconLocation(text, text.Capacity, out number);
                icon = text + "," + number;
                return true;
            } catch (COMException) { return false; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
            finally { Marshal.FinalReleaseComObject(link); }
        }

        /// <summary>What "Start Game" does, as far as it needs no answer of the player. Null: the game was started. Otherwise what the window has
        /// to be opened with: the game, and the reason why it was not started, unless the window asks about that by itself.</summary>
        public static Call Start(Call call, string package, string program) {
            try {
                var game = new Game(call.Folder, package);
                // the window would install the loader into the game again, but it may have been removed on purpose
                if (game.Status == LoaderStatus.Missing && !game.Unfinished) return new Call { Reason = Texts.Get("shortcut.no_loader", "folder", game.Folder) };
                game.FollowFlame();
                for (int step = 0; step < 3; ++step) {
                    var plan = game.Plan();
                    if (plan.Step == LoaderStep.Repair || plan.Step == LoaderStep.FinishRemoval) return new Call { Folder = call.Folder };
                    if (plan.Step != LoaderStep.Automatic) break;   // an update can wait: the loader that is there and its mods fit each other
                    var unfit = game.CarryOut(plan);
                    if (unfit.Count > 0) return Blocked(call, Texts.Get("loader.disabled_by_update", "mods", string.Join(Environment.NewLine, unfit.ConvertAll(m => "  - " + m.Name))));
                }
                game.TellWhereWeAre(program);
                using (game.Start(call.Options)) { }
                return null;
            }
            catch (ModError e) { return Blocked(call, e.Message); }
            catch (System.ComponentModel.Win32Exception e) { return e.NativeErrorCode == 1223 ? null : Blocked(call, Texts.Get("start.failed", "reason", e.Message)); }   // 1223: the player said no to Windows
            catch (IOException e) { return Blocked(call, e.Message); }
            catch (UnauthorizedAccessException e) { return Blocked(call, e.Message); }
        }
        static Call Blocked(Call call, string reason) {
            return new Call { Folder = Game.IsGame(call.Folder) ? call.Folder : "", Reason = Texts.Get("shortcut.blocked", "reason", reason) };
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr data, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int command);
            void SetShowCmd(int command);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string file, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string file, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }
    }
}
