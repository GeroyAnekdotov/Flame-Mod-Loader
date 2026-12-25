//
// Module seam: the DLLs of flame\modules are loaded next to Flame.dll and bound like it.
//
// Two passes. inspect() reads what every module declares - its descriptor, its options, as export
// names the game functions it replaces, and what it imports - and refuses the whole set on any error,
// before a module has run and before anything was patched. load() then loads, binds and applies.
// A change of memory that Windows refuses ends the loading: the process does not go on with part
// of a set of modules.
//

#include "modules.h"

#include <algorithm>
#include <cstdarg>
#include <cstdio>
#include <cstring>
#include <fstream>

#include "flame_module.h"
#include "logging.h"

namespace {

    const char *const kDir = "flame\\modules\\";

    struct Claim {
        std::string name;             // decorated name: the export of the module and the symbol of DKII
        uint32_t rva = 0;             // of the replacement in the module
        const Symbol *sym = nullptr;
        uint8_t *flameSite = nullptr; // where Flame's own implementation is redirected, if it has one
    };

    struct Module {
        std::string file;
        std::string id;
        std::string version;
        uint32_t infoRva = 0;
        std::vector<Claim> claims;
        HMODULE base = nullptr;
        std::vector<std::string> gameImports;   // what inspect() found it imports from DKII.dll
        std::map<std::string, void *> imports;  // name -> import slot, DKII.dll only
    };

    std::vector<Module> g_modules;  // in module order once inspected
    std::map<std::string, const Symbol *> g_symByName;
    const std::map<std::string, void *> *g_flameExports = nullptr;
    FlameModuleSeam *g_seam = nullptr;  // exported by Flame.dll
    Module *g_loading = nullptr;
    text::Line g_errors;
    std::vector<std::string> g_files;  // every DLL of flame\modules, as found

    std::vector<FlameLoadedModule> g_loaded;
    std::vector<FlameReplacement> g_replacements;

    // One reason why the set of modules cannot be loaded: a text of text\en.toml by its key.
    void fail(const char *key, const std::vector<text::Arg> &args = {}) {
        text::Line reason = text::line(key, args);
        loader::log::err("module: %s", reason.english.c_str());
        g_errors += reason;
        g_errors += "\n\n";
    }

    using text::fromSystem;
    using text::hex8;
    using text::number;

    // applying: replacements are being written, so a failure leaves the game partly patched in memory
    bool refused(bool applying = false) {
        if(writeFailure()) fail("modules.write_refused", writeFailureArgs());
        if(g_errors.empty()) return false;
        g_errors += text::line(applying ? "modules.partly_patched" : "modules.nothing_applied");
        showRefusal(text::line("modules.title"), g_errors);
        return true;
    }

    // A module is loaded by its full path, so that the system's search order for DLLs has no say.
    std::string modulePath(const std::string &file) {
        char path[MAX_PATH];
        DWORD length = GetFullPathNameA((kDir + file).c_str(), sizeof(path), path, NULL);
        return length && length < sizeof(path) ? path : kDir + file;
    }

    IMAGE_NT_HEADERS *ntOf(HMODULE mod) {
        return (IMAGE_NT_HEADERS *) (((IMAGE_DOS_HEADER *) mod)->e_lfanew + (std::byte *) mod);
    }

    // A string the descriptor points to must lie in the module's own image.
    bool imageString(HMODULE mod, const char *p, size_t maxLen, std::string &out) {
        auto *begin = (const char *) mod;
        auto *end = begin + ntOf(mod)->OptionalHeader.SizeOfImage;
        if(p < begin || p >= end) return false;
        const char *e = p;
        while(e < end && *e && size_t(e - p) <= maxLen) ++e;
        if(e == end || *e) return false;
        out.assign(p, e);
        return true;
    }

    bool validId(const std::string &id) {
        if(id.empty() || id.size() > FLAME_MODULE_ID_MAX) return false;
        return std::all_of(id.begin(), id.end(), [](char c) {
            return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.';
        });
    }

