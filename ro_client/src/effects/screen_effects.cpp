#include "effects/screen_effects.hpp"

#include "render/gl.hpp"

#include <stdexcept>
#include <string>

using namespace gl;

namespace {

// A full-screen quad: mode 0 a colour, 1 Blind.fs (black by distance from
// the middle), 2 the copied frame upside down (VerticalFlip.fs).
const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec2 a_position;
out vec2 v_uv;
void main() {
    v_uv = a_position * 0.5 + 0.5;
    gl_Position = vec4(a_position, 0.0, 1.0);
}
)";

const char* fragment_source = R"(#version 330 core
in vec2 v_uv;
uniform int u_mode;
uniform vec4 u_color;
uniform vec4 u_size;  // width, height
uniform vec4 u_focus; // radius, falloff
uniform sampler2D u_texture;
out vec4 frag_color;
void main() {
    if (u_mode == 1) {
        // Blind.fs: mix(scene, black, smoothstep(r, r + falloff, |uv|)),
        // uv from the middle with x scaled by the aspect ratio.
        vec2 uv = (v_uv - 0.5) * vec2(u_size.x / u_size.y, 1.0);
        float mask = smoothstep(u_focus.x, u_focus.x + u_focus.y, length(uv));
        if (mask <= 0.01) discard;
        frag_color = vec4(0.0, 0.0, 0.0, mask);
    } else if (u_mode == 2) {
        frag_color = vec4(texture(u_texture, vec2(v_uv.x, 1.0 - v_uv.y)).rgb, 1.0);
    } else {
        frag_color = u_color;
    }
}
)";

GLuint compile(GLenum type, const char* source) {
    const auto shader = glCreateShader(type);
    glShaderSource(shader, 1, &source, nullptr);
    glCompileShader(shader);
    GLint ok = 0;
    glGetShaderiv(shader, GL_COMPILE_STATUS, &ok);
    if (!ok) {
        char log[2048];
        glGetShaderInfoLog(shader, sizeof log, nullptr, log);
        glDeleteShader(shader); // review client#35: do not leak the failed shader
        throw std::runtime_error(std::string("screen effect shader: ") + log);
    }
    return shader;
}

} // namespace

ScreenEffects::~ScreenEffects() {
    if (frame_) glDeleteTextures(1, &frame_);
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
    if (program_) glDeleteProgram(program_);
}

void ScreenEffects::start(std::string_view func) {
    if (func == "Blind") func_blind_ = true;
    else if (func == "Poison") func_poison_ = true;
}

void ScreenEffects::update(bool poison, bool blind, bool illusion) {
    // StatusIcons.js removeElementIndex -> cleanStatusEffect: the status
    // ending also ends what a FUNC row turned on.
    if (poison_ && !poison) func_poison_ = false;
    if (blind_ && !blind) func_blind_ = false;
    poison_ = poison;
    blind_ = blind;
    illusion_ = illusion;
}

void ScreenEffects::enter_map(std::string_view name) {
    if (name == map_) return;
    map_ = name;
    func_poison_ = func_blind_ = false;
}

