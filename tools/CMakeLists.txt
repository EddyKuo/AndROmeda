if(RO_BUILD_GRF_TOOL)
    add_executable(ro_grf_tool src/grf_tool.cpp)
    target_link_libraries(ro_grf_tool PRIVATE ro_core)
    if(WIN32)
        target_link_libraries(ro_grf_tool PRIVATE shell32)
    endif()
    ro_install_program(ro_grf_tool)
endif()

if(RO_BUILD_APPEARANCE_AUDIT)
    find_package(nlohmann_json REQUIRED CONFIG)
    add_executable(ro_appearance_audit src/appearance_audit.cpp)
    target_link_libraries(ro_appearance_audit PRIVATE ro_core nlohmann_json::nlohmann_json)
    if(WIN32)
        target_link_libraries(ro_appearance_audit PRIVATE shell32)
    endif()
    ro_install_program(ro_appearance_audit)
endif()

if(RO_BUILD_CONNECT_TEST)
    add_executable(ro_connect_test src/connect_test.cpp)
    target_link_libraries(ro_connect_test PRIVATE ro_core)
    if(WIN32)
        target_link_libraries(ro_connect_test PRIVATE shell32)
    endif()
    ro_install_program(ro_connect_test)
endif()

if(BUILD_TESTING)
    add_executable(ro_connect_timing_test tests/connect_timing_test.cpp)
    target_include_directories(ro_connect_timing_test PRIVATE src)
    target_compile_features(ro_connect_timing_test PRIVATE cxx_std_20)
    add_test(NAME ro_connect_timing COMMAND ro_connect_timing_test)
endif()

# Python self-tests of the tools (need Pillow). Skipped when no Python 3 is found.
find_package(Python3 COMPONENTS Interpreter QUIET)
if(Python3_Interpreter_FOUND AND BUILD_TESTING)
    add_test(NAME ro_refactor_baseline_selftest
             COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/testing/test_refactor_baseline.py)
    add_test(NAME ro_agent_stalls_selftest
             COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/testing/test_agent_stalls.py)
    add_test(NAME ro_agent_trips_selftest
             COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/testing/test_agent_trips.py)
    add_test(NAME ro_datagen_parsers_selftest
             COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/testing/test_datagen_parsers.py)
    # minimap-markers: the NPC / warp list from the NPC scripts (tools/datagen/build_map_npcs.py).
    add_test(NAME ro_build_map_npcs_selftest
             COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/testing/test_build_map_npcs.py)
    add_test(NAME ro_build_tables_selftest
             COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/testing/test_build_tables.py)
    if(EXISTS ${CMAKE_CURRENT_SOURCE_DIR}/release/test_tidy_dist.py) # not in the public source
        add_test(NAME ro_tidy_dist_selftest
                 COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/release/test_tidy_dist.py)
        add_test(NAME ro_export_public_selftest
                 COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/release/test_export_public.py)
    endif()
    # Needs numpy and scipy as well; exits 77 (skipped) without them.
    add_test(NAME ro_build_hd_pack_selftest
             COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/testing/test_build_hd_pack.py)
    set_tests_properties(ro_build_hd_pack_selftest PROPERTIES SKIP_RETURN_CODE 77)
    add_test(NAME ro_render_no_send
             COMMAND ${Python3_EXECUTABLE} ${CMAKE_CURRENT_SOURCE_DIR}/testing/check_render_no_send.py ${PROJECT_SOURCE_DIR})
endif()

if(NOT RO_BUILD_LUB_TOOLS)
    return()
endif()

enable_language(C)
include(FetchContent)
find_package(nlohmann_json REQUIRED CONFIG)
FetchContent_Declare(ro_lua51
    URL https://www.lua.org/ftp/lua-5.1.5.tar.gz
    URL_HASH SHA256=2640fc56a795f29d28ef15e13c34a47e223960b0240e8cb0a82d9b0738695333
    DOWNLOAD_EXTRACT_TIMESTAMP FALSE)
FetchContent_MakeAvailable(ro_lua51)

set(lua_source "${ro_lua51_SOURCE_DIR}/src")
file(READ "${lua_source}/lundump.c" lua_undump)
string(REPLACE " const char* name;" " const char* name;\n unsigned char string_width;" lua_undump "${lua_undump}")
string(REPLACE " size_t size;\n LoadVar(S,size);"
    " size_t size;\n if (S->string_width == 4) { unsigned int size32; LoadVar(S,size32); size=size32; }\n else { LoadVar(S,size); }"
    lua_undump "${lua_undump}")
string(REPLACE " IF (memcmp(h,s,LUAC_HEADERSIZE)!=0, \"bad header\");"
    " S->string_width=(unsigned char)s[8];\n if (s[8]==4) h[8]=4;\n IF (memcmp(h,s,LUAC_HEADERSIZE)!=0, \"bad header\");"
    lua_undump "${lua_undump}")
# string(REPLACE) never fails; stop if a different Lua tarball left the loader unpatched.
foreach(marker "unsigned char string_width;" "if (S->string_width == 4)" "S->string_width=(unsigned char)s[8];")
    string(FIND "${lua_undump}" "${marker}" marker_found)
    if(marker_found EQUAL -1)
        message(FATAL_ERROR "lundump.c patch did not apply: ${marker}")
    endif()
endforeach()
file(WRITE "${CMAKE_CURRENT_BINARY_DIR}/lundump.c" "${lua_undump}")

set(lua_core lapi lcode ldebug ldo ldump lfunc lgc llex lmem lobject lopcodes lparser
             lstate lstring ltable ltm lvm lzio lauxlib lbaselib ltablib lstrlib lmathlib)
list(TRANSFORM lua_core PREPEND "${lua_source}/")
list(TRANSFORM lua_core APPEND ".c")
add_library(ro_lua51 STATIC ${lua_core} "${CMAKE_CURRENT_BINARY_DIR}/lundump.c")
target_include_directories(ro_lua51 PUBLIC "${lua_source}")
if(UNIX)
    # lmathlib calls sin/pow/sqrt...; strict linkers (lld, --as-needed, musl)
    # need libm named explicitly.
    target_link_libraries(ro_lua51 PRIVATE m)
endif()
add_executable(ro_lub_dump src/lub_dump.cpp)
target_compile_features(ro_lub_dump PRIVATE cxx_std_20)
target_link_libraries(ro_lub_dump PRIVATE ro_core ro_lua51 nlohmann_json::nlohmann_json)
if(WIN32)
    target_link_libraries(ro_lub_dump PRIVATE shell32)
endif()
ro_install_program(ro_lub_dump)

if(BUILD_TESTING)
    add_executable(ro_lub_dump_test tests/lub_dump_test.cpp)
    target_compile_features(ro_lub_dump_test PRIVATE cxx_std_20)
    target_link_libraries(ro_lub_dump_test PRIVATE ro_lua51)
    add_test(NAME ro_lub_dump COMMAND ro_lub_dump_test $<TARGET_FILE:ro_lub_dump>)
    # Before the sticky instruction hook a pcall loop never ended.
    set_tests_properties(ro_lub_dump PROPERTIES TIMEOUT 120)
endif()
