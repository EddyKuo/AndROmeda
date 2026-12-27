find_package(ZLIB REQUIRED)
find_package(nlohmann_json REQUIRED CONFIG)
if(NOT WIN32)
    find_package(Iconv REQUIRED)
endif()
add_library(ro_core STATIC src/grf.cpp src/grf_writer.cpp src/sprite.cpp src/gat.cpp src/gnd.cpp src/terrain.cpp src/rsw.cpp src/rsm.cpp src/paperdoll.cpp src/appearance.cpp src/rsm_pose.cpp src/rsm_mesh.cpp src/map_scene.cpp src/texture.cpp src/texture_hd.cpp src/sprite_raster.cpp src/protocol.cpp src/packets_gen.cpp src/net.cpp src/data_files.cpp src/char_select.cpp src/char_list_pages.cpp src/char_manage.cpp src/str.cpp src/mp3_table.cpp src/pincode.cpp
    src/gr2.cpp src/gr2_oodle0.cpp src/gr2_bink.cpp src/gr2_pose.cpp)
target_compile_features(ro_core PUBLIC cxx_std_20)
target_include_directories(ro_core PUBLIC include)
target_link_libraries(ro_core PRIVATE ZLIB::ZLIB nlohmann_json::nlohmann_json)
if(WIN32)
    target_link_libraries(ro_core PUBLIC ws2_32)
endif()
if(NOT WIN32)
    target_link_libraries(ro_core PRIVATE Iconv::Iconv)
endif()
if(WIN32)
    target_compile_definitions(ro_core PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN)
endif()

# WebP decoding for HD texture packs (ro/texture_hd.hpp,
# docs/3-features/31-render/313-hd-texture-pack.md). libwebp (BSD-3-Clause) is fetched at
# configure time like SDL3 in ro_client, pinned to the v1.6.0 release commit;
# only its decoder library (webpdecoder) is built and linked. EXCLUDE_FROM_ALL
# keeps its other targets out of the build and its install rules out of
# dist/. With RO_WITH_WEBP=OFF nothing is fetched and read_webp() throws.
option(RO_WITH_WEBP "Decode WebP map textures (HD texture packs) with a fetched libwebp" ON)
if(RO_WITH_WEBP)
    include(FetchContent)
    foreach(webp_option ANIM_UTILS CWEBP DWEBP GIF2WEBP IMG2WEBP VWEBP WEBPINFO LIBWEBPMUX WEBPMUX EXTRAS)
        set(WEBP_BUILD_${webp_option} OFF CACHE BOOL "" FORCE)
    endforeach()
    # SOURCE_SUBDIR names a folder without CMakeLists.txt: MakeAvailable only
    # downloads, and add_subdirectory below adds it with EXCLUDE_FROM_ALL
    # (FetchContent_Declare's own EXCLUDE_FROM_ALL needs CMake 3.28).
    FetchContent_Declare(libwebp
        GIT_REPOSITORY https://github.com/webmproject/libwebp.git
        GIT_TAG 4fa21912338357f89e4fd51cf2368325b59e9bd9 # v1.6.0
        SOURCE_SUBDIR ro-fetch-only)
    FetchContent_MakeAvailable(libwebp)
    add_subdirectory(${libwebp_SOURCE_DIR} ${libwebp_BINARY_DIR} EXCLUDE_FROM_ALL)
    target_link_libraries(ro_core PRIVATE webpdecoder)
    target_compile_definitions(ro_core PRIVATE RO_WITH_WEBP=1)
else()
    target_compile_definitions(ro_core PRIVATE RO_WITH_WEBP=0)
endif()
if(MSVC)
    # Sources and headers are UTF-8; without this MSVC reads them in the
    # system code page (cp950 here) and non-ASCII comments break parsing.
    target_compile_options(ro_core PUBLIC /utf-8)
endif()

