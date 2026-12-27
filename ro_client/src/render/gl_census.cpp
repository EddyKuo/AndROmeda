#include "render/gl_census.hpp"

#include <SDL3/SDL_opengl.h>

#include <chrono>

namespace gl_census {
namespace {

struct Gl {
    template <typename F>
    static void load(F& f, GetProc get, const char* name) {
        f = reinterpret_cast<F>(get(name));
    }
    PFNGLISBUFFERPROC is_buffer = nullptr;
    PFNGLISVERTEXARRAYPROC is_vertex_array = nullptr;
    PFNGLISFRAMEBUFFERPROC is_framebuffer = nullptr;
    PFNGLISRENDERBUFFERPROC is_renderbuffer = nullptr;
    PFNGLISPROGRAMPROC is_program = nullptr;
    PFNGLISSHADERPROC is_shader = nullptr;
    PFNGLISQUERYPROC is_query = nullptr;
    PFNGLBINDBUFFERPROC bind_buffer = nullptr;
    PFNGLGETBUFFERPARAMETERI64VPROC buffer_parameter = nullptr;
    PFNGLBINDRENDERBUFFERPROC bind_renderbuffer = nullptr;
    PFNGLGETRENDERBUFFERPARAMETERIVPROC renderbuffer_parameter = nullptr;

