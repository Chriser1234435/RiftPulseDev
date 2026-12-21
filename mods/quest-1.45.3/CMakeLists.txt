cmake_minimum_required(VERSION 3.22)

option(QUEST "Build for quest" ON)

# Globals
# Current beatsaber-hook headers use std::expected (C++23).
set(CMAKE_CXX_STANDARD 26)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_EXPORT_COMPILE_COMMANDS TRUE)

set(SOURCE_DIR ${CMAKE_CURRENT_SOURCE_DIR}/src)
set(INCLUDE_DIR ${CMAKE_CURRENT_SOURCE_DIR}/include)

add_compile_options(-frtti -fexceptions -fvisibility=hidden -fPIE -fPIC)

# Include. Include order matters!
include(${CMAKE_CURRENT_SOURCE_DIR}/cmake/utils.cmake)
include(${CMAKE_CURRENT_SOURCE_DIR}/cmake/qpm.cmake)

option(RIFTPULSE_ENABLE_LTO "Enable link-time optimization for RiftPulse Quest builds" OFF)

if(${CMAKE_BUILD_TYPE} STREQUAL "RELEASE" OR ${CMAKE_BUILD_TYPE} STREQUAL "RelWithDebInfo" OR ${CMAKE_BUILD_TYPE} STREQUAL "MinSizeRel")
        # Keep the release optimization level. LTO is opt-in because it is
        # substantially slower on the large IL2CPP translation unit.
        add_compile_options(-O3)
        if(RIFTPULSE_ENABLE_LTO)
                set(CMAKE_INTERPROCEDURAL_OPTIMIZATION TRUE)
                add_compile_options(-flto)
        endif()
endif()

if(${CMAKE_BUILD_TYPE} STREQUAL "DEBUG" OR ${CMAKE_BUILD_TYPE} STREQUAL "RelWithDebInfo")
        add_compile_options(-g)
endif()

# Targets
if(QUEST)
        include(${CMAKE_CURRENT_SOURCE_DIR}/cmake/targets/quest.cmake)
        # Android cross-compilation: keep CMake ABI probes as static libraries.
        set(CMAKE_TRY_COMPILE_TARGET_TYPE STATIC_LIBRARY)
endif()

# Post build
include(${CMAKE_CURRENT_SOURCE_DIR}/cmake/strip.cmake)

# stop symbols leaking
# TODO: Fix
# add_link_options(-Wl, --exclude-libs, ALL)
project( riftpulse
        VERSION ${PACKAGE_VERSION})

add_compile_definitions(MOD_ID="${CMAKE_PROJECT_NAME}")
add_compile_definitions(VERSION="${CMAKE_PROJECT_VERSION}")

# Set COMPILE_ID for qpm purposes
set(COMPILE_ID ${CMAKE_PROJECT_NAME})

# recursively get all src files
RECURSE_FILES(cpp_file_list ${SOURCE_DIR}/*.cpp)
RECURSE_FILES(c_file_list ${SOURCE_DIR}/*.c)

add_library(
        ${CMAKE_PROJECT_NAME}
        SHARED
        ${cpp_file_list}
        ${c_file_list}
)

# for inline hook
target_link_libraries(${CMAKE_PROJECT_NAME} PRIVATE -llog z)

target_include_directories(${CMAKE_PROJECT_NAME} PRIVATE ${INCLUDE_DIR})
target_include_directories(${CMAKE_PROJECT_NAME} PRIVATE ${SHARED_DIR})

# beatsaber hook inline hook

RECURSE_FILES(src_inline_hook_beatsaber_hook_local_extra_c ${EXTERN_DIR}/includes/beatsaber-hook/shared/inline-hook/*.c)
RECURSE_FILES(src_inline_hook_beatsaber_hook_local_extra_cpp ${EXTERN_DIR}/includes/beatsaber-hook/shared/inline-hook/*.cpp)

target_sources(${COMPILE_ID} PRIVATE ${src_inline_hook_beatsaber_hook_local_extra_c})
target_sources(${COMPILE_ID} PRIVATE ${src_inline_hook_beatsaber_hook_local_extra_cpp})


# RiftPulse optional module shared libraries. Core remains the only menu/pairing dependency.
foreach(RIFTPULSE_MODULE IN ITEMS chat bsr audio)
    add_library(riftpulse-${RIFTPULSE_MODULE} SHARED
        ${CMAKE_CURRENT_SOURCE_DIR}/modules/${RIFTPULSE_MODULE}_module.cpp)
    target_include_directories(riftpulse-${RIFTPULSE_MODULE} PRIVATE
        ${INCLUDE_DIR} ${SHARED_DIR} ${EXTERN_DIR}/includes)
    target_compile_options(riftpulse-${RIFTPULSE_MODULE} PRIVATE
        -frtti -fexceptions -fvisibility=hidden -fPIE -fPIC)
    target_link_libraries(riftpulse-${RIFTPULSE_MODULE} PRIVATE -llog z -ldl)
    set_target_properties(riftpulse-${RIFTPULSE_MODULE} PROPERTIES
        OUTPUT_NAME "riftpulse-${RIFTPULSE_MODULE}")
endforeach()