    // The options a module declares become keys of [modules.<id>] in Flame's configuration file.
    // The id is unique among the modules, so two modules cannot share a key; here: no key twice in one.
    bool inspectOptions(HMODULE mod, const FlameModuleInfo *info, const std::string &f) {
        if(info->option_count == 0) return true;
        auto *begin = (const std::byte *) mod;
        auto *end = begin + ntOf(mod)->OptionalHeader.SizeOfImage;
        auto *first = (const std::byte *) info->options;
        if(info->option_count > FLAME_OPTION_MAX || first < begin || first > end
           || size_t(end - first) < info->option_count * sizeof(FlameOptionDecl)) {
            fail("modules.options_malformed", {{"file", f}, {"max", number(FLAME_OPTION_MAX)}});
            return false;
        }
        std::vector<std::string> names;
        for(uint32_t i = 0; i < info->option_count; ++i) {
            const FlameOptionDecl &o = info->options[i];
            std::string name, text;
            bool named = imageString(mod, o.name, FLAME_OPTION_NAME_MAX, name) && !name.empty()
                && std::all_of(name.begin(), name.end(), [](char c) {
                       return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                   });
            if(!named) {
                fail("modules.option_name", {{"file", f}, {"max", number(FLAME_OPTION_NAME_MAX)}});
                return false;
            }
            bool typed = o.type == FLAME_OPTION_BOOL ? (o.default_int == 0 || o.default_int == 1)
                       : o.type == FLAME_OPTION_INT || o.type == FLAME_OPTION_FLOAT ? true
                       : o.type == FLAME_OPTION_TEXT ? imageString(mod, o.default_text, FLAME_OPTION_TEXT_MAX, text)
                       : false;
            if(!typed || (o.help && !imageString(mod, o.help, 1024, text))) {
                fail("modules.option_malformed", {{"file", f}, {"option", name}});
                return false;
            }
            if(std::find(names.begin(), names.end(), name) != names.end()) {
                fail("modules.option_twice", {{"file", f}, {"option", name}});
                return false;
            }
            names.push_back(name);
        }
        return true;
    }

    // What a module imports, read from its file image without running it. From the game: only symbols
    // of Flame's map, by name. From Flame.dll: only the game functions and data Flame implements.
    // Nothing from the loader or from another module. The system's own DLLs are left to Windows.
    bool inspectImports(HMODULE mod, Module &m) {
        const std::string f = fromSystem(m.file.c_str()), &id = m.id;
        auto *nt = ntOf(mod);
        const IMAGE_DATA_DIRECTORY &dir = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
        if(dir.Size == 0) return true;
        bool ok = true;
        for(auto *imp = (IMAGE_IMPORT_DESCRIPTOR *) (dir.VirtualAddress + (std::byte *) mod); imp->FirstThunk; ++imp) {
            std::string dll;
            if(!imageString(mod, (const char *) (imp->Name + (std::byte *) mod), MAX_PATH, dll)) {
                fail("modules.imports_malformed", {{"module", id}, {"file", f}});
                return false;
            }
            bool game = _stricmp(dll.c_str(), "DKII.dll") == 0, flame = _stricmp(dll.c_str(), "Flame.dll") == 0;
            if(_stricmp(dll.c_str(), "PATCH.dll") == 0) {
                fail("modules.import_loader", {{"module", id}, {"file", f}});
                ok = false;
                continue;
            }
            if(std::any_of(g_files.begin(), g_files.end(), [&](const std::string &o) { return _stricmp(o.c_str(), dll.c_str()) == 0; })) {
                fail("modules.import_module", {{"module", id}, {"file", f}, {"dll", dll}, {"folder", kDir}});
                ok = false;
                continue;
            }
            if(!game && !flame) continue;
            // the names are in the lookup table; a file without one has them in the slots
            auto *thunk = (IMAGE_THUNK_DATA *) ((imp->OriginalFirstThunk ? imp->OriginalFirstThunk : imp->FirstThunk) + (std::byte *) mod);
            for(; thunk->u1.AddressOfData; ++thunk) {
                std::string name;
                if(thunk->u1.Ordinal & IMAGE_ORDINAL_FLAG) {
                    fail("modules.import_number", {{"module", id}, {"file", f}, {"dll", dll},
                                                   {"number", number(thunk->u1.Ordinal & 0xFFFF)}});
                    ok = false;
                    continue;
                }
                auto *byName = (IMAGE_IMPORT_BY_NAME *) (thunk->u1.AddressOfData + (std::byte *) mod);
                if(!imageString(mod, (const char *) byName->Name, 1024, name)) {
                    fail("modules.imports_malformed", {{"module", id}, {"file", f}});
                    return false;
                }
                auto symIt = g_symByName.find(name);
                if(symIt == g_symByName.end()) {
                    fail(game ? "modules.import_unknown_game" : "modules.import_flame_own", {{"module", id}, {"file", f}, {"name", name}});
                    ok = false;
                } else if(flame && !symIt->second->replace) {
                    fail("modules.import_flame_missing", {{"module", id}, {"file", f}, {"name", name}});
                    ok = false;
                } else if(game) {
                    m.gameImports.push_back(name);
                }
            }
        }
        return ok;
    }

