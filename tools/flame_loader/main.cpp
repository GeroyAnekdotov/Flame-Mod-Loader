//
// Created by DiaLight on 9/3/2025.
//

#include <Windows.h>
#include <algorithm>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <map>
#include <span>
#include <string>
#include <vector>
#include <io.h>
#include <fcntl.h>
#include <CommCtrl.h>

#include "dependency_injection.h"

#include "Lzma2.h"
#include "Symbol.h"
#include "VaReloc.h"
#include "executable.h"
#include "logging.h"
#include "modules.h"
#include "flame_module.h"


#define IDR_RCDATA1 101

class ProgressWindow {
    HWND hWnd = NULL;
    HWND hwndST = NULL;
    HWND hwndPB = NULL;
    DWORD lastUpdate;
public:
    explicit ProgressWindow(const std::string &title) {
        create(title);
        lastUpdate = GetTickCount();
    }
    ~ProgressWindow() {
        close();
    }

    bool create(const std::string &title) {
        if(hWnd) return false;
        WNDCLASSEX wcex;
        wcex.cbSize = sizeof(WNDCLASSEX);
        wcex.style = CS_HREDRAW | CS_VREDRAW;
        wcex.lpfnWndProc = WndProc;
        wcex.cbClsExtra = 0;
        wcex.cbWndExtra = 0;
        wcex.hInstance = GetModuleHandleA(NULL);
        wcex.hIcon = NULL;
        wcex.hCursor = LoadCursor(NULL, IDC_ARROW);
        wcex.hbrBackground = (HBRUSH)(COLOR_WINDOW+1);
        wcex.lpszMenuName = NULL;
        wcex.lpszClassName = "FlameProgressWindow";
        wcex.hIconSm = NULL;
        RegisterClassEx(&wcex);

        // Perform application initialization:
        hWnd = CreateWindowExA(
            0L, wcex.lpszClassName, title.c_str(),
            WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_VISIBLE,
            CW_USEDEFAULT, CW_USEDEFAULT, 400, 80,
            NULL, NULL, wcex.hInstance, this);
        if (!hWnd) {
            return false;
        }
        ShowWindow(hWnd, SW_NORMAL);
        UpdateWindow(hWnd);


        RECT rcClient;  // Client area of parent window.
        GetClientRect(hWnd, &rcClient);

        {  // center window
            RECT rc;
            GetWindowRect(hWnd, &rc);
            int xPos = (GetSystemMetrics(SM_CXSCREEN) - rc.right)/2;
            int yPos = (GetSystemMetrics(SM_CYSCREEN) - rc.bottom)/2;
            SetWindowPos(hWnd, NULL, xPos, yPos, 0, 0, SWP_NOZORDER | SWP_NOSIZE);
        }

        int cyVScroll = GetSystemMetrics(SM_CYVSCROLL);
        hwndST = CreateWindowExA(
            0, WC_EDIT, "",
            WS_CHILD | WS_VISIBLE | WS_TABSTOP | SS_LEFT,
            rcClient.left + cyVScroll / 2, (rcClient.bottom) / 2 - cyVScroll,
            rcClient.right - cyVScroll, cyVScroll,
            hWnd, (HMENU) 11, wcex.hInstance, NULL);
        hwndPB = CreateWindowExA(
            0, PROGRESS_CLASS, (LPTSTR) NULL,
            WS_CHILD | WS_VISIBLE,
            rcClient.left + cyVScroll / 2, (rcClient.bottom) / 2,
            rcClient.right - cyVScroll, cyVScroll,
            hWnd, (HMENU) 10, wcex.hInstance, NULL);
        RedrawWindow(hWnd, NULL, NULL, RDW_UPDATENOW);

        // Set the range and increment of the progress bar.
#define Progress_MAX_VALUE 256
        SendMessage(hwndPB, PBM_SETRANGE, 0, MAKELPARAM(0, Progress_MAX_VALUE));
        SendMessage(hwndPB, PBM_SETSTEP, (WPARAM) 1, 0);

        return true;
    }

    int close() {
        SendMessage(hwndPB, PBM_SETPOS, Progress_MAX_VALUE, 0);
        peekAll();
        SleepEx(10, FALSE);
        peekAll();
        SleepEx(20, FALSE);

        PostMessage(hWnd, WM_CLOSE, 0, 0);

        MSG msg;
        while (GetMessage(&msg, NULL, 0, 0)) {
            if (!TranslateAccelerator(msg.hwnd, NULL, &msg)) {
                TranslateMessage(&msg);
                DispatchMessage(&msg);
            }
        }
        return (int) msg.wParam;
    }
    void peekAll() {
        MSG msg = {};
        while (PeekMessage(&msg, hWnd, 0, 0, PM_REMOVE)) {
            TranslateMessage(&msg);
            DispatchMessage(&msg);
        }
    }

