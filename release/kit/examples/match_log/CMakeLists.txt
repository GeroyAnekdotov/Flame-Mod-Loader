cmake_minimum_required(VERSION 3.20)
project(match_log CXX)

# The kit: two folders up, or wherever -DFLAME_MODULE_SDK=<kit>/sdk/flame_module_sdk.cmake says.
set(FLAME_MODULE_SDK "${CMAKE_CURRENT_LIST_DIR}/../../sdk/flame_module_sdk.cmake" CACHE FILEPATH "flame_module_sdk.cmake of the module kit")
include("${FLAME_MODULE_SDK}")

flame_add_module(match_log match_log.cpp)