    void inspectFile(const std::string &file) {
        const std::string f = fromSystem(file.c_str());  // for the player: a name of the file system, as UTF-8
        // maps and relocates the image; runs nothing and resolves no import
        HMODULE mod = LoadLibraryExA(modulePath(file).c_str(), NULL, DONT_RESOLVE_DLL_REFERENCES);
        if(mod == NULL) {
            const DWORD error = GetLastError();
            fail("modules.not_a_dll", {{"file", f}, {"error", number(error)}});
            return;
        }
        Module m;
        m.file = file;
        std::map<std::string, void *> exports;
        if(ntOf(mod)->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_EXPORT].Size) collectExports(mod, exports);
        bool ok = false;
        auto infoIt = exports.find(FLAME_MODULE_EXPORT);
        if(infoIt == exports.end()) {
            fail("modules.not_a_module", {{"file", f}, {"export", FLAME_MODULE_EXPORT}});
        } else if(auto *info = (const FlameModuleInfo *) infoIt->second; info->abi != FLAME_MODULE_ABI) {
            fail("modules.other_interface", {{"file", f}, {"theirs", number(info->abi)}, {"ours", number(FLAME_MODULE_ABI)}});
        } else {
            std::string revision, hash;
            m.infoRva = (uint32_t) ((std::byte *) info - (std::byte *) mod);
            if(!imageString(mod, info->id, FLAME_MODULE_ID_MAX, m.id) || !validId(m.id)
               || !imageString(mod, info->version, 64, m.version)
               || !imageString(mod, info->flame_revision, 64, revision)
               || !imageString(mod, info->interface_hash, 64, hash)) {
                fail("modules.id_malformed", {{"file", f}, {"max", number(FLAME_MODULE_ID_MAX)}});
            } else if(info->host && ((std::byte *) info->host < (std::byte *) mod
                      || (std::byte *) info->host >= (std::byte *) mod + ntOf(mod)->OptionalHeader.SizeOfImage)) {
                fail("modules.host_slot", {{"file", f}});
            } else if(revision != FLAME_BUILD_REVISION || hash != FLAME_BUILD_INTERFACE) {
                fail("modules.other_build",
                     {{"module", m.id}, {"file", f},
                      {"module_revision", revision}, {"module_interface", hash.substr(0, 12)}, {"module_compiler", number(info->msc_ver)},
                      {"flame_revision", FLAME_BUILD_REVISION}, {"flame_interface", std::string(FLAME_BUILD_INTERFACE).substr(0, 12)},
                      {"flame_compiler", number(_MSC_VER)}});
            } else if(info->msc_ver < FLAME_MSC_VER_MIN || info->msc_ver > FLAME_MSC_VER_MAX) {
                // only plain data crosses the boundary, and these compilers lay out the game's classes alike
                fail("modules.other_compiler", {{"module", m.id}, {"file", f}, {"compiler", number(info->msc_ver)},
                                                {"min", number(FLAME_MSC_VER_MIN)}, {"max", number(FLAME_MSC_VER_MAX)}});
            } else {
                ok = inspectOptions(mod, info, f);
            }
        }
        if(ok) {  // every other export is a claim on the game function of that name
            for(auto &[name, address] : exports) {
                if(name == FLAME_MODULE_EXPORT) continue;
                auto symIt = g_symByName.find(name);
                if(symIt == g_symByName.end() || !symIt->second->is_function) {
                    fail("modules.export_unknown", {{"module", m.id}, {"file", f}, {"name", name}, {"export", FLAME_MODULE_EXPORT}});
                    ok = false;
                    continue;
                }
                Claim c;
                c.name = name;
                c.rva = (uint32_t) ((std::byte *) address - (std::byte *) mod);
                c.sym = symIt->second;
                m.claims.push_back(c);
            }
            if(!inspectImports(mod, m)) ok = false;
        }
        FreeLibrary(mod);
        if(ok) g_modules.push_back(std::move(m));
    }

    bool hasDllSuffix(const char *name) {
        size_t len = strlen(name);
        return len > 4 && _stricmp(name + len - 4, ".dll") == 0;
    }

    // Flame.dll is built with /hotpatch and /FUNCTIONPADMIN:5: five spare bytes precede every function.
    // Returns the function's first byte, or null if the spare bytes are not there.
    uint8_t *hotPatchSite(void *function) {
        auto *p = (uint8_t *) function;
        for(int i = 1; i <= 5; ++i) {
            if(p[-i] != 0xCC) return nullptr;
        }
        return p;
    }

    // Redirects a function of Flame.dll for good: a jump in the spare bytes, and a short jump to it over
    // the function's first two bytes. Nothing runs in Flame.dll yet, and the rest of the function is
    // never entered again, so it does not matter which instructions those two bytes belonged to.
    bool hotPatch(uint8_t *site, void *target) {
        uint8_t code[7] = {0xE9, 0, 0, 0, 0,  // jmp target
                           0xEB, 0xF9};       // jmp short site-5
        int32_t distance = (int32_t) ((uint8_t *) target - site);
        memcpy(code + 1, &distance, sizeof(distance));
        if(!writeMemory(site - 5, code, sizeof(code))) return false;
        FlushInstructionCache(GetCurrentProcess(), site - 5, sizeof(code));
        return true;
    }

    void repoint(const std::map<std::string, void *> &imports, const std::string &name, void *target) {
        if(auto it = imports.find(name); it != imports.end()) writeSlot(it->second, (uint32_t) target);
    }

    // Entry of a module, before its own code: relocated, imports still on the placeholder DKII.dll.
    bool bindModule(HMODULE mod) {
        Module &m = *g_loading;
        const char *id = m.id.c_str();
        // inspect() read the same table from the file and refused what cannot be bound
        if(!collectImports(mod, m.imports) || m.imports.size() != m.gameImports.size()) {
            fail("modules.imports_changed", {{"module", id}});
            return false;
        }
        for(auto &[name, slot] : m.imports) {
            auto symIt = g_symByName.find(name);
            if(symIt == g_symByName.end()) {
                fail("modules.import_unknown", {{"module", id}, {"name", name}});
            } else if(!symIt->second->replace) {
                writeSlot(slot, symIt->second->va);
            } else if(auto it = g_flameExports->find(name); it != g_flameExports->end()) {
                writeSlot(slot, (uint32_t) it->second);  // Flame implements it
            } else {
                fail("modules.import_not_exported", {{"module", id}, {"name", name}});
            }
        }
        auto *info = (const FlameModuleInfo *) ((std::byte *) mod + m.infoRva);
        if(info->host) *info->host = g_seam->host;
        m.base = mod;
        return g_errors.empty() && writeFailure() == nullptr;
    }

    // The player's order, written by a mod manager: one id on a line, # begins a comment. Modules it does not name follow,
    // by id; without the file all are in the order of their ids. Names of modules that are not there mean nothing.
    std::vector<std::string> playersOrder() {
        std::vector<std::string> ids;
        std::ifstream file(std::string(kDir) + "order.txt");
        for(std::string line; ids.size() < 1024 && std::getline(file, line);) {
            const char *const kBlank = " \t\r";
            size_t from = line.find_first_not_of(kBlank);
            if(from == std::string::npos || line[from] == '#') continue;
            ids.push_back(line.substr(from, line.find_last_not_of(kBlank) - from + 1));
        }
        return ids;
    }

}

