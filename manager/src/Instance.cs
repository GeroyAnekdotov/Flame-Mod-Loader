// One window. DKII-DX.exe opens this program at every plain start of the game, and so may the player: whoever comes second tells
// the window that is open already which game it is about, and ends.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace FlameModManager {

    /// <summary>What the program was started with: FlameModManager.exe [-from-game number | -start] [folder of the game [options for the game]]</summary>
    public class Call {
        public int Starter;             // the process of the game that has started this program and is about to end, or 0
        public string Folder = "";
        public bool Start;              // of the shortcut: start the game, and open the window only if that is impossible
        public string Reason = "";      // why it is impossible, for the window
        public string Options = "";     // what the game itself was started with, for example by a shortcut; "Start Game" passes it on

        public static Call Read(string[] args) {
            var call = new Call();
            int next = 0;
            if (args.Length > 1 && args[0] == "-from-game" && int.TryParse(args[1], out call.Starter)) next = 2;
            else if (args.Length > 1 && args[0] == "-start") { call.Start = true; next = 1; }
            if (args.Length > next && Game.IsGame(args[next])) {
                call.Folder = Path.GetFullPath(args[next]).TrimEnd('\\');
                call.Options = string.Join(" ", args.Skip(next + 1).Select(Quoted));
            } else if (call.Start) call.Folder = args[next];   // a game that is gone: said instead of the start
            return call;
        }
        /// <summary>One argument, written so that a program reads it as one again.</summary>
        public static string Quoted(string argument) {
            if (argument != "" && argument.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return argument;
            var text = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char c in argument) {
                if (c == '"') text.Append('\\', backslashes + 1);   // those in front of a quotation mark count twice
                backslashes = c == '\\' ? backslashes + 1 : 0;
                text.Append(c);
            }
            return text.Append('\\', backslashes).Append('"').ToString();
        }

        /// <summary>The game that has started this program ends by itself. Until then it would count as running.</summary>
        public void WaitForStarter() {
            if (Starter == 0) return;
            try { using (var process = Process.GetProcessById(Starter)) process.WaitForExit(5000); }
            catch (ArgumentException) { } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        }
    }

    public sealed class Instance : IDisposable {
        readonly string name;
        readonly Mutex mutex;
        volatile bool closed;

        Instance(string name, Mutex mutex) { this.name = name; this.mutex = mutex; }

        // for this player on this desktop, with the rights of an administrator or without
        static string Name { get { return "FlameModManager-" + Process.GetCurrentProcess().SessionId + "-" + Player.Value; } }
        static SecurityIdentifier Player { get { using (var identity = WindowsIdentity.GetCurrent()) return identity.User; } }

        /// <summary>Makes this program the one that has the window. Null: another one has it and was told about the call. If the call is a start
        /// and that window is not about the same game, "own" says that it is left to this program.</summary>
        public static Instance Claim(Call call, out bool own) { return Claim(call, Name, out own); }
        public static Instance Claim(Call call, string name, out bool own) {
            own = false;
            var end = DateTime.UtcNow.AddSeconds(5);
            while (true) {
                var mutex = Make(name);
                if (mutex != null) return new Instance(name, mutex);
                int answer = Tell(name, call);
                if (answer != Nobody) { own = answer == NotMine; return null; }
                if (DateTime.UtcNow > end) return new Instance(name, null);   // it does not answer: better two windows than none
                Thread.Sleep(50);                                             // it is beginning or ending just now
            }
        }
        static Mutex Make(string name) {
            var security = new MutexSecurity();
            security.AddAccessRule(new MutexAccessRule(Player, MutexRights.FullControl, AccessControlType.Allow));
            bool made;
            try {
                var mutex = new Mutex(false, @"Local\" + name, out made, security);
                if (made) return mutex;
                mutex.Dispose();
            } catch (UnauthorizedAccessException) { }
            return null;
        }

        const int Nobody = -1, Mine = 1, NotMine = 2;
        static int Tell(string name, Call call) {
            try {
                using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut)) {
                    pipe.Connect(250);
                    uint server;
                    if (GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out server)) AllowSetForegroundWindow(server);
                    var writer = new BinaryWriter(pipe, Encoding.UTF8);
                    writer.Write(call.Folder);
                    writer.Write(call.Options);
                    writer.Write(call.Start);
                    writer.Write(call.Reason);
                    writer.Flush();
                    return pipe.ReadByte();   // Nobody, if the window has just been closed
                }
            } catch (TimeoutException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return Nobody;
        }

        /// <summary>From now on "called" hears about every later start of this program, on a thread of its own. It says whether it takes the call.</summary>
        public void Listen(Func<Call, bool> called) {
            if (mutex == null) return;
            new Thread(() => {
                while (!closed) {
                    try {
                        var security = new PipeSecurity();
                        security.AddAccessRule(new PipeAccessRule(Player, PipeAccessRights.FullControl, AccessControlType.Allow));
                        using (var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, security)) {
                            pipe.WaitForConnection();
                            var reader = new BinaryReader(pipe, Encoding.UTF8);
                            var call = new Call { Folder = reader.ReadString(), Options = reader.ReadString(), Start = reader.ReadBoolean(), Reason = reader.ReadString() };
                            if (closed) return;
                            pipe.WriteByte((byte) (called(call) ? Mine : NotMine));
                            pipe.WaitForPipeDrain();
                        }
                    } catch (IOException) { Thread.Sleep(50); }   // the other side has gone, or the name is still taken
                    catch (UnauthorizedAccessException) { return; }
                    catch (InvalidOperationException) { return; }   // the window is gone
                }
            }) { IsBackground = true }.Start();
        }

        public void Dispose() {
            closed = true;
            if (mutex != null) mutex.Dispose();
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint id);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint process);
    }
}