    void updateText(const char *text) {
        SetWindowTextA(hwndST, text);
        peekAll();
    }
    void update(float prog) {
        DWORD now = GetTickCount();
        if(now - lastUpdate > 30) {
            lastUpdate = now;
            SendMessage(hwndPB, PBM_SETPOS, (int) (prog * Progress_MAX_VALUE), 0);
            peekAll();
        }
    }

    LRESULT wndProc(HWND hWnd, UINT message, WPARAM wParam, LPARAM lParam) {
        switch (message) {
        case WM_DESTROY:
            PostQuitMessage(0);
            break;
        default:
            return DefWindowProc(hWnd, message, wParam, lParam);
        }
        return 0;
    }
    static LRESULT CALLBACK WndProc(HWND hWnd, UINT message, WPARAM wParam, LPARAM lParam) {
        auto *this_ = (ProgressWindow *) GetWindowLongPtr(hWnd, GWL_USERDATA);
        if(message == WM_CREATE) {
            this_ = (ProgressWindow *) ((LPCREATESTRUCT)lParam)->lpCreateParams;
            SetWindowLongPtr(hWnd, GWL_USERDATA, (LONG_PTR)this_);
        }
        if(this_) return this_->wndProc(hWnd, message, wParam, lParam);
        return DefWindowProc(hWnd, message, wParam, lParam);
    }
};


std::map<std::string, std::vector<std::byte>> unpackResources(HMODULE mod, const std::function<void(int cur, int max)> &progress) {
    std::vector<std::byte> packedResources;
    HRSRC myResource = ::FindResource(mod, MAKEINTRESOURCE(IDR_RCDATA1), RT_RCDATA);
    if(HGLOBAL myResourceData = ::LoadResource(mod, myResource)) {
        DWORD size = SizeofResource(mod, myResource);
        if(void *data = ::LockResource(myResourceData)) {
            log_inf("compressed %d", size);
            packedResources = lzma2_decode(std::span{(std::byte *) data, size}, progress);
            log_inf("decompressed %d", packedResources.size());
            UnlockResource(data);
        }
        FreeResource(myResourceData);
    }
    if(packedResources.empty()) {
        log_err("Failed to decompress Flame resources");
        return {};
    }
    std::map<std::string, std::vector<std::byte>> resources;
    {
        auto *p = (std::byte *) packedResources.data();
        auto *e = p + packedResources.size();
        while(p < e) {
            uint16_t keySize = *(uint16_t *) p; p += sizeof(uint16_t);
            std::string key((const char *) p, keySize);
            p += keySize;
            uint32_t valSize = *(uint32_t *) p; p += sizeof(uint32_t);
            std::vector<std::byte> val;
            val.resize(valSize);
            memcpy(val.data(), p, valSize);
            p += valSize;
            resources.emplace(std::make_pair(key, std::move(val)));
        }
    }
    return std::move(resources);
}

std::vector<std::byte> pop(std::map<std::string, std::vector<std::byte>> &resources, const std::string &key) {
    if(const auto &it = resources.find(key); it != resources.end()) {
        return std::move(it->second);
    }
    log_err("[-] key %s is not found in resources", key.c_str());
    return {};
}

std::string popString(std::map<std::string, std::vector<std::byte>> &resources, const std::string &key) {
    std::vector<std::byte> map = pop(resources, key);
    if(map.empty()) return {};
    std::string s;
    s.assign((char *) map.data(), map.size());  // copy
    return std::move(s);
}

template<typename T>
bool parseResource(std::map<std::string, std::vector<std::byte>> &resources, const std::string &key,
                   const std::function<void(std::istream &is, std::vector<T> &vec)> &parse, std::vector<T> &vec) {
    std::string s = popString(resources, key);
    if(s.empty()) {
        log_err("[-] Failed to read %s", key.c_str());
        return false;
    }
    std::istringstream is(s);
    parse(is, vec);
    if(!is.eof() || is.fail()) {
        log_err("[-] Failed to parse %s. eof=%d, fail=%d", key.c_str(), is.eof(), is.fail());
        return false;
    }
    if(vec.empty()) {
        log_err("[-] Parsed empty vec %s. eof=%d, fail=%d", key.c_str(), is.eof(), is.fail());
        return false;
    }
    return true;
}

