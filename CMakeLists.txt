cmake_minimum_required(VERSION 3.23)
project(ro_engine LANGUAGES CXX)
include(CTest)

# MSVC compiles one file at a time per project unless /MP is set; with the
# Visual Studio generator, `cmake --build build --config Release -j 16` also
# lets MSBuild build several projects at once (/m).
if(MSVC)
    add_compile_options(/MP)
endif()

# `cmake --install build --config Release` makes ./dist: what a release holds and
# nothing else, in the folders of docs/1-guide/110-dist-layout.md. The programs
# find their files there through ro_core (ro/data_files.hpp).
if(CMAKE_INSTALL_PREFIX_INITIALIZED_TO_DEFAULT)
    set(CMAKE_INSTALL_PREFIX "${CMAKE_SOURCE_DIR}/dist" CACHE PATH "Install directory" FORCE)
endif()
# The C++ runtime beside the programs, for a computer without Microsoft's package.
if(MSVC)
    set(CMAKE_INSTALL_SYSTEM_RUNTIME_LIBS_SKIP TRUE)
    include(InstallRequiredSystemLibraries)
    set(ro_runtime ${CMAKE_INSTALL_SYSTEM_RUNTIME_LIBS})
    list(FILTER ro_runtime INCLUDE REGEX "/(msvcp140|msvcp140_1|msvcp140_2|vcruntime140|vcruntime140_1)\\.dll$")
endif()
function(ro_install_program target)
    if(target STREQUAL "ro_client")
        set(place DESTINATION .)
    elseif(target STREQUAL "ro_studio")
        set(place DESTINATION studio)
    elseif(target STREQUAL "ro_grf_tool" OR target STREQUAL "ro_lub_dump")
        set(place DESTINATION tools/bin) # tools/datagen/build_tables.py runs them
    else()
        # Developers run these from the build folder; no release has them. To collect them somewhere:
        # cmake --install build --config Release --component tools --prefix FOLDER
        set(place DESTINATION tools/bin COMPONENT tools EXCLUDE_FROM_ALL)
    endif()
    # BUNDLE: ro_studio is a MACOSX_BUNDLE; without a BUNDLE destination
    # install(TARGETS) stops the configure step on macOS.
    install(TARGETS ${target} RUNTIME ${place} BUNDLE ${place})
    if(WIN32)
        # vcpkg copies the DLLs a program needs (zlib1.dll) next to it at build
        # time; FindZLIB's imported target does not name the DLL itself.
        # Single-config generators (Ninja) put CMakeFiles/ in the same folder;
        # without the EXCLUDE its empty tree is copied as well. dx*.dll: see
        # windeployqt in ro_studio/CMakeLists.txt.
        install(DIRECTORY "$<TARGET_FILE_DIR:${target}>/" ${place}
                FILES_MATCHING PATTERN "*.dll"
                PATTERN "CMakeFiles" EXCLUDE
                PATTERN "dxcompiler.dll" EXCLUDE
                PATTERN "dxil.dll" EXCLUDE)
        if(NOT target STREQUAL "ro_studio")
            list(FILTER ro_runtime EXCLUDE REGEX "msvcp140_[12]\\.dll$") # only Qt asks for these
        endif()
        if(ro_runtime)
            install(FILES ${ro_runtime} ${place})
        endif()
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

# The tables ro_client and ro_studio read. The packet lengths are in the
# repository (tools/datagen/gen_packet_lengths.py, docs/2-dev/21-client/213-packet-table.md section 7);
# the others are made by hand in the build folder (docs/2-dev/25-programs/257-data-generators-design.md
# section 2) and left out when they are not there. tools/release/tidy_dist.py has the same list.
install(FILES protocol/packet_lengths_20260219.txt DESTINATION data/tables)
foreach(table appearance_db.json twro_text.tsv ui_partials.tsv quest_db.tsv world_info.tsv shop_enchant_db.tsv map_npcs.tsv
              server_cells.tsv hat_effect_db.tsv item_delay_db.tsv mob_element_db.tsv pet_db.tsv agent_catalog.tsv
              mob_drops.tsv)
    install(FILES "${CMAKE_BINARY_DIR}/${table}" DESTINATION data/tables OPTIONAL)
endforeach()
# What makes these tables, with its manual (docs/1-guide/110-dist-layout.md section 4). The same folders below tools/ as
# here, because the scripts find each other by them. No Python beside them: they need nothing but Python itself.
install(FILES tools/datagen/build_tables.py tools/datagen/lub_json.py tools/datagen/audit_mechanics.py
              tools/datagen/build_agent_catalog.py tools/datagen/build_appearance.py tools/datagen/build_hat_effects.py
              tools/datagen/build_item_delays.py tools/datagen/build_map_npcs.py tools/datagen/build_mob_drops.py
              tools/datagen/build_mob_elements.py
              tools/datagen/build_pet_db.py tools/datagen/build_quest_db.py tools/datagen/own_quests.tsv
              tools/datagen/build_server_cells.py
              tools/datagen/build_shop_enchant_db.py tools/datagen/build_warper_npc.py
              tools/datagen/build_ui_partials.py tools/datagen/build_world_info.py
        DESTINATION tools/datagen)
install(DIRECTORY tools/twro_text DESTINATION tools FILES_MATCHING PATTERN "*.py" PATTERN "*.tsv" PATTERN "__pycache__" EXCLUDE)
install(FILES tools/testing/skill_sweep_list.py DESTINATION tools/testing)
install(FILES tools/package/tools_readme.txt DESTINATION tools RENAME "使用說明.txt")
# minimap-markers: every NPC and warp the server loads, for the minimap
# (tools/datagen/build_map_npcs.py; docs/3-features/33-ui/335-minimap-markers.md).
# Built beside appearance_db.json in the build folder when the rathena
# submodule is checked out.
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
endif()
# How to start, and the licences of the program and of what is linked into it.
if(WIN32)
    install(FILES tools/package/start_ro_client.bat tools/package/start_ro_server.bat DESTINATION .)
    install(FILES tools/package/build_tables.bat DESTINATION tools)
endif()
install(FILES tools/package/readme.txt DESTINATION . RENAME "說明.txt")
install(FILES LICENSE THIRD_PARTY_NOTICES.md DESTINATION licenses)
include(FetchContent)
foreach(library sdl3 stb cgltf dr_libs libwebp)
    FetchContent_GetProperties(${library} SOURCE_DIR folder)
    foreach(text LICENSE.txt LICENSE COPYING PATENTS)
        if(folder AND EXISTS "${folder}/${text}")
            string(REGEX REPLACE "\\.txt$" "" name "${library}-${text}")
            install(FILES "${folder}/${text}" DESTINATION licenses RENAME "${name}.txt")
        endif()
    endforeach()
endforeach()
foreach(library zlib nlohmann-json)
    set(text "${VCPKG_INSTALLED_DIR}/${VCPKG_TARGET_TRIPLET}/share/${library}/copyright")
    if(EXISTS "${text}")
        install(FILES "${text}" DESTINATION licenses RENAME "${library}-LICENSE.txt")
    endif()
endforeach()
