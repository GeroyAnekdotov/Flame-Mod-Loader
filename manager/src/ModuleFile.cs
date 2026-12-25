// What a module says about itself, read from the bytes of its DLL. Nothing of a mod is ever run or loaded here.
// The structures are those of flame_module.h, module interface 3.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace FlameModManager {

    /// <summary>The build of the loader a module has to fit, read from flame\Flame.dll.</summary>
    public class LoaderBuild {
        public uint Interface;
        public string Revision, Hash;

        public static LoaderBuild Read(string flameDll) {
            if (!File.Exists(flameDll)) return null;
            try {
                var image = new PeImage(File.ReadAllBytes(flameDll));
                uint at;
                if (!image.Exports.TryGetValue("_flame_modules", out at)) return null;   // a Flame without modules
                return new LoaderBuild { Interface = image.U32(at), Revision = image.Pointed(at + 8, 64), Hash = image.Pointed(at + 12, 64) };
            } catch (BadImageFormatException) { return null; }
        }
    }

    public class ModuleFile {
        // the compilers of Visual Studio 2022, as FLAME_MSC_VER_MIN and FLAME_MSC_VER_MAX in flame_module.h
        const uint CompilerMin = 1930, CompilerMax = 1944;
        public const int Most = 32;   // FLAME_MODULE_MAX

        public string Name;       // of the file
        public string Id, Version, Revision, Hash;
        public uint Interface, Compiler;
        public string Damage;     // why it is no module at all, or null
        public List<string> Replaces = new List<string>();   // decorated names of the game's functions

        public static ModuleFile Read(string path) {
            var m = new ModuleFile { Name = Path.GetFileName(path) };
            try {
                var image = new PeImage(File.ReadAllBytes(path));
                uint at;
                if (!image.Exports.TryGetValue("flame_module", out at)) {
                    m.Damage = Texts.Get("module.not_a_module", "file", m.Name);
                    return m;
                }
                m.Interface = image.U32(at);
                m.Compiler = image.U32(at + 4);
                m.Revision = image.Pointed(at + 8, 64);
                m.Hash = image.Pointed(at + 12, 64);
                m.Id = image.Pointed(at + 16, 64);
                m.Version = image.Pointed(at + 20, 64);
                if (!Manifest.ValidId(m.Id)) m.Damage = Texts.Get("module.damaged", "file", m.Name);
                foreach (string name in image.Exports.Keys) if (name != "flame_module") m.Replaces.Add(name);
                m.Replaces.Sort(StringComparer.Ordinal);
            } catch (BadImageFormatException) {
                m.Damage = Texts.Get("module.damaged", "file", m.Name);
            }
            return m;
        }

        /// <summary>Why this module cannot run with that loader, or null.</summary>
        public string Misfit(LoaderBuild loader) {
            if (Damage != null) return Damage;
            if (loader == null) return null;
            if (Interface != loader.Interface || Revision != loader.Revision || Hash != loader.Hash)
                return Texts.Get("module.other_loader", "file", Name);
            if (Compiler < CompilerMin || Compiler > CompilerMax) return Texts.Get("module.other_compiler", "file", Name);
            return null;
        }

        [DllImport("dbghelp.dll", CharSet = CharSet.Ansi)]
        static extern uint UnDecorateSymbolName(string name, StringBuilder output, int size, uint flags);

        /// <summary>dk2::AABB::contains for ?contains@AABB@dk2@@...</summary>
        public static string Readable(string decorated) {
            var output = new StringBuilder(1024);
            return UnDecorateSymbolName(decorated, output, output.Capacity, 0x1000) != 0 ? output.ToString() : decorated;   // the name only
        }
    }

    /// <summary>A 32-bit DLL as a file: its exports, and what its pointers point to.</summary>
    class PeImage {
        readonly byte[] data;
        readonly uint imageBase;
        readonly List<uint[]> sections = new List<uint[]>();   // address, size in the file, place in the file
        public readonly Dictionary<string, uint> Exports = new Dictionary<string, uint>(StringComparer.Ordinal);

        public PeImage(byte[] bytes) {
            data = bytes;
            uint nt = Raw32(0x3C);
            if (Raw16(0) != 0x5A4D || Raw32(nt) != 0x4550 || Raw16(nt + 4) != 0x14C || Raw16(nt + 24) != 0x10B) throw new BadImageFormatException();
            imageBase = Raw32(nt + 24 + 28);
            uint table = nt + 24 + Raw16(nt + 20);
            for (uint i = 0; i < Raw16(nt + 6); ++i)
                sections.Add(new[] { Raw32(table + i * 40 + 12), Raw32(table + i * 40 + 16), Raw32(table + i * 40 + 20) });
            uint directory = Raw32(nt + 24 + 96);
            if (directory == 0) return;
            uint count = U32(directory + 24), functions = U32(directory + 28), names = U32(directory + 32), ordinals = U32(directory + 36);
            if (count > 65536) throw new BadImageFormatException();
            for (uint i = 0; i < count; ++i)
                Exports[String(U32(names + i * 4), 4096)] = U32(functions + 4u * Raw16(Place(ordinals + i * 2)));
        }

        uint Raw16(uint at) { return At(at) | (uint) At(at + 1) << 8; }
        uint Raw32(uint at) { return Raw16(at) | Raw16(at + 2) << 16; }
        byte At(uint at) {
            if (at >= data.Length) throw new BadImageFormatException();
            return data[at];
        }
        uint Place(uint address) {
            foreach (uint[] s in sections) if (address >= s[0] && address - s[0] < s[1]) return address - s[0] + s[2];
            throw new BadImageFormatException();
        }
        public uint U32(uint address) { return Raw32(Place(address)); }
        public string String(uint address, int most) {
            var text = new StringBuilder();
            for (uint at = Place(address); At(at) != 0; ++at) {
                if (text.Length == most) throw new BadImageFormatException();
                text.Append((char) data[at]);
            }
            return text.ToString();
        }
        /// <summary>The text a pointer at this address points to. In the file it holds the address for the preferred base.</summary>
        public string Pointed(uint address, int most) {
            uint pointer = U32(address);
            if (pointer < imageBase) throw new BadImageFormatException();
            return String(pointer - imageBase, most);
        }
    }
}