struct Resources {

    std::vector<Symbol> dkiiSyms;
    std::vector<VaReloc> dkiiRelocs;
    std::vector<std::byte> dkiiFpo;
    std::vector<std::byte> flameFpo;
    std::string version;

    bool load(HMODULE mod) {
        ProgressWindow progress("Flame unpack and parse progress");
        progress.updateText("unpack resources");
        constexpr float parts = 20;
        std::map<std::string, std::vector<std::byte>> resources;
        {
            resources = unpackResources(mod, [&progress](int cur, int max) {
                progress.update(((float) cur / max) * (2.f/parts));
            });
        }
        if(resources.empty()) {
            log_err("Failed to unpack Flame resources");
            return false;
        }
//        for(auto &e : resources) {
//            log_info("%s %d", e.first.c_str(), e.second.size());
//        }
        progress.updateText("parse symbols map");
        if(!parseResource<Symbol>(resources, "symmap", [&progress](std::istream &is, std::vector<Symbol> &vec) {
                parseSymbols(is, vec, [&progress](int cur, int max) {
                    progress.update(((float) cur / max) * (2.f/parts) + (2.f/parts));
                });
        }, dkiiSyms)) return false;
        progress.updateText("parse references map");
        if(!parseResource<VaReloc>(resources, "refmap", [&progress](std::istream &is, std::vector<VaReloc> &vec) {
                parseRelocs(is, vec, [&progress](int cur, int max) {
                    progress.update(((float) cur / max) * (14.f/parts) + (4.f/parts));
                });
        }, dkiiRelocs)) return false;
        progress.updateText("extract DK2 FPO buf");
        dkiiFpo = pop(resources, "dkii_fpo");
        if(dkiiFpo.empty()) {
            log_err("[-] Failed to read dkii_fpo");
            return false;
        }
        progress.update((parts - 2)/parts);
        progress.updateText("extract Flame FPO buf");
        flameFpo = pop(resources, "flame_fpo");
        if(flameFpo.empty()) {
            log_err("[-] Failed to read flame_fpo");
            return false;
        }
        progress.update((parts - 1)/parts);

        progress.updateText("extract version");
        version = popString(resources, "version");
        if(version.empty()) {
            log_err("[-] Failed to read version");
            return false;
        }
        progress.update(1);
        return true;
    }

} g_resources;

namespace {
    size_t g_writesDone = 0;
    char g_writeFailure[96] = "";  // the first change of memory that did not happen
    uint32_t g_failedAddress = 0;
    unsigned g_failedSize = 0;
    DWORD g_failedError = 0;
    bool g_refusalShown = false;

    void noteWriteFailure(void *at, size_t size, DWORD error) {
        if(g_writeFailure[0]) return;
        g_failedAddress = (uint32_t) (uintptr_t) at;
        g_failedSize = (unsigned) size;
        g_failedError = error;
        snprintf(g_writeFailure, sizeof(g_writeFailure), "address %08X, %u bytes, Windows error %lu",
                 (unsigned) g_failedAddress, g_failedSize, error);
    }
}

// Every change the loader makes to memory that is not its own goes through here.
// False: Windows refused to make the place writable, and nothing was written there.
bool writeMemory(void *at, const void *bytes, size_t size) {
    DWORD protection, ignored;
    if(!VirtualProtect(at, size, PAGE_EXECUTE_READWRITE, &protection)) {
        DWORD error = GetLastError();
        noteWriteFailure(at, size, error);
        log_err("[-] cannot make %p (%u bytes) writable, error %lu", at, (unsigned) size, error);
        return false;
    }
    memcpy(at, bytes, size);
    // a page that stays writable does the game no harm
    if(!VirtualProtect(at, size, protection, &ignored)) log_warn("protection of %p was not restored", at);
    ++g_writesDone;
    return true;
}
const char *writeFailure() { return g_writeFailure[0] ? g_writeFailure : nullptr; }
std::vector<text::Arg> writeFailureArgs() {
    return {{"address", text::hex8(g_failedAddress)}, {"size", text::number(g_failedSize)}, {"error", text::number(g_failedError)}};
}
size_t writesDone() { return g_writesDone; }

// One message to the player, in the player's language; the log gets it in English.
// After it the loader fails, and the process does not go on.
void showRefusal(const text::Line &title, const text::Line &body) {
    g_refusalShown = true;
    log_err("%s: %s", title.english.c_str(), body.english.c_str());
    MessageBoxW(NULL, text::wide(body.shown).c_str(), text::wide(title.shown).c_str(), MB_OK | MB_ICONERROR);
}
bool refusalShown() { return g_refusalShown; }

