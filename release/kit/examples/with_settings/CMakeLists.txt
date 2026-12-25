cmake_minimum_required(VERSION 3.20)
project(welcome CXX)

# The kit: two folders up, or wherever -DFLAME_MODULE_SDK=<kit>/sdk/flame_module_sdk.cmake says.
set(FLAME_MODULE_SDK "${CMAKE_CURRENT_LIST_DIR}/../../sdk/flame_module_sdk.cmake" CACHE FILEPATH "flame_module_sdk.cmake of the module kit")
include("${FLAME_MODULE_SDK}")

flame_add_module(welcome welcome.cpp)

# The configurator is an ordinary program. It needs nothing of the kit, and could be written in any language.
# build.cmd puts what lies in build\configurator into the folder "configurator" of the mod.
add_executable(welcome_settings WIN32 configurator.cpp)
target_compile_definitions(welcome_settings PRIVATE UNICODE _UNICODE)
set_target_properties(welcome_settings PROPERTIES
        MSVC_RUNTIME_LIBRARY "MultiThreaded"
        RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/configurator")
