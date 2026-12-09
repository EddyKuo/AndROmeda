cmake_minimum_required(VERSION 3.23)
project(ro_engine LANGUAGES CXX)
include(CTest)

# MSVC compiles one file at a time per project unless /MP is set; with the
# Visual Studio generator, `cmake --build build --config Release -j 16` also
# lets MSBuild build several projects at once (/m).
if(MSVC)
    add_compile_options(/MP)
endif()

# `cmake --install build --config Release` collects every program, the DLLs
# it needs and the Python generator in ./dist (flat, ready to run).
if(CMAKE_INSTALL_PREFIX_INITIALIZED_TO_DEFAULT)
    set(CMAKE_INSTALL_PREFIX "${CMAKE_SOURCE_DIR}/dist" CACHE PATH "Install directory" FORCE)
endif()
function(ro_install_program target)
    # BUNDLE: ro_studio is a MACOSX_BUNDLE; without a BUNDLE destination
    # install(TARGETS) stops the configure step on macOS.
    install(TARGETS ${target} RUNTIME DESTINATION . BUNDLE DESTINATION .)
    if(WIN32)
        # vcpkg copies the DLLs a program needs (zlib1.dll) next to it at build
        # time; FindZLIB's imported target does not name the DLL itself.
        # Single-config generators (Ninja) put CMakeFiles/ in the same folder;
        # without the EXCLUDE its empty tree is copied into dist/.
        install(DIRECTORY "$<TARGET_FILE_DIR:${target}>/" DESTINATION .
                FILES_MATCHING PATTERN "*.dll"
                PATTERN "CMakeFiles" EXCLUDE)
    endif()
endfunction()

add_subdirectory(ro_core)

option(RO_BUILD_GRF_TOOL "Build the GRF archive inspection tool" ON)
option(RO_BUILD_LUB_TOOLS "Build the offline Lua 5.1 data exporter" OFF)
option(RO_BUILD_APPEARANCE_AUDIT "Build the appearance table audit tool" OFF)
option(RO_BUILD_CONNECT_TEST "Build the headless rathena connection test (ro_connect_test)" ON)
if(RO_BUILD_GRF_TOOL OR RO_BUILD_LUB_TOOLS OR RO_BUILD_APPEARANCE_AUDIT OR RO_BUILD_CONNECT_TEST)
    add_subdirectory(tools)
endif()

option(RO_BUILD_STUDIO "Build the Qt 6 resource and paper doll viewer (ro_studio)" OFF)
if(RO_BUILD_STUDIO)
    add_subdirectory(ro_studio)
endif()

option(RO_BUILD_CLIENT "Build the SDL3 map viewer client (ro_client)" OFF)
if(RO_BUILD_CLIENT)
    add_subdirectory(ro_client)
endif()

install(PROGRAMS tools/datagen/build_appearance.py DESTINATION .)
# The packet length table ro_client and ro_connect_test load from beside the
# program (tools/datagen/gen_packet_lengths.py, docs/development/packet-table.md section 7).
install(FILES protocol/packet_lengths_20260219.txt DESTINATION .)
# Usage guide for everything in dist/ (docs/guides/12-tools-usage.md).
install(FILES docs/guides/12-tools-usage.md DESTINATION . RENAME README-tools.md)
