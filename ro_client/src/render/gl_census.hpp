#pragma once

// What the OpenGL context holds right now, by asking the driver about every
// name (glIsTexture and so on) instead of counting calls: nothing is hooked,
// it costs nothing until asked, and it sees what every part of the program
// made (ro_city too). Needs the context to be current.
#include <algorithm>
#include <cstdint>
#include <vector>

namespace gl_census {

using GetProc = void* (*)(const char* name);

struct Pool {
    unsigned count = 0;
    std::uint64_t bytes = 0; // 0 for kinds without a store of their own
};

struct Census {
    Pool textures, buffers, renderbuffers;
    unsigned vertex_arrays = 0, framebuffers = 0, programs = 0, shaders = 0, queries = 0;
    double took_ms = 0;
};

// Names are handed out from 1 upwards and freed ones are used again, so the
// live ones lie close together. Asks is_name(1), is_name(2), ... until `gap`
// names after the last live one (or after `known`, the highest live name of
// an earlier look) are not in use. Returns the highest live name.
template <typename IsName, typename Visit>
unsigned each_name(IsName&& is_name, Visit&& visit, unsigned known = 0, unsigned gap = 4096) {
    unsigned last = 0;
    for (unsigned name = 1; name - std::max(last, known) <= gap || name <= known; ++name) {
        if (!is_name(name)) continue;
        last = name;
        visit(name);
    }
    return last;
}

// Bytes of one picture level: bits of all channels together per pixel.
constexpr std::uint64_t level_bytes(std::uint64_t width, std::uint64_t height, std::uint64_t depth, std::uint64_t bits) {
    return width * height * depth * bits / 8;
}

[[nodiscard]] Census take(GetProc get_proc);

} // namespace gl_census