void *findText(HMODULE mod, size_t &size) {
    auto *nt = (IMAGE_NT_HEADERS *) (((IMAGE_DOS_HEADER *) mod)->e_lfanew + (std::byte *) mod);
    for (auto *sec = IMAGE_FIRST_SECTION(nt), *end = sec + nt->FileHeader.NumberOfSections; sec < end; ++sec) {
        if(strncmp((char *) sec->Name, ".text", 8) == 0) {
            size = sec->Misc.VirtualSize;
            return sec->VirtualAddress + (std::byte *) mod;
        }
    }
    return nullptr;
}
// name -> import slot, for the imports from DKII.dll
bool collectImports(HMODULE flame, std::map<std::string, void *> &flameImports) {
    auto *nt = (IMAGE_NT_HEADERS *) (((IMAGE_DOS_HEADER *) flame)->e_lfanew + (std::byte *) flame);
    if(nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT].Size == 0) return true;
    for(
        auto *imp = (IMAGE_IMPORT_DESCRIPTOR *)(nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT].VirtualAddress + (std::byte *) flame);
        imp->FirstThunk;
        imp++
    ) {
        auto *name = (char *) (imp->Name + (std::byte *) flame);
        if(_stricmp(name, "DKII.dll") != 0) continue;
        for(
            auto *thunk = (IMAGE_THUNK_DATA *) (imp->FirstThunk + (std::byte *) flame),
                 *othunk = (IMAGE_THUNK_DATA *) (imp->OriginalFirstThunk + (std::byte *) flame);
            thunk->u1.AddressOfData;
            thunk++, othunk++
        ) {
            if(othunk->u1.AddressOfData & IMAGE_ORDINAL_FLAG) {
                log_err("[-] Flame has ordinal import");
                return false;
            }
            auto *byName = (IMAGE_IMPORT_BY_NAME *) (othunk->u1.AddressOfData + (std::byte *) flame);
            auto *ptr = &thunk->u1.Function;
            flameImports.insert(std::make_pair(byName->Name, ptr));
        }
    }
    return true;
}

// name -> address, for the named exports
void collectExports(HMODULE flame, std::map<std::string, void *> &flameExports) {
    auto *nt = (IMAGE_NT_HEADERS *) (((IMAGE_DOS_HEADER *) flame)->e_lfanew + (std::byte *) flame);
    auto *exp = (IMAGE_EXPORT_DIRECTORY *)(nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_EXPORT].VirtualAddress + (std::byte *) flame);
    auto *names = (DWORD *) (exp->AddressOfNames + (std::byte *) flame);
    auto *ordinals = (WORD *) (exp->AddressOfNameOrdinals + (std::byte *) flame);
    auto *funs = (DWORD *) (exp->AddressOfFunctions + (std::byte *) flame);
    for (int i = 0; i < exp->NumberOfNames; ++i) {
        auto *name = (char *) (names[i] + (std::byte *) flame);
        void *fun = (funs[ordinals[i]] + (std::byte *) flame);
        flameExports.insert(std::make_pair(name, fun));
    }
}

bool collectImportsExports(HMODULE flame, std::map<std::string, void *> &flameImports, std::map<std::string, void *> &flameExports) {
    if(!collectImports(flame, flameImports)) return false;
    collectExports(flame, flameExports);
    if(flameImports.empty()) {
        log_err("[-] Flame has no imports");
        return false;
    }
    if(flameExports.empty()) {
        log_err("[-] Flame has no exports");
        return false;
    }
    return true;
}

std::vector<VaReloc>::iterator find_ge_byDst(std::vector<VaReloc> &vec, uint32_t va) {
    return std::lower_bound(vec.begin(), vec.end(), va, [](VaReloc &bl, uint32_t va) {  // <=
        return bl.to < va;
    });
}

