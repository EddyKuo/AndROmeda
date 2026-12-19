#pragma once

// Minimal OpenGL 3.3 core loader on top of SDL_GL_GetProcAddress. Only the
// entry points ro_client uses are listed.
#include <SDL3/SDL_opengl.h>

#define RO_GL_FUNCTIONS(X)                                                        \
    X(PFNGLGENVERTEXARRAYSPROC, glGenVertexArrays)                                \
    X(PFNGLBINDVERTEXARRAYPROC, glBindVertexArray)                                \
    X(PFNGLDELETEVERTEXARRAYSPROC, glDeleteVertexArrays)                          \
    X(PFNGLGENBUFFERSPROC, glGenBuffers)                                          \
    X(PFNGLBINDBUFFERPROC, glBindBuffer)                                          \
    X(PFNGLBUFFERDATAPROC, glBufferData)                                          \
    X(PFNGLDELETEBUFFERSPROC, glDeleteBuffers)                                    \
    X(PFNGLVERTEXATTRIBPOINTERPROC, glVertexAttribPointer)                        \
    X(PFNGLENABLEVERTEXATTRIBARRAYPROC, glEnableVertexAttribArray)                \
    X(PFNGLCREATESHADERPROC, glCreateShader)                                      \
    X(PFNGLSHADERSOURCEPROC, glShaderSource)                                      \
    X(PFNGLCOMPILESHADERPROC, glCompileShader)                                    \
    X(PFNGLGETSHADERIVPROC, glGetShaderiv)                                        \
    X(PFNGLGETSHADERINFOLOGPROC, glGetShaderInfoLog)                              \
    X(PFNGLDELETESHADERPROC, glDeleteShader)                                      \
    X(PFNGLCREATEPROGRAMPROC, glCreateProgram)                                    \
    X(PFNGLATTACHSHADERPROC, glAttachShader)                                      \
    X(PFNGLLINKPROGRAMPROC, glLinkProgram)                                        \
    X(PFNGLGETPROGRAMIVPROC, glGetProgramiv)                                      \
    X(PFNGLGETPROGRAMINFOLOGPROC, glGetProgramInfoLog)                            \
    X(PFNGLUSEPROGRAMPROC, glUseProgram)                                          \
    X(PFNGLGETUNIFORMLOCATIONPROC, glGetUniformLocation)                          \
    X(PFNGLUNIFORMMATRIX4FVPROC, glUniformMatrix4fv)                              \
    X(PFNGLUNIFORMMATRIX3FVPROC, glUniformMatrix3fv)                              \
    X(PFNGLUNIFORM1IPROC, glUniform1i)                                            \
    X(PFNGLUNIFORM1FPROC, glUniform1f)                                            \
    X(PFNGLUNIFORM3FPROC, glUniform3f)                                            \
    X(PFNGLUNIFORM3FVPROC, glUniform3fv)                                          \
    X(PFNGLUNIFORM4FPROC, glUniform4f)                                            \
    X(PFNGLACTIVETEXTUREPROC, glActiveTexture)                                    \
    X(PFNGLBLENDFUNCSEPARATEPROC, glBlendFuncSeparate)                            \
    X(PFNGLGENERATEMIPMAPPROC, glGenerateMipmap)                                  \
    X(PFNGLDELETEPROGRAMPROC, glDeleteProgram)                                    \
    X(PFNGLGENQUERIESPROC, glGenQueries)                                          \
    X(PFNGLDELETEQUERIESPROC, glDeleteQueries)                                    \
    X(PFNGLBEGINQUERYPROC, glBeginQuery)                                          \
    X(PFNGLENDQUERYPROC, glEndQuery)                                              \
    X(PFNGLGETQUERYOBJECTUIVPROC, glGetQueryObjectuiv)

namespace gl {
#define RO_GL_DECLARE(type, name) extern type name;
RO_GL_FUNCTIONS(RO_GL_DECLARE)
#undef RO_GL_DECLARE

// Loads every entry point; returns the name of the first missing one or nullptr.
const char* load();
} // namespace gl
