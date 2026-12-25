//
// Fixtures the loader must refuse, each for one reason. FOR THE OFFLINE TEST ONLY.
// The descriptors are written by hand where the FLAME_MODULE macro would not let the mistake through.
//

#include <dk2/utils/AABB.h>
#include <dk2/MyManufactureList.h>

#include <flame_module.h>

#define DESCRIPTOR(ABI, MSC, REVISION, INTERFACE, ID) \
    extern "C" const FlameHost *flame_host = nullptr; \
    extern "C" __declspec(dllexport) const FlameModuleInfo flame_module = { \
        ABI, MSC, REVISION, INTERFACE, ID, "1.0", nullptr, &flame_host}

#if REJECT_GAMMA  // a second owner for 0052D3A0, which "beta" replaces
FLAME_MODULE("gamma", "1.0", nullptr);
BOOL dk2::AABB::contains(AABB *other) {
    FLAME_REPLACES;
    return other != nullptr;
}

#elif REJECT_DELTA  // a second owner for 00506B70, which "alpha" replaces
FLAME_MODULE("delta", "1.0", nullptr);
int dk2::MyManufactureList::getPercentCompleted(uint16_t) {
    FLAME_REPLACES;
    return 0;
}

#elif REJECT_STALE_REVISION  // the newer upstream revision of Flame
DESCRIPTOR(FLAME_MODULE_ABI, _MSC_VER, "033726e0000000000000000000000000000000000", FLAME_BUILD_INTERFACE, "stale-revision");

#elif REJECT_STALE_INTERFACE
DESCRIPTOR(FLAME_MODULE_ABI, _MSC_VER, FLAME_BUILD_REVISION,
           "0000000000000000000000000000000000000000000000000000000000000000", "stale-interface");

#elif REJECT_OTHER_COMPILER  // Visual Studio 2019
DESCRIPTOR(FLAME_MODULE_ABI, 1929, FLAME_BUILD_REVISION, FLAME_BUILD_INTERFACE, "other-compiler");

#elif REJECT_NEWER_COMPILER  // the first version after Visual Studio 2022
DESCRIPTOR(FLAME_MODULE_ABI, 1950, FLAME_BUILD_REVISION, FLAME_BUILD_INTERFACE, "newer-compiler");

#elif REJECT_OTHER_ABI
DESCRIPTOR(FLAME_MODULE_ABI + 1, _MSC_VER, FLAME_BUILD_REVISION, FLAME_BUILD_INTERFACE, "other-abi");

#elif REJECT_BAD_ID
DESCRIPTOR(FLAME_MODULE_ABI, _MSC_VER, FLAME_BUILD_REVISION, FLAME_BUILD_INTERFACE, "Bad Id!");

#elif REJECT_UNKNOWN_EXPORT
FLAME_MODULE("unknown-export", "1.0", nullptr);
extern "C" __declspec(dllexport) int __cdecl helper_for_other_mods() { return 1; }

#elif REJECT_PLAIN
extern "C" __declspec(dllexport) int __cdecl some_function() { return 1; }

// ---- module interface 2: options ----
#elif REJECT_OPTION_NAME
static const FlameOptionDecl options[] = {{"Bad Name", FLAME_OPTION_INT, nullptr, 1, 0.0f, nullptr}};
FLAME_MODULE_WITH_OPTIONS("option-name", "1.0", nullptr, options, 1);

#elif REJECT_OPTION_TWICE
static const FlameOptionDecl options[] = {{"speed", FLAME_OPTION_INT, nullptr, 1, 0.0f, nullptr},
                                          {"speed", FLAME_OPTION_FLOAT, nullptr, 0, 2.0f, nullptr}};
FLAME_MODULE_WITH_OPTIONS("option-twice", "1.0", nullptr, options, 2);

#elif REJECT_OPTION_TYPE
static const FlameOptionDecl options[] = {{"speed", 9, nullptr, 1, 0.0f, nullptr}};
FLAME_MODULE_WITH_OPTIONS("option-type", "1.0", nullptr, options, 1);

#elif REJECT_OPTION_DEFAULT
static const FlameOptionDecl options[] = {{"enabled", FLAME_OPTION_BOOL, nullptr, 2, 0.0f, nullptr}};
FLAME_MODULE_WITH_OPTIONS("option-default", "1.0", nullptr, options, 1);

// ---- module interface 2: imports. The import is used in init, which never runs ----
#elif REJECT_IMPORT_LOADER
extern "C" __declspec(dllimport) int __cdecl loader_secret();
static void __cdecl init(const FlameHost *) { loader_secret(); }
FLAME_MODULE("import-loader", "1.0", init);

#elif REJECT_IMPORT_FLAME_OWN
extern "C" __declspec(dllimport) int __cdecl flame_internal();
static void __cdecl init(const FlameHost *) { flame_internal(); }
FLAME_MODULE("import-flame-own", "1.0", init);

#elif REJECT_IMPORT_FLAME_GAME
#include <dk2/CWorld.h>
#include <dk2_globals.h>
static void __cdecl init(const FlameHost *) { dk2::g_pCWorld->getGameTick(); }
FLAME_MODULE("import-flame-game", "1.0", init);

#elif REJECT_IMPORT_UNKNOWN
extern "C" __declspec(dllimport) int __cdecl not_in_the_game();
static void __cdecl init(const FlameHost *) { not_in_the_game(); }
FLAME_MODULE("import-unknown", "1.0", init);

#elif REJECT_IMPORT_NUMBER
extern "C" __declspec(dllimport) int __cdecl by_number();
static void __cdecl init(const FlameHost *) { by_number(); }
FLAME_MODULE("import-number", "1.0", init);

#elif REJECT_IMPORT_MODULE
extern "C" __declspec(dllimport) int __cdecl helper_of_alpha();
static void __cdecl init(const FlameHost *) { helper_of_alpha(); }
FLAME_MODULE("import-module", "1.0", init);

#endif