// Rewrites every reference in DKII to symbol s so that it points to target. Returns how many there were.
size_t redirectReferences(std::vector<VaReloc> &dkiiRelocsByDst, const Symbol &s, void *fptr) {
    size_t refs = 0;
    // binary search, the leftmost index value of which is greater than or equal to s.va
    auto it2 = find_ge_byDst(dkiiRelocsByDst, s.va);
    for(; it2 != dkiiRelocsByDst.end(); ++it2) {
        auto& r = *it2;
        if(s.is_function) {
            if(r.to != s.va) break;  // function references can only point to the start of a function
        } else {
            if(r.to >= s.end_va) break;  // data references can point to the middle of a data body
        }
        if(r.ty == VaReloc::RT_NOT_VA32) continue;  // ignore false positive refs
        refs++;
        size_t offs = r.to - s.va;  // calculate the offset from the start of the data to the reference point pointing to
        uint32_t newTo = (uint32_t) fptr + offs;  // apply offset for replaced data
        // patch reference; a failure is kept for the caller in writeFailure()
        uint32_t stored = r.ty == VaReloc::RT_REL32 ? newTo - (r.from + 4) : newTo;
        if(!writeMemory((LPVOID) r.from, &stored, 4)) break;
    }
    return refs;
}

// Writes the address an import slot resolves to.
bool writeSlot(void *fptr, uint32_t value) {
    return writeMemory(fptr, &value, 4);
}

std::vector<VaReloc> g_dkiiRelocsByDst;  // references sorted by destination; modules use them after Flame

bool connectFlameAndDkii(
    const std::vector<Symbol> &dkiiSyms,
    const std::vector<VaReloc> &dkiiRelocs,
    const std::map<std::string, void *> &flameImports,
    const std::map<std::string, void *> &flameExports
) {
    // prepare for binary search by reference destination va
    std::vector<VaReloc> &dkiiRelocsByDst = g_dkiiRelocsByDst;
    dkiiRelocsByDst = dkiiRelocs;
    std::sort(dkiiRelocsByDst.begin(), dkiiRelocsByDst.end(), [](VaReloc &l, VaReloc &r){
        return l.to < r.to;
    });  // by ascending

    size_t boundSlots = 0;
    for(auto &s : dkiiSyms) {
        if(s.replace) {
            if(const auto &it = flameExports.find(s.name); it != flameExports.end()) {
                auto *fptr = it->second;
//                log_inf("%p %s", fptr, s.name.c_str());
                if(redirectReferences(dkiiRelocsByDst, s, fptr) == 0) {
                    log_err("[-] nothing to replace for symbol %s in DKII", s.name.c_str());
                }
            } else {
                log_err("[-] replace sym %s is not found in Flame", s.name.c_str());
                return false;
            }
        } else {  // !s.replace
            if(const auto &it = flameImports.find(s.name); it != flameImports.end()) {
                if(writeSlot(it->second, (uint32_t) s.va)) ++boundSlots;
            }
        }
        if(writeFailure()) return false;
    }
    // an import the map does not know would stay on the placeholder DLL and do nothing when called
    if(boundSlots != flameImports.size()) {
        log_err("[-] Flame.dll imports %u symbols of the game, the map binds %u of them",
                (unsigned) flameImports.size(), (unsigned) boundSlots);
        return false;
    }
    return true;
}

std::map<std::string, void *> g_flameImports;  // kept for the modules, which are bound after Flame
std::map<std::string, void *> g_flameExports;

