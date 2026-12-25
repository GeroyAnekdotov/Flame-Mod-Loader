//
// Module seam: the DLLs of flame\modules are loaded next to Flame.dll and bound like it.
//

#ifndef FLAME_LOADER_MODULES_H
#define FLAME_LOADER_MODULES_H

#include <Windows.h>
#include <map>
#include <string>
#include <vector>

#include "Symbol.h"
#include "VaReloc.h"
#include "text.h"

// implemented in main.cpp, shared with Flame.dll's own loading
typedef bool (*CallbackProc)(HMODULE base);
HMODULE HookedLoadLibraryA(_In_ LPCSTR lpLibFileName, CallbackProc onMapped);
bool hookEntry(HMODULE mod, CallbackProc onEntry, bool mustSucceed);
bool collectImports(HMODULE mod, std::map<std::string, void *> &imports);
void collectExports(HMODULE mod, std::map<std::string, void *> &exports);
size_t redirectReferences(std::vector<VaReloc> &relocsByDst, const Symbol &s, void *target);
// Every change of memory that is not the loader's own. False: Windows refused, nothing was written there.
bool writeMemory(void *at, const void *bytes, size_t size);
bool writeSlot(void *slot, uint32_t value);
const char *writeFailure();  // the first refused change, or null
std::vector<text::Arg> writeFailureArgs();  // the same for a text: {address}, {size}, {error}
size_t writesDone();
// One message to the player; the loader fails after it and the process does not go on.
void showRefusal(const text::Line &title, const text::Line &body);
bool refusalShown();

namespace modules {

    // Reads every DLL of flame\modules without running it - descriptor, claims, imports, options -
    // and decides whether the set can be loaded. Changes nothing. False: the reasons were shown and
    // the game must not start.
    bool inspect(const std::vector<Symbol> &dkiiSyms);

    // Loads the inspected modules, binds their imports, applies their replacements and hands the
    // result to Flame.dll. Does nothing when there is no module.
    bool load(
        std::vector<VaReloc> &relocsByDst,
        const std::map<std::string, void *> &flameImports,
        const std::map<std::string, void *> &flameExports);

}

#endif  // FLAME_LOADER_MODULES_H