if(BUILD_TESTING)
    find_package(Threads REQUIRED)
    # protocol/packets.yaml -> generated codecs (tools/datagen/gen_packets.py).
    add_executable(ro_packets_gen_test tests/packets_gen_test.cpp)
    target_link_libraries(ro_packets_gen_test PRIVATE ro_core nlohmann_json::nlohmann_json)
    # argv[1]: protocol/vectors, the .bin files the C# tests also read (PRD M0-2).
    add_test(NAME ro_packets_gen COMMAND ro_packets_gen_test ${PROJECT_SOURCE_DIR}/protocol/vectors)
    find_package(Python3 COMPONENTS Interpreter QUIET)
    if(Python3_FOUND)
        add_test(NAME ro_packets_gen_fresh
                 COMMAND ${Python3_EXECUTABLE} ${PROJECT_SOURCE_DIR}/tools/datagen/gen_packets.py --check)
        # protocol/packet_lengths_20260219.txt (tools/datagen/gen_packet_lengths.py):
        # header, no ID twice, agrees with packets.yaml; and every difference from
        # roBrowserLegacy's table is listed (skipped when upstream/ is empty).
        add_test(NAME ro_packet_lengths
                 COMMAND ${Python3_EXECUTABLE} ${PROJECT_SOURCE_DIR}/tools/testing/check_packet_lengths.py
                         table ${PROJECT_SOURCE_DIR})
        add_test(NAME ro_packet_lengths_vs_robrowser
                 COMMAND ${Python3_EXECUTABLE} ${PROJECT_SOURCE_DIR}/tools/testing/check_packet_lengths.py
                         robrowser ${PROJECT_SOURCE_DIR})
        set_tests_properties(ro_packet_lengths_vs_robrowser PROPERTIES SKIP_RETURN_CODE 77)
    endif()

    add_executable(ro_grf_test tests/grf_test.cpp)
    target_link_libraries(ro_grf_test PRIVATE ro_core ZLIB::ZLIB Threads::Threads)
    add_test(NAME ro_grf COMMAND ro_grf_test)

    add_executable(ro_grf_writer_test tests/grf_writer_test.cpp)
    target_link_libraries(ro_grf_writer_test PRIVATE ro_core ZLIB::ZLIB)
    add_test(NAME ro_grf_writer COMMAND ro_grf_writer_test)

    add_executable(ro_grf_cipher_test tests/grf_cipher_test.cpp)
    target_link_libraries(ro_grf_cipher_test PRIVATE ro_core ZLIB::ZLIB)
    add_test(NAME ro_grf_cipher COMMAND ro_grf_cipher_test)

    add_executable(ro_appearance_test tests/appearance_test.cpp)
    target_link_libraries(ro_appearance_test PRIVATE ro_core)
    add_test(NAME ro_appearance COMMAND ro_appearance_test)

    add_executable(ro_paperdoll_test tests/paperdoll_test.cpp)
    target_link_libraries(ro_paperdoll_test PRIVATE ro_core)
    add_test(NAME ro_paperdoll COMMAND ro_paperdoll_test)

    add_executable(ro_map_scene_test tests/map_scene_test.cpp)
    target_link_libraries(ro_map_scene_test PRIVATE ro_core)
    add_test(NAME ro_map_scene COMMAND ro_map_scene_test)

    add_executable(ro_sprite_raster_test tests/sprite_raster_test.cpp)
    target_link_libraries(ro_sprite_raster_test PRIVATE ro_core)
    add_test(NAME ro_sprite_raster COMMAND ro_sprite_raster_test)

    add_executable(ro_sprite_test tests/sprite_test.cpp)
    target_link_libraries(ro_sprite_test PRIVATE ro_core)
    add_test(NAME ro_sprite COMMAND ro_sprite_test)

    add_executable(ro_texture_test tests/texture_test.cpp)
    target_link_libraries(ro_texture_test PRIVATE ro_core)
    add_test(NAME ro_texture COMMAND ro_texture_test)

    # HD texture packs: WebP magic and decoding, the magenta fringe rule, fit_texture.
    add_executable(ro_texture_hd_test tests/texture_hd_test.cpp)
    target_link_libraries(ro_texture_hd_test PRIVATE ro_core)
    add_test(NAME ro_texture_hd COMMAND ro_texture_hd_test)

    add_executable(ro_str_test tests/str_test.cpp)
    target_link_libraries(ro_str_test PRIVATE ro_core)
    add_test(NAME ro_str COMMAND ro_str_test)

    add_executable(ro_protocol_test tests/protocol_test.cpp)
    target_link_libraries(ro_protocol_test PRIVATE ro_core)
    add_test(NAME ro_protocol COMMAND ro_protocol_test)

    add_executable(ro_char_select_test tests/char_select_test.cpp)
    target_link_libraries(ro_char_select_test PRIVATE ro_core)
    add_test(NAME ro_char_select COMMAND ro_char_select_test)

    # review ro_core#8/#9: Connection against a local listening socket.
    add_executable(ro_net_test tests/net_test.cpp)
    target_link_libraries(ro_net_test PRIVATE ro_core Threads::Threads)
    if(WIN32)
        target_compile_definitions(ro_net_test PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN)
    endif()
    add_test(NAME ro_net COMMAND ro_net_test)

    # Where an installed dist/ and a source tree keep their files (ro/data_files.hpp).
    add_executable(ro_data_files_test tests/data_files_test.cpp)
    target_link_libraries(ro_data_files_test PRIVATE ro_core)
    add_test(NAME ro_data_files COMMAND ro_data_files_test)

    add_executable(ro_rsw_test tests/rsw_test.cpp)
    target_link_libraries(ro_rsw_test PRIVATE ro_core)
    add_test(NAME ro_rsw COMMAND ro_rsw_test)

    add_executable(ro_rsm_pose_test tests/rsm_pose_test.cpp)
    target_link_libraries(ro_rsm_pose_test PRIVATE ro_core)
    add_test(NAME ro_rsm_pose COMMAND ro_rsm_pose_test)

    add_executable(ro_mp3_table_test tests/mp3_table_test.cpp)
    target_link_libraries(ro_mp3_table_test PRIVATE ro_core)
    add_test(NAME ro_mp3_table COMMAND ro_mp3_table_test)

    # Granny 2 models: built files always; the twRO files when assets/twro is
    # found above the source tree (or RO_TWRO_ASSETS), skipped otherwise.
    add_executable(ro_gr2_test tests/gr2_test.cpp)
    target_link_libraries(ro_gr2_test PRIVATE ro_core nlohmann_json::nlohmann_json)
    target_compile_definitions(ro_gr2_test PRIVATE RO_SOURCE_DIR="${PROJECT_SOURCE_DIR}")
    add_test(NAME ro_gr2 COMMAND ro_gr2_test)
endif()

# Manual survey over local, Git-ignored resources (assets/twro); not run by CTest.
option(RO_BUILD_MAP_SURVEY "Build the manual twRO map survey" OFF)
if(RO_BUILD_MAP_SURVEY)
    add_executable(ro_map_survey tests/manual_map_survey.cpp)
    target_link_libraries(ro_map_survey PRIVATE ro_core)
    ro_install_program(ro_map_survey)
    # Maps with RSW ambient sounds and RSM 2.3 UV-track models (ambient-uv).
    add_executable(ro_map_media_scan tests/manual_map_media_scan.cpp)
    target_link_libraries(ro_map_media_scan PRIVATE ro_core)
endif()
