# Fixtures the loader must refuse. One source, compiled once per case. For the offline test only.
cmake_minimum_required(VERSION 3.25)
project(flame_test_module_rejects CXX)

set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded")
include("${FLAME_MODULE_SDK}")

foreach(case IN ITEMS
        gamma            # replaces the function "beta" replaces
        delta            # replaces the function of Flame that "alpha" replaces
        stale_revision   # built for another revision of Flame
        stale_interface  # built against another engine interface
        other_compiler   # built with a compiler older than Visual Studio 2022
        newer_compiler   # built with a compiler newer than it
        other_abi        # built for another version of the module interface
        bad_id           # an id with characters that are not allowed
        unknown_export   # exports something that is not a game function
        plain            # a DLL that is not a module at all
        option_name      # declares an option with a name that is not allowed
        option_twice     # declares the same option twice
        option_type      # declares an option of an unknown type
        option_default)  # declares a switch whose default is neither on nor off
    string(TOUPPER "${case}" CASE)
    add_library(${case} SHARED rejects.cpp)
    target_compile_definitions(${case} PRIVATE REJECT_${CASE}=1)
    target_link_libraries(${case} PRIVATE flame_module)
endforeach()

# Modules that import what a module must not import. The import library of each case is made from a
# definition file here, so that the DLL really carries the import; the named DLL need not exist.
function(reject_import case dll exports)
    string(TOUPPER "${case}" CASE)
    set(def ${CMAKE_CURRENT_BINARY_DIR}/${case}_import.def)
    set(lib ${CMAKE_CURRENT_BINARY_DIR}/${case}_import.lib)
    file(WRITE ${def} "LIBRARY ${dll}\nEXPORTS\n    ${exports}\n")
    add_custom_command(OUTPUT ${lib} DEPENDS ${def}
            COMMAND ${CMAKE_AR} /nologo /machine:x86 /def:${def} /out:${lib}
            COMMENT "import library of the fixture ${case}")
    add_custom_target(${case}_import DEPENDS ${lib})
    add_library(${case} SHARED rejects.cpp)
    add_dependencies(${case} ${case}_import)
    target_compile_definitions(${case} PRIVATE REJECT_${CASE}=1)
    target_link_libraries(${case} PRIVATE ${lib} flame_module)  # before Flame's own libraries
endfunction()
reject_import(import_loader PATCH.dll "loader_secret")                    # from Flame's loader
reject_import(import_flame_own Flame.dll "flame_internal")               # from Flame.dll, not part of the game
reject_import(import_flame_game Flame.dll "?getGameTick@CWorld@dk2@@QAEIXZ")  # a game function Flame does not implement
reject_import(import_unknown DKII.dll "not_in_the_game")                 # from the game, unknown to Flame's map
reject_import(import_number DKII.dll "by_number @7 NONAME")              # from the game, by number
reject_import(import_module alpha.dll "helper_of_alpha")                 # from another module