bool patchMain(HMODULE flame) {
    HMODULE dkii = GetModuleHandleA(NULL);
    if(dkii == NULL) {
        DWORD lastError = GetLastError();
        log_err("[-] Failed to find dkii %08X", lastError);
        return false;
    }

    HMODULE dkiiStub = LoadLibraryA("DKII.dll");
    if(dkiiStub == NULL) {
        DWORD lastError = GetLastError();
        log_err("[-] Failed to load dkii stub %08X", lastError);
        return false;
    }

    std::map<std::string, void *> &flameImports = g_flameImports;
    std::map<std::string, void *> &flameExports = g_flameExports;
    if(!collectImportsExports(flame, flameImports, flameExports)) return false;

    if(!connectFlameAndDkii(g_resources.dkiiSyms, g_resources.dkiiRelocs, flameImports, flameExports)) {
        log_err("[-] Failed to connectFlameAndDkii");
        return false;
    }

    if(auto it = flameExports.find("_dkii_fpomap_start"); it != flameExports.end()) {
        *(void **) it->second = g_resources.dkiiFpo.data();
    } else {
        log_err("[-] Failed to patch _dkii_fpomap_start");
        return false;
    }

    if(auto it = flameExports.find("_flame_fpomap_start"); it != flameExports.end()) {
        *(void **) it->second = g_resources.flameFpo.data();
    } else {
        log_err("[-] Failed to patch _flame_fpomap_start");
        return false;
    }

    if(auto it = flameExports.find("Flame_version"); it != flameExports.end()) {
        auto pos = g_resources.version.find("build");
        if(pos != -1) {
            g_resources.version = " V" + g_resources.version.substr(0, pos - 1) + "\n " + g_resources.version.substr(pos);
        }
        char version[64] = "";
        strncpy_s(version, sizeof(version), g_resources.version.data(), 63);
        if(!writeMemory(it->second, version, sizeof(version))) return false;
    } else {
        log_err("[-] Failed to patch Flame_version");
        return false;
    }

    size_t size;
    if(auto *text = findText(dkii, size)) {
        if(auto it = flameExports.find("_dkii_text_start"); it != flameExports.end()) {
            *(void **) it->second = text;
        } else {
            log_err("[-] Failed to patch _dkii_text_start");
            return false;
        }
        if(auto it = flameExports.find("_dkii_text_end"); it != flameExports.end()) {
            *(void **) it->second = (std::byte *) text + size;
        } else {
            log_err("[-] Failed to patch _dkii_text_end");
            return false;
        }
    } else {
        log_err("[-] Failed to find dkii .text");
        return false;
    }
    if(auto it = flameExports.find("_flame_base"); it != flameExports.end()) {
        *(void **) it->second = flame;
    } else {
        log_err("[-] Failed to patch _flame_base");
        return false;
    }
    if(auto *text = findText(flame, size)) {
        if(auto it = flameExports.find("_flame_text_start"); it != flameExports.end()) {
            *(void **) it->second = text;
        } else {
            log_err("[-] Failed to patch _flame_text_start");
            return false;
        }
        if(auto it = flameExports.find("_flame_text_end"); it != flameExports.end()) {
            *(void **) it->second = (std::byte *) text + size;
        } else {
            log_err("[-] Failed to patch _flame_text_end");
            return false;
        }
    } else {
        log_err("[-] Failed to find flame .text");
        return false;
    }
    return true;
}

typedef bool (*CallbackProc)(HMODULE base);
HMODULE HookedLoadLibraryA(_In_ LPCSTR lpLibFileName, CallbackProc onMapped) {
    #ifndef _NTMMAPI_H
    typedef enum _SECTION_INHERIT {
        ViewShare = 1,
        ViewUnmap = 2
    } SECTION_INHERIT;
    #endif
    typedef NTSTATUS (WINAPI *NtMapViewOfSectionProc)(
        _In_         HANDLE           SectionHandle,
        _In_         HANDLE           ProcessHandle,
        _Inout_      PVOID            *BaseAddress,
        _In_         ULONG_PTR        ZeroBits,
        _In_         SIZE_T           CommitSize,
        _Inout_opt_  PLARGE_INTEGER   SectionOffset,
        _Inout_      PSIZE_T          ViewSize,
        _In_         SECTION_INHERIT  InheritDisposition,
        _In_         ULONG            AllocationType,
        _In_         ULONG            Win32Protect
    );

    auto pNtMapViewOfSection = (NtMapViewOfSectionProc) GetProcAddress(GetModuleHandleA("ntdll.dll"), "NtMapViewOfSection");
    if(!pNtMapViewOfSection) {
        log_err("[-] Failed to find NtMapViewOfSection entry");
        return nullptr;
    }

    static struct {
        NtMapViewOfSectionProc pNtMapViewOfSection;
        uint8_t savedCode[5];
        CallbackProc onMapped;
        bool hookResult;

        void save() {
            memcpy(savedCode, pNtMapViewOfSection, 5);
        }
        // The place is writable from before patch() until after the last restore(): once the jump
        // is in, taking it out again must not be able to fail.
        void patch(NtMapViewOfSectionProc fun) const {
            auto *pos = (uint8_t *) pNtMapViewOfSection;
            *pos++ = 0xE9;  // jmp <rel32>
            *(uint32_t *) pos = (uint8_t *) fun - (pos + 4);  // rel32 = dst - src
            FlushInstructionCache(GetCurrentProcess(), pNtMapViewOfSection, 5);
        }
        void restore() {
            memcpy(pNtMapViewOfSection, savedCode, 5);
            FlushInstructionCache(GetCurrentProcess(), pNtMapViewOfSection, 5);
        }
    } hookedFun {
        .pNtMapViewOfSection = pNtMapViewOfSection,
        .onMapped = onMapped,
    };
    hookedFun.onMapped = onMapped;  // the static is initialized once; every module is loaded through here too
    hookedFun.hookResult = false;
    hookedFun.save();

    NtMapViewOfSectionProc NtMapViewOfSectionReplace = [](
        auto SectionHandle, auto ProcessHandle, auto *BaseAddress,
        auto ZeroBits, auto CommitSize, auto SectionOffset,
        auto ViewSize, auto InheritDisposition, auto AllocationType,
        auto Win32Protect
    ) -> NTSTATUS {
        // restore code
        hookedFun.restore();
        NTSTATUS status = hookedFun.pNtMapViewOfSection(SectionHandle, ProcessHandle, BaseAddress, ZeroBits, CommitSize, SectionOffset, ViewSize, InheritDisposition, AllocationType, Win32Protect);
        if(SUCCEEDED(status)) {
            hookedFun.hookResult = hookedFun.onMapped((HMODULE) *BaseAddress);
            // Not hooked: the DLL must not start unbound, so its load fails here. The view stays
            // mapped; the loader gives up and the process ends.
            if(!hookedFun.hookResult) return (NTSTATUS) 0xC0000022L;  // STATUS_ACCESS_DENIED
        }
        return status;
    };
    DWORD protection, ignored;
    if(!VirtualProtect((LPVOID) pNtMapViewOfSection, 5, PAGE_EXECUTE_READWRITE, &protection)) {
        DWORD error = GetLastError();
        noteWriteFailure((void *) pNtMapViewOfSection, 5, error);
        log_err("[-] cannot hook NtMapViewOfSection, error %lu", error);
        SetLastError(error);
        return nullptr;
    }
    hookedFun.patch(NtMapViewOfSectionReplace);
    HMODULE mod = LoadLibraryA(lpLibFileName);
    DWORD lastError = GetLastError();
    hookedFun.restore();
    VirtualProtect((LPVOID) pNtMapViewOfSection, 5, protection, &ignored);
    SetLastError(lastError);
    if(!hookedFun.hookResult) return nullptr;
    return mod;
}

