# Test module "recorder" of module interface 2: options, services, and every event with its data.
cmake_minimum_required(VERSION 3.25)
project(flame_test_module_recorder CXX)

set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded")
include("${FLAME_MODULE_SDK}")

add_library(recorder SHARED recorder.cpp)
target_link_libraries(recorder PRIVATE flame_module)
