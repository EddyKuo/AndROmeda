#include "render/gl.hpp"

#include <SDL3/SDL_video.h>

namespace gl {
#define RO_GL_DEFINE(type, name) type name = nullptr;
RO_GL_FUNCTIONS(RO_GL_DEFINE)
#undef RO_GL_DEFINE

const char* load() {
#define RO_GL_LOAD(type, name)                                                     \
    name = reinterpret_cast<type>(SDL_GL_GetProcAddress(#name));                   \
    if (!name) return #name;
    RO_GL_FUNCTIONS(RO_GL_LOAD)
#undef RO_GL_LOAD
    return nullptr;
}
} // namespace gl