bool modules::inspect(const std::vector<Symbol> &dkiiSyms) {
    std::vector<std::string> files;
    WIN32_FIND_DATAA found;
    HANDLE find = FindFirstFileA((std::string(kDir) + "*.dll").c_str(), &found);
    if(find == INVALID_HANDLE_VALUE) return true;  // no folder, no module: Flame as it always was
    do {
        if(!(found.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) && hasDllSuffix(found.cFileName)) {
            files.emplace_back(found.cFileName);
        }
    } while(FindNextFileA(find, &found));
    FindClose(find);
    if(files.empty()) return true;
    std::sort(files.begin(), files.end());
    g_files = files;
    if(files.size() > FLAME_MODULE_MAX) {
        fail("modules.too_many", {{"folder", kDir}, {"count", number(files.size())}, {"max", number(FLAME_MODULE_MAX)}});
        return !refused();
    }

    for(auto &s : dkiiSyms) g_symByName.emplace(s.name, &s);
    for(auto &file : files) inspectFile(file);

    // by id: the order of modules, unless the player has chosen another
    std::sort(g_modules.begin(), g_modules.end(), [](const Module &l, const Module &r) {
        return l.id != r.id ? l.id < r.id : l.file < r.file;
    });
    for(size_t i = 1; i < g_modules.size(); ++i) {
        if(g_modules[i - 1].id != g_modules[i].id) continue;
        fail("modules.same_id", {{"module", g_modules[i].id}, {"file", fromSystem(g_modules[i - 1].file.c_str())},
                                 {"other_file", fromSystem(g_modules[i].file.c_str())}});
    }
    // a replaced function has one owner
    std::map<uint32_t, const Module *> owners;
    for(auto &m : g_modules) {
        for(auto &c : m.claims) {
            auto [it, isNew] = owners.emplace(c.sym->va, &m);
            if(isNew || it->second->id == m.id) continue;
            fail("modules.same_function",
                 {{"address", hex8(c.sym->va)}, {"name", c.name},
                  {"module", it->second->id}, {"file", fromSystem(it->second->file.c_str())},
                  {"other_module", m.id}, {"other_file", fromSystem(m.file.c_str())}, {"folder", kDir}});
        }
    }
    if(refused()) return false;
    if(auto order = playersOrder(); !order.empty()) {
        std::stable_sort(g_modules.begin(), g_modules.end(), [&order](const Module &l, const Module &r) {
            return std::find(order.begin(), order.end(), l.id) < std::find(order.begin(), order.end(), r.id);
        });
        log_inf("modules are in the order of %sorder.txt", kDir);
    }
    for(auto &m : g_modules) {
        log_inf("module %s %s (%s): %u replacements", m.id.c_str(), m.version.c_str(), m.file.c_str(), (unsigned) m.claims.size());
    }
    return true;
}

