# Test module "alpha" of the module seam. A project of its own: it is compiled apart from Flame and
# from every other module, against the files a Flame build writes for module authors.
cmake_minimum_required(VERSION 3.25)
project(flame_test_module_alpha CXX)

set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded")  # static runtime: no runtime object is shared with Flame
include("${FLAME_MODULE_SDK}")  # flame_module_sdk.cmake of the Flame build

add_library(alpha SHARED alpha.cpp)
target_link_libraries(alpha PRIVATE flame_module)
