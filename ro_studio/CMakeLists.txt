find_package(Qt6 6.5 REQUIRED COMPONENTS Widgets)

qt_standard_project_setup()
# Logic without Qt, shared with the unit test.
add_library(ro_studio_logic STATIC src/studio_logic.cpp src/studio_logic.hpp)
target_include_directories(ro_studio_logic PUBLIC src)
target_link_libraries(ro_studio_logic PUBLIC ro_core)
qt_add_executable(ro_studio
    src/main.cpp
    src/studio_window.cpp src/studio_window.hpp
    src/sprite_canvas.cpp src/sprite_canvas.hpp
    src/item_model.cpp src/item_model.hpp)
target_link_libraries(ro_studio PRIVATE ro_studio_logic ro_core Qt6::Widgets)
if(MSVC)
    # Source files are UTF-8 (Traditional Chinese UI strings).
    target_compile_options(ro_studio PRIVATE /utf-8)
endif()
set_target_properties(ro_studio PROPERTIES WIN32_EXECUTABLE ON MACOSX_BUNDLE ON)

# Copy the Qt runtime next to the executable on Windows so it starts from the
# build tree.
if(WIN32)
    # windeployqt sits next to qmake; IMPORTED_LOCATION is the qmake file path,
    # so take its folder (a file path plus "/.." is not a directory hint).
    get_target_property(_qmake Qt6::qmake IMPORTED_LOCATION)
    if(_qmake)
        cmake_path(GET _qmake PARENT_PATH _qt_bin)
        find_program(RO_WINDEPLOYQT windeployqt HINTS "${_qt_bin}" NO_DEFAULT_PATH)
    endif()
    # Texts and shader compilers a QWidget program never loads (dxcompiler.dll alone is 14 MB).
    set(RO_WINDEPLOYQT_LEAVE_OUT --no-translations --no-system-d3d-compiler --no-system-dxc-compiler
        --no-opengl-sw --no-compiler-runtime)
    if(RO_WINDEPLOYQT)
        add_custom_command(TARGET ro_studio POST_BUILD
            COMMAND "${RO_WINDEPLOYQT}" ${RO_WINDEPLOYQT_LEAVE_OUT}
                    "$<TARGET_FILE:ro_studio>"
            VERBATIM)
    endif()
endif()

ro_install_program(ro_studio)
install(FILES "${CMAKE_SOURCE_DIR}/tools/package/LGPL-3.0.txt" DESTINATION licenses RENAME Qt6-LGPL-3.0.txt)
if(WIN32 AND RO_WINDEPLOYQT)
    # Qt DLLs and plugin folders next to the installed executable.
    list(JOIN RO_WINDEPLOYQT_LEAVE_OUT " " leave_out)
    install(CODE "execute_process(COMMAND \"${RO_WINDEPLOYQT}\" ${leave_out}
                  \"\${CMAKE_INSTALL_PREFIX}/studio/$<TARGET_FILE_NAME:ro_studio>\"
                  COMMAND_ERROR_IS_FATAL ANY)")
endif()

if(BUILD_TESTING)
    add_executable(ro_studio_logic_test tests/studio_logic_test.cpp)
    target_link_libraries(ro_studio_logic_test PRIVATE ro_studio_logic)
    add_test(NAME ro_studio_logic COMMAND ro_studio_logic_test)
endif()