bool modules::load(
    std::vector<VaReloc> &relocsByDst,
    const std::map<std::string, void *> &flameImports,
    const std::map<std::string, void *> &flameExports
) {
    if(g_modules.empty()) return true;
    g_flameExports = &flameExports;

    // Still nothing patched: is this the Flame.dll the loader belongs to, and can every claimed
    // function that Flame implements be redirected?
    FlameModuleSeam *&seam = g_seam;
    if(auto it = flameExports.find("_flame_modules"); it != flameExports.end()) seam = (FlameModuleSeam *) it->second;
    if(seam == nullptr || seam->abi != FLAME_MODULE_ABI) {
        fail("modules.no_support");
    } else if(strcmp(seam->flame_revision, FLAME_BUILD_REVISION) != 0
              || strcmp(seam->interface_hash, FLAME_BUILD_INTERFACE) != 0 || seam->msc_ver != _MSC_VER) {
        fail("modules.other_flame_dll",
             {{"loader_revision", FLAME_BUILD_REVISION}, {"loader_interface", std::string(FLAME_BUILD_INTERFACE).substr(0, 12)},
              {"flame_revision", seam->flame_revision}, {"flame_interface", std::string(seam->interface_hash).substr(0, 12)}});
    }
    for(auto &m : g_modules) {
        for(auto &c : m.claims) {
            if(!c.sym->replace) continue;
            auto it = flameExports.find(c.name);
            if(it != flameExports.end()) c.flameSite = hotPatchSite(it->second);
            if(c.flameSite == nullptr) {
                fail("modules.not_hot_patchable", {{"module", m.id}, {"address", hex8(c.sym->va)}, {"name", c.name}});
                continue;
            }
            for(auto &[name, address] : flameExports) {
                if(address != it->second || name == c.name) continue;
                fail("modules.shared_code", {{"module", m.id}, {"address", hex8(c.sym->va)}, {"name", c.name}, {"other_name", name}});
            }
        }
    }
    if(refused()) return false;

    // load: each module's imports are bound before its own code runs
    SetDllDirectoryA("flame");
    for(auto &m : g_modules) {
        g_loading = &m;
        HMODULE mod = HookedLoadLibraryA(modulePath(m.file).c_str(), [](HMODULE mapped) -> bool {
            MEMORY_BASIC_INFORMATION view;  // the first view the system maps must be the module's image
            if(!VirtualQuery(mapped, &view, sizeof(view)) || view.Type != MEM_IMAGE) return false;
            auto *dos = (IMAGE_DOS_HEADER *) mapped;
            if(dos->e_magic != IMAGE_DOS_SIGNATURE || ntOf(mapped)->Signature != IMAGE_NT_SIGNATURE) return false;
            return hookEntry(mapped, bindModule, true);
        });
        if(mod == NULL || m.base != mod) {
            const DWORD error = GetLastError();
            if(g_errors.empty()) fail("modules.not_loaded", {{"module", m.id}, {"file", fromSystem(m.file.c_str())}, {"error", number(error)}});
            break;
        }
    }
    g_loading = nullptr;
    SetDllDirectoryA(NULL);
    if(refused()) return false;

    // apply the replacements
    for(uint32_t mi = 0; mi < g_modules.size(); ++mi) {
        Module &m = g_modules[mi];
        g_loaded.push_back({(const FlameModuleInfo *) ((std::byte *) m.base + m.infoRva), m.base, m.file.c_str(),
                            ntOf(m.base)->OptionalHeader.SizeOfImage});
        for(auto &c : m.claims) {
            void *target = (std::byte *) m.base + c.rva;
            void *previous = nullptr;
            if(c.flameSite) {
                // the executable, Flame's own code and other modules all enter Flame's function
                hotPatch(c.flameSite, target);
                log_inf("module %s replaces %08X %s, implemented by Flame", m.id.c_str(), c.sym->va, c.name.c_str());
            } else {
                size_t refs = redirectReferences(relocsByDst, *c.sym, target);
                repoint(flameImports, c.name, target);
                for(auto &other : g_modules) repoint(other.imports, c.name, target);
                previous = (void *) c.sym->va;  // the original stays in place and can be called
                log_inf("module %s replaces %08X %s, %u references", m.id.c_str(), c.sym->va, c.name.c_str(), (unsigned) refs);
            }
            g_replacements.push_back({c.sym->va, c.name.c_str(), target, previous, mi});
            if(writeFailure()) break;
        }
        if(writeFailure()) break;
    }
    if(refused(true)) return false;

    // hand over to Flame.dll, which calls init of each module once its own start-up is done
    seam->modules = g_loaded.data();
    seam->module_count = (uint32_t) g_loaded.size();
    seam->replacements = g_replacements.data();
    seam->replacement_count = (uint32_t) g_replacements.size();
    log_inf("%u modules loaded", (unsigned) g_loaded.size());
    return true;
}
