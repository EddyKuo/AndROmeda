# 3D cities made in Blender (docs/2-dev/25-programs/255-ro-city-design.md).
#   ro_city          reads a glTF city and draws it with OpenGL 3.3
#   ro_city_viewer   shows one in a window
#   ro_city_export   turns an original map into glTF, for Blender
include(FetchContent)
if(NOT TARGET SDL3::SDL3)
    # The same SDL as ro_client (ro_client/CMakeLists.txt).
    set(SDL_SHARED OFF CACHE BOOL "" FORCE)
    set(SDL_STATIC ON CACHE BOOL "" FORCE)
    set(SDL_TEST_LIBRARY OFF CACHE BOOL "" FORCE)
    FetchContent_Declare(SDL3
        GIT_REPOSITORY https://github.com/libsdl-org/SDL.git
        GIT_TAG release-3.4.22
        GIT_SHALLOW ON)
    FetchContent_MakeAvailable(SDL3)
endif()
FetchContent_Declare(stb
    GIT_REPOSITORY https://github.com/nothings/stb.git
    GIT_TAG 6b5799bae8a1fe3792691ef4b72ae26434c3e799)
# cgltf (MIT) reads glTF; header only.
FetchContent_Declare(cgltf
    GIT_REPOSITORY https://github.com/jkuhlmann/cgltf.git
    GIT_TAG v1.15
    GIT_SHALLOW ON
    SOURCE_SUBDIR ro-fetch-only)
FetchContent_MakeAvailable(stb cgltf)
find_package(OpenGL REQUIRED)

add_library(ro_city STATIC src/city.cpp src/scatter.cpp src/scatter.hpp src/tufts.hpp src/renderer.cpp
            src/sky.cpp src/survey.cpp src/survey.hpp src/water.cpp src/water_shaders.hpp include/ro_city/water.hpp src/river.cpp include/ro_city/river.hpp src/casters.cpp include/ro_city/casters.hpp src/shader_parts.hpp include/ro_city/sky.hpp src/walk_grid.cpp
            include/ro_city/city.hpp include/ro_city/renderer.hpp include/ro_city/walk_grid.hpp)
target_compile_features(ro_city PUBLIC cxx_std_20)
target_include_directories(ro_city PUBLIC include)
target_include_directories(ro_city SYSTEM PRIVATE ${cgltf_SOURCE_DIR} ${stb_SOURCE_DIR})
target_link_libraries(ro_city PRIVATE SDL3::SDL3 OpenGL::GL)

if(RO_BUILD_CITY)
# Dear ImGui (MIT) draws the viewer's panel; not used by the library.
FetchContent_Declare(imgui
    GIT_REPOSITORY https://github.com/ocornut/imgui.git
    GIT_TAG v1.93.1
    GIT_SHALLOW ON)
FetchContent_MakeAvailable(imgui)
find_package(nlohmann_json REQUIRED CONFIG)
add_executable(ro_city_viewer viewer/main.cpp viewer/viewer_math.hpp
               ${imgui_SOURCE_DIR}/imgui.cpp ${imgui_SOURCE_DIR}/imgui_draw.cpp ${imgui_SOURCE_DIR}/imgui_tables.cpp
               ${imgui_SOURCE_DIR}/imgui_widgets.cpp ${imgui_SOURCE_DIR}/backends/imgui_impl_sdl3.cpp
               ${imgui_SOURCE_DIR}/backends/imgui_impl_opengl3.cpp)
target_include_directories(ro_city_viewer SYSTEM PRIVATE ${imgui_SOURCE_DIR} ${stb_SOURCE_DIR})
target_link_libraries(ro_city_viewer PRIVATE ro_city ro_core SDL3::SDL3 OpenGL::GL) # ro_core: maps in a .grf
ro_install_program(ro_city_viewer)

add_executable(ro_city_export export/main.cpp)
target_include_directories(ro_city_export SYSTEM PRIVATE ${stb_SOURCE_DIR})
target_link_libraries(ro_city_export PRIVATE ro_core nlohmann_json::nlohmann_json)
endif()

if(BUILD_TESTING)
    add_executable(ro_city_test tests/city_test.cpp viewer/viewer_math.hpp)
    target_include_directories(ro_city_test PRIVATE viewer)
    target_link_libraries(ro_city_test PRIVATE ro_city)
    add_test(NAME ro_city COMMAND ro_city_test ${CMAKE_CURRENT_BINARY_DIR})
endif()
if(MSVC)
    foreach(target ro_city ro_city_viewer ro_city_export ro_city_test)
        if(TARGET ${target})
            target_compile_options(${target} PRIVATE /utf-8)
            target_compile_definitions(${target} PRIVATE NOMINMAX _CRT_SECURE_NO_WARNINGS)
        endif()
    endforeach()
endif()