typedef BOOL (WINAPI *DllEntryPointProc)(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID lpReserved);
struct entryHook_t {
    HMODULE mod;
    DllEntryPointProc pDllEntryPoint;  // null: the DLL has no entry point
    bool called;
    CallbackProc onEntry;
    bool hookResult;
    bool mustSucceed;  // if onEntry fails, the DLL's own entry point is not called and the load fails

    bool hook(HMODULE mod, CallbackProc onEntry);
};
// One per hooked DLL: the replaced entry point is also called for every later thread notification
// of that DLL and must forward to the right one. [0] is Flame.dll, the others are modules.
entryHook_t g_entryHooks[1 + FLAME_MODULE_MAX] {};
int g_entryHookCount = 0;

BOOL WINAPI DllEntryPointReplace(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID lpReserved) {
    for(int i = 0; i < g_entryHookCount; ++i) {
        entryHook_t &h = g_entryHooks[i];
        if(h.mod != hinstDLL) continue;
        if(!h.called) {
            h.called = true;
            h.hookResult = h.onEntry(hinstDLL);
            if(!h.hookResult && h.mustSucceed) return FALSE;
        }
        if(h.pDllEntryPoint == nullptr) return TRUE;
        return h.pDllEntryPoint(hinstDLL, fdwReason, lpReserved);
    }
    return TRUE;
};

bool hookEntry(HMODULE mod, CallbackProc onEntry, bool mustSucceed) {
    if(g_entryHookCount == sizeof(g_entryHooks) / sizeof(g_entryHooks[0])) return false;
    entryHook_t &h = g_entryHooks[g_entryHookCount++];
    h.mod = mod;
    h.mustSucceed = mustSucceed;
    if(h.hook(mod, onEntry)) return true;
    --g_entryHookCount;  // the entry point was not replaced
    return false;
}

bool entryHook_t::hook(HMODULE mod, CallbackProc onEntry) {
    this->onEntry = onEntry;
    auto *nt = (IMAGE_NT_HEADERS *) (((IMAGE_DOS_HEADER *) mod)->e_lfanew + (std::byte *) mod);
    auto *entryPoint = nt->OptionalHeader.AddressOfEntryPoint + (uint8_t *) mod;
    // follow jump if any
    if(nt->OptionalHeader.AddressOfEntryPoint != 0) {
        // E9 ?? ?? ?? ??    jmp <rel32>
        auto *pos = (uint8_t *) entryPoint;
        if(*pos++ == 0xE9) entryPoint = (*(uint32_t *) pos) + (pos + 4);
    } else {
        entryPoint = nullptr;
    }
    pDllEntryPoint = (DllEntryPointProc) entryPoint;
    // at 32bit system RVA == 32bit value, void_p == 32bit value. And! ntdll does not check where AddressOfEntryPoint point
    DWORD replaced = (DWORD) ((uint8_t *) DllEntryPointReplace - (uint8_t *) mod);
    return writeMemory(&nt->OptionalHeader.AddressOfEntryPoint, &replaced, sizeof(replaced));
}