    explicit Gl(GetProc get) {
        load(is_buffer, get, "glIsBuffer");
        load(is_vertex_array, get, "glIsVertexArray");
        load(is_framebuffer, get, "glIsFramebuffer");
        load(is_renderbuffer, get, "glIsRenderbuffer");
        load(is_program, get, "glIsProgram");
        load(is_shader, get, "glIsShader");
        load(is_query, get, "glIsQuery");
        load(bind_buffer, get, "glBindBuffer");
        load(buffer_parameter, get, "glGetBufferParameteri64v");
        load(bind_renderbuffer, get, "glBindRenderbuffer");
        load(renderbuffer_parameter, get, "glGetRenderbufferParameteriv");
    }
};

// No endless loop when the context is lost and every call is an error.
void forget_errors() {
    for (int i = 0; i < 16 && glGetError() != GL_NO_ERROR; ++i) {}
}

struct Target {
    GLenum target, binding, face;
};
constexpr Target targets[]{
    {GL_TEXTURE_2D, GL_TEXTURE_BINDING_2D, GL_TEXTURE_2D},
    {GL_TEXTURE_2D_ARRAY, GL_TEXTURE_BINDING_2D_ARRAY, GL_TEXTURE_2D_ARRAY},
    {GL_TEXTURE_CUBE_MAP, GL_TEXTURE_BINDING_CUBE_MAP, GL_TEXTURE_CUBE_MAP_POSITIVE_X},
    {GL_TEXTURE_3D, GL_TEXTURE_BINDING_3D, GL_TEXTURE_3D},
    {GL_TEXTURE_2D_MULTISAMPLE, GL_TEXTURE_BINDING_2D_MULTISAMPLE, GL_TEXTURE_2D_MULTISAMPLE},
};

std::uint64_t bound_texture_bytes(GLenum target, GLenum face) {
    const auto value = [&](int level, GLenum name) {
        GLint out = 0;
        glGetTexLevelParameteriv(face, level, name, &out);
        return std::uint64_t(std::max(out, 0));
    };
    std::uint64_t sum = 0;
    for (int level = 0; level < 16; ++level) {
        const auto width = value(level, GL_TEXTURE_WIDTH);
        if (!width) break;
        if (value(level, GL_TEXTURE_COMPRESSED)) {
            sum += value(level, GL_TEXTURE_COMPRESSED_IMAGE_SIZE);
            continue;
        }
        std::uint64_t bits = 0;
        for (const GLenum part : {GL_TEXTURE_RED_SIZE, GL_TEXTURE_GREEN_SIZE, GL_TEXTURE_BLUE_SIZE, GL_TEXTURE_ALPHA_SIZE,
                                  GL_TEXTURE_DEPTH_SIZE, GL_TEXTURE_STENCIL_SIZE, GL_TEXTURE_SHARED_SIZE})
            bits += value(level, part);
        auto bytes = level_bytes(width, value(level, GL_TEXTURE_HEIGHT), value(level, GL_TEXTURE_DEPTH), bits);
        if (target == GL_TEXTURE_2D_MULTISAMPLE) {
            sum += bytes * std::max<std::uint64_t>(value(level, GL_TEXTURE_SAMPLES), 1);
            break; // has one level
        }
        sum += bytes;
    }
    return target == GL_TEXTURE_CUBE_MAP ? sum * 6 : sum;
}

} // namespace

Census take(GetProc get_proc) {
    const auto start = std::chrono::steady_clock::now();
    const Gl gl(get_proc);
    Census out;
    if (!gl.is_buffer || !gl.is_vertex_array || !gl.is_framebuffer || !gl.is_renderbuffer || !gl.is_program || !gl.is_shader ||
        !gl.is_query || !gl.bind_buffer || !gl.buffer_parameter || !gl.bind_renderbuffer || !gl.renderbuffer_parameter)
        return out;
    // The highest name of each kind so far: a hole of many freed names below
    // a live one must not end the next look early.
    static unsigned textures = 0, buffers = 0, renderbuffers = 0, vertex_arrays = 0, framebuffers = 0, programs = 0, queries = 0;
    const auto look = [](unsigned& highest, auto&& is_name, auto&& visit) {
        highest = std::max(highest, each_name(is_name, visit, highest));
    };
    forget_errors();

    GLint bound[std::size(targets)]{};
    for (std::size_t i = 0; i < std::size(targets); ++i) glGetIntegerv(targets[i].binding, &bound[i]);
    look(textures, [](unsigned name) { return glIsTexture(name) == GL_TRUE; }, [&](unsigned name) {
        ++out.textures.count;
        for (const auto& t : targets) { // a texture binds only to the target it was made for
            glBindTexture(t.target, name);
            if (glGetError() != GL_NO_ERROR) continue;
            out.textures.bytes += bound_texture_bytes(t.target, t.face);
            break;
        }
    });
    for (std::size_t i = 0; i < std::size(targets); ++i) glBindTexture(targets[i].target, GLuint(bound[i]));

    GLint old = 0;
    glGetIntegerv(GL_COPY_READ_BUFFER, &old); // the same number as GL_COPY_READ_BUFFER_BINDING
    look(buffers, [&](unsigned name) { return gl.is_buffer(name) == GL_TRUE; }, [&](unsigned name) {
        GLint64 size = 0;
        gl.bind_buffer(GL_COPY_READ_BUFFER, name);
        gl.buffer_parameter(GL_COPY_READ_BUFFER, GL_BUFFER_SIZE, &size);
        ++out.buffers.count;
        out.buffers.bytes += std::uint64_t(std::max<GLint64>(size, 0));
    });
    gl.bind_buffer(GL_COPY_READ_BUFFER, GLuint(old));

    glGetIntegerv(GL_RENDERBUFFER_BINDING, &old);
    look(renderbuffers, [&](unsigned name) { return gl.is_renderbuffer(name) == GL_TRUE; }, [&](unsigned name) {
        const auto value = [&](GLenum parameter) {
            GLint number = 0;
            gl.renderbuffer_parameter(GL_RENDERBUFFER, parameter, &number);
            return std::uint64_t(std::max(number, 0));
        };
        gl.bind_renderbuffer(GL_RENDERBUFFER, name);
        std::uint64_t bits = 0;
        for (const GLenum part : {GL_RENDERBUFFER_RED_SIZE, GL_RENDERBUFFER_GREEN_SIZE, GL_RENDERBUFFER_BLUE_SIZE,
                                  GL_RENDERBUFFER_ALPHA_SIZE, GL_RENDERBUFFER_DEPTH_SIZE, GL_RENDERBUFFER_STENCIL_SIZE})
            bits += value(part);
        ++out.renderbuffers.count;
        out.renderbuffers.bytes += level_bytes(value(GL_RENDERBUFFER_WIDTH), value(GL_RENDERBUFFER_HEIGHT),
                                               std::max<std::uint64_t>(value(GL_RENDERBUFFER_SAMPLES), 1), bits);
    });
    gl.bind_renderbuffer(GL_RENDERBUFFER, GLuint(old));

    look(vertex_arrays, [&](unsigned name) { return gl.is_vertex_array(name) == GL_TRUE; }, [&](unsigned) { ++out.vertex_arrays; });
    look(framebuffers, [&](unsigned name) { return gl.is_framebuffer(name) == GL_TRUE; }, [&](unsigned) { ++out.framebuffers; });
    look(queries, [&](unsigned name) { return gl.is_query(name) == GL_TRUE; }, [&](unsigned) { ++out.queries; });
    // Programs and shaders share their names.
    look(programs, [&](unsigned name) { return gl.is_program(name) == GL_TRUE || gl.is_shader(name) == GL_TRUE; },
         [&](unsigned name) { ++(gl.is_program(name) == GL_TRUE ? out.programs : out.shaders); });
    forget_errors();
    out.took_ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - start).count();
    return out;
}

} // namespace gl_census