void ScreenEffects::ensure_program() {
    if (program_) return;
    // review client#35: build into a local; on failure free the shaders and the
    // program and leave program_ at 0 instead of caching a broken program.
    const auto vs = compile(GL_VERTEX_SHADER, vertex_source);
    GLuint fs = 0;
    try {
        fs = compile(GL_FRAGMENT_SHADER, fragment_source);
    } catch (...) {
        glDeleteShader(vs);
        throw;
    }
    const auto program = glCreateProgram();
    glAttachShader(program, vs);
    glAttachShader(program, fs);
    glLinkProgram(program);
    glDeleteShader(vs);
    glDeleteShader(fs);
    GLint ok = 0;
    glGetProgramiv(program, GL_LINK_STATUS, &ok);
    if (!ok) {
        char log[2048];
        glGetProgramInfoLog(program, sizeof log, nullptr, log);
        glDeleteProgram(program);
        throw std::runtime_error(std::string("screen effect shader link failed: ") + log);
    }
    program_ = program;
    u_mode_ = glGetUniformLocation(program_, "u_mode");
    u_color_ = glGetUniformLocation(program_, "u_color");
    u_size_ = glGetUniformLocation(program_, "u_size");
    u_focus_ = glGetUniformLocation(program_, "u_focus");
    u_texture_ = glGetUniformLocation(program_, "u_texture");
    glGenVertexArrays(1, &vao_);
    glBindVertexArray(vao_);
    glGenBuffers(1, &vbo_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    const float corners[]{-1, -1, 1, -1, -1, 1, -1, 1, 1, -1, 1, 1};
    glBufferData(GL_ARRAY_BUFFER, sizeof corners, corners, GL_STATIC_DRAW);
    glVertexAttribPointer(0, 2, GL_FLOAT, GL_FALSE, 2 * sizeof(float), nullptr);
    glEnableVertexAttribArray(0);
}

void ScreenEffects::quad(int mode, std::array<float, 4> color, int width, int height, float radius, float falloff) {
    glUseProgram(program_);
    glBindVertexArray(vao_);
    glUniform1i(u_mode_, mode);
    glUniform4f(u_color_, color[0], color[1], color[2], color[3]);
    glUniform4f(u_size_, float(width), float(height), 0, 0);
    glUniform4f(u_focus_, radius, falloff, 0, 0);
    glUniform1i(u_texture_, 0);
    glDrawArrays(GL_TRIANGLES, 0, 6);
}

void ScreenEffects::draw(int width, int height, float zoom, std::array<float, 4> overlay,
                         const std::function<void()>& after_overlay) {
    const bool flip = illusion_;
    if (!poison() && !blind() && !flip && overlay[3] <= 0) return;
    if (width <= 0 || height <= 0) return;
    ensure_program();
    const bool had_depth = glIsEnabled(GL_DEPTH_TEST);
    glDisable(GL_DEPTH_TEST);
    glDepthMask(GL_FALSE);
    glEnable(GL_BLEND);
    // Keep the framebuffer's alpha (as the effect passes do).
    gl::glBlendFuncSeparate(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA, GL_ZERO, GL_ONE);

    // PoisonEffect.js: a 4000-pixel (114-cell) quad on the hero with depth
    // off covers the view; drawn here as the whole screen.
    if (poison()) quad(0, {0.5f, 0, 0.5f, 0.15f}, width, height);

    if (flip) {
        // VerticalFlip.fs: the frame so far, upside down.
        gl::glActiveTexture(GL_TEXTURE0);
        if (!frame_) glGenTextures(1, &frame_);
        glBindTexture(GL_TEXTURE_2D, frame_);
        if (frame_width_ != width || frame_height_ != height) {
            glTexImage2D(GL_TEXTURE_2D, 0, GL_RGB, width, height, 0, GL_RGB, GL_UNSIGNED_BYTE, nullptr);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
            frame_width_ = width;
            frame_height_ = height;
        }
        glCopyTexSubImage2D(GL_TEXTURE_2D, 0, 0, 0, 0, 0, width, height);
        glDisable(GL_BLEND);
        quad(2, {1, 1, 1, 1}, width, height);
        glEnable(GL_BLEND);
    }

    // RainOverlay.fs: mix(scene, colour, alpha).
    if (overlay[3] > 0) quad(0, overlay, width, height);
    if (after_overlay) {
        after_overlay();
        glEnable(GL_BLEND);
        gl::glBlendFuncSeparate(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA, GL_ZERO, GL_ONE);
        glDisable(GL_DEPTH_TEST);
        glDepthMask(GL_FALSE);
    }

    if (blind()) {
        // Blind.js: radius 0.2 and falloff 0.5, both + (63 - zoom) / 1000.
        const float shift = (63 - zoom) / 1000;
        quad(1, {0, 0, 0, 1}, width, height, 0.2f + shift, 0.5f + shift);
    }

    glDepthMask(GL_TRUE);
    if (had_depth) glEnable(GL_DEPTH_TEST);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
}