bool flameLoaderMain(HMODULE loader) {
    if(!g_resources.load(loader)) {
        log_err("[-] Failed to load resources");
        return false;
    }
    log_inf("Flame resources loaded v%s", g_resources.version.c_str());

    // The addresses of the map are valid for one executable only: look before the first write.
    executable::Identity identity;
    if(!executable::verify(GetModuleHandleA(NULL), g_resources.dkiiRelocs, identity)) {
        showRefusal(text::line("executable.title"), executable::refusal(identity));
        return false;
    }
    if(identity.known) {
        log_inf("game executable: %s; %u references verified", identity.known, (unsigned) identity.references);
    } else {
        log_warn("game executable: not a tested file (SHA-256 %s); all %u references agree with Flame's map, so it is accepted",
                 identity.sha256.empty() ? "unknown, the file could not be read" : identity.sha256.c_str(),
                 (unsigned) identity.references);
    }

    // modules: read what they declare and refuse a bad set before anything is loaded or patched
    if(!modules::inspect(g_resources.dkiiSyms)) return false;

    // I need to patch Flame.dll before dll entry call. Only way I see for now is to hook NtMapViewOfSection while calling LoadLibraryA
    SetDllDirectoryA("flame");
    HMODULE flame = HookedLoadLibraryA("Flame.dll", [](auto flame) -> bool {
        // Ok, I have a mapped dll and the entry point still hasn't been called
        // I still cant replace links because ntdll hasn't done the relocations yet
        // Relocate process will erase my links if I replace them now
        // I need to patch entry point and continue at the entry point begin
        return hookEntry(flame, [](auto flame) -> bool {
            // Finally! Relocations already applied and entry is not called in both PEs
            // we can now link Flame.dll and DKII-DX.exe together
            return patchMain(flame);
        }, true);  // not bound completely: no code of Flame.dll runs, not even its start-up
    });
    SetDllDirectoryA(NULL);

    if(flame == NULL) {
        DWORD lastError = GetLastError();
        log_err("[-] Failed to load flame dll. lastError: %08X", lastError);
        return false;
    }
    if(!g_entryHooks[0].hookResult) {
        log_err("[-] Entry hook failed");
        return false;
    }
    // modules: load them, bind them like Flame, apply their replacements
    if(!modules::load(g_dkiiRelocsByDst, g_flameImports, g_flameExports)) return false;
    return writeFailure() == nullptr;  // nothing goes on with a change that did not happen
}

// Why the loader failed, when Windows refused a change of memory. Whatever was written is in memory
// only: the process ends, and with it every change.
void reportWriteFailure() {
    if(refusalShown() || !writeFailure()) return;
    showRefusal(text::line("write.title"), text::line(writesDone() ? "write.partly" : "write.nothing", writeFailureArgs()));
}


BOOL WINAPI DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID lpvReserved) {
    switch(fdwReason) {
    case DLL_PROCESS_ATTACH:
        if (!CreateDirectory("flame", NULL) && GetLastError() != ERROR_ALREADY_EXISTS) {
            MessageBoxW(NULL, text::wide(text::line("loader.no_folder").shown).c_str(), text::wide(text::line("loader.title").shown).c_str(), MB_OK);
            return FALSE;
        }
        loader::log::init();
        initDependency();
        if(!flameLoaderMain(hinstDLL)) {
            reportWriteFailure();
            fflush(stdout);
            if(refusalShown()) {
                // The player has read why. Windows would add its own error window (0xc0000142) for a DLL
                // that refuses to load: not for this process any more.
                SetErrorMode(SetErrorMode(0) | SEM_FAILCRITICALERRORS);
                return FALSE;
            }
            MessageBoxW(NULL, text::wide(text::line("loader.failed").shown).c_str(), text::wide(text::line("loader.title").shown).c_str(), MB_OK);
            return FALSE;
        }
        log_inf("Flame loader succeeded");
        return TRUE;
        break;
    case DLL_THREAD_ATTACH:
        // Do thread-specific initialization.
        break;
    case DLL_THREAD_DETACH:
        // Do thread-specific cleanup.
        break;
    case DLL_PROCESS_DETACH:
        if (lpvReserved != nullptr) {
            break; // do not do cleanup if process termination scenario
        }
        // Perform any necessary cleanup.
        break;
    }
    return TRUE;
}
