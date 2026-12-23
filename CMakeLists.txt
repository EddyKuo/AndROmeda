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
        # Program icon (tools/icons/make_icons.py). Named IDI_ICON1 because Qt
        # looks the window icon up by that name; SDL uses the first icon of the
        # .exe, which this is.
        set(icon "${CMAKE_SOURCE_DIR}/tools/icons/${target}.ico")
        if(EXISTS "${icon}")
            set(rc "${CMAKE_CURRENT_BINARY_DIR}/${target}_icon.rc")
            file(WRITE "${rc}" "IDI_ICON1 ICON \"${icon}\"\n")
            target_sources(${target} PRIVATE "${rc}")
        endif()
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

# Cities made in Blender (docs/2-dev/25-programs/255-ro-city-design.md): the loader
# and renderer are part of ro_client; this adds their viewer and the exporter
# for the original maps.
option(RO_BUILD_CITY "Build the 3D city viewer (ro_city)" OFF)
if(RO_BUILD_CITY OR RO_BUILD_CLIENT)
    add_subdirectory(ro_city)
endif()

install(PROGRAMS tools/datagen/build_appearance.py DESTINATION .)
# The packet length table ro_client and ro_connect_test load from beside the
# program (tools/datagen/gen_packet_lengths.py, docs/2-dev/21-client/213-packet-table.md section 7).
install(FILES protocol/packet_lengths_20260219.txt DESTINATION .)
# minimap-markers: every NPC and warp the server loads, for the minimap
# (tools/datagen/build_map_npcs.py; docs/3-features/33-ui/335-minimap-markers.md).
# Built beside appearance_db.json in the build folder when the rathena
# submodule is checked out, and installed next to ro_client.
find_package(Python3 COMPONENTS Interpreter QUIET)
if(Python3_Interpreter_FOUND AND EXISTS "${CMAKE_SOURCE_DIR}/upstream/rathena/npc/re/scripts_main.conf")
    file(GLOB_RECURSE ro_map_npc_sources CONFIGURE_DEPENDS
         "${CMAKE_SOURCE_DIR}/upstream/rathena/npc/*.txt" "${CMAKE_SOURCE_DIR}/upstream/rathena/npc/*.conf"
         "${CMAKE_SOURCE_DIR}/ro_server/data/import/npc/*" "${CMAKE_SOURCE_DIR}/server/npc/*.txt")
    add_custom_command(OUTPUT "${CMAKE_BINARY_DIR}/map_npcs.tsv"
                       COMMAND ${Python3_EXECUTABLE} "${CMAKE_SOURCE_DIR}/tools/datagen/build_map_npcs.py"
                               --rathena "${CMAKE_SOURCE_DIR}/upstream/rathena"
                               --import "${CMAKE_SOURCE_DIR}/ro_server/data/import"
                               --out "${CMAKE_BINARY_DIR}/map_npcs.tsv"
                       DEPENDS "${CMAKE_SOURCE_DIR}/tools/datagen/build_map_npcs.py" ${ro_map_npc_sources}
                       COMMENT "map_npcs.tsv from the NPC scripts")
    add_custom_target(ro_map_npcs ALL DEPENDS "${CMAKE_BINARY_DIR}/map_npcs.tsv")
    install(FILES "${CMAKE_BINARY_DIR}/map_npcs.tsv" DESTINATION .)
endif()
install(PROGRAMS tools/datagen/build_map_npcs.py DESTINATION .)
# Usage guide for everything in dist/ (docs/1-guide/103-tools-usage.md).
install(FILES docs/1-guide/103-tools-usage.md DESTINATION . RENAME README-tools.md)
