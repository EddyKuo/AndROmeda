#include "effects/body_glow.hpp"

#include "render/gl.hpp"
#include "render/sprite_filter_gl.hpp" // smooth58

#include <algorithm>
#include <cmath>
#include <numbers>
#include <stdexcept>
#include <string>

using namespace gl;

namespace body_glow {

namespace {
constexpr float deg = std::numbers::pi_v<float> / 180;
} // namespace

float copies_alpha(std::uint32_t f) {
    // rustnarok-client src/actor.rs copies_alpha (line 2474).
    if (f <= 10) return 15.0f * float(f);
    if (f <= 20) return 160;
    if (f <= 50) return 5.0f * float(51 - f);
    return 0;
}

float blue_alpha(std::uint32_t t) {
    // rustnarok-client src/actor.rs blue_alpha (line 2464).
    return copies_alpha(t <= 25 ? t : t <= 150 ? 25 : t <= 175 ? 175 - t : 0);
}

Look look(const Glow& glow, float breath, float unit, bool player) {
    // rustnarok-client src/actor.rs glow_copies (line 2528), for the body part.
    const auto flags = glow.flags;
    const std::array<float, 4> color =
        glow.tint ? std::array<float, 4>{(*glow.tint)[0], (*glow.tint)[1], (*glow.tint)[2], 1} : std::array<float, 4>{1, 1, 1, 1};
    Look out;
    out.body = Copy{(flags & additive) != 0, color, 0, {}, 1};
    // actor.rs glow_copies (line 2561 and its test at 5374): no copies while landing.
    if (flags & drop) return out;
    const float param = float(glow.param);
    if (flags & outline) {
        const float sin = std::sin(breath * deg);
        if (player) {
            out.copies.push_back({true, {1, 1, 1, 100.0f / 255}, (3 + sin) * unit, {}, 1});
            out.copies.push_back({true, {1, 1, 1, 120.0f / 255}, (5 + 2 * sin) * unit, {}, 1});
        } else {
            // A monster or an NPC gets one copy in its own colour.
            out.copies.push_back({true, {1, 1, 1, 1}, (1.5f * sin + 5) * unit, {}, 1});
        }
    }
    // actor.rs glow_copies (line 2544): Kaite (419) draws the body at alpha
    // 150 and four blended copies grown by s = (spread + k) % 20 for k = 5,
    // 10, 15, 20, at alpha 100 - 5 s, so they keep spreading and fading.
    if ((flags & reflect) && !(flags & additive)) {
        const float spread = float(glow.param) / 100;
        for (const float k : {5.0f, 10.0f, 15.0f, 20.0f}) {
            const float s = std::fmod(spread + k, 20.0f);
            out.copies.push_back({false, {1, 1, 1, (100 - 5 * s) / 255}, s * unit, {}, 1});
        }
        out.body.color[3] = 150.0f / 255;
    }
    // Hovering and Sky Net Blow: two more copies added on in blue or red.
    for (const auto& [flag, rgb] : {std::pair{blue, Rgb{5.0f / 255, 5.0f / 255, 1}}, std::pair{red, Rgb{1, 5.0f / 255, 5.0f / 255}}}) {
        if (flags & flag) {
            for (int i = 0; i < 2; ++i) out.copies.push_back({true, {rgb[0], rgb[1], rgb[2], param / 255}, 0, {}, 1});
        }
    }
    // Soul Link: two blue copies of a player, a hair bigger.
    if ((flags & soul) && player) {
        for (int i = 1; i <= 2; ++i) {
            out.copies.push_back({true, {55.0f / 255, 55.0f / 255, 1, param / 255}, 0, {}, 1 + 0.01f * float(i)});
        }
    }
    // Spirit Link: ten white outlines round a monster, each 3 pixels further out.
    if ((flags & stack) && !player) {
        const int f = int(glow.param);
        for (int i = 1; i <= 10; ++i) {
            const int alpha = std::clamp(f <= 130 ? f - (5 * i + 50) : 245 - 10 * i - f, 0, 200);
            out.copies.push_back({true, {1, 1, 1, float(alpha) / 255}, 3.0f * float(i) * unit, {}, 1});
        }
    }
    // Swhoo: one more copy added on in white.
    if (flags & white) out.copies.push_back({true, {1, 1, 1, param / 255}, 0, {}, 1});
    // Four white copies slide right, left, down and up, fainter as they go.
    if (flags & spread) {
        const float alpha = 5 * (30 - param);
        const float away = 4 * param * unit;
        if (alpha > 0) {
            for (const auto& offset : {std::array<float, 2>{away, 0}, {-away, 0}, {0, away}, {0, -away}}) {
                out.copies.push_back({false, {1, 1, 1, alpha / 255}, 0, offset, 1});
            }
        }
    }
    return out;
}

float drop_lift(std::uint32_t f) {
    // rustnarok-client src/fx/prims/body.rs drop_lift: 500 up, 20 a tick, in
    // grow units (taken as sprite pixels here, as the grows are).
    return std::max(0.0f, 20.0f * (25.0f - float(f)));
}

float drop_alpha(std::uint32_t f) {
    // rustnarok-client src/fx/prims/body.rs drop_alpha.
    return std::clamp(17.0f * (float(f) - 10.0f), 0.0f, 255.0f);
}

float drop_spin(std::uint32_t f) {
    // rustnarok-client src/fx/prims/body.rs drop_spin: g = f + 11 while f < 25.
    const auto g = f + 11;
    return f < 25 && g <= 36 ? 180.0f - 180.0f * std::cos(5.0f * float(g) * deg) : 0.0f;
}

float squash_scale(std::uint32_t f, std::uint32_t draw) {
    // rustnarok-client src/fx/prims/body.rs squash_scale (line 69).
    return f <= 3 ? (100.0f - 20.0f * float(f)) / 100.0f : 0.40f - float(draw) / 100.0f;
}

float swing_spin(std::uint32_t n) {
    // rustnarok-client src/actor.rs swing_spin (line 2674).
    return 180.0f - 180.0f * std::cos(5.0f * float(n) * deg);
}

float shake_edge(std::uint32_t draw, int range) {
    // rustnarok-client src/draw.rs (line 973): pick(0, 2 range) - range.
    return float(int(draw % std::uint32_t(2 * range + 1)) - range);
}

float breath(double now_ms) {
    // rustnarok-client src/draw.rs (line 913): once each 1.5 s.
    const double seconds = now_ms / 1000;
    return float((seconds / 1.5 - std::floor(seconds / 1.5)) * 180);
}

float reflect_spread(double now_ms) {
    // rustnarok-client src/draw.rs (line 912): over 1.1 s, 0 to 20.
    const double seconds = now_ms / 1000;
    return float((seconds / 1.1 - std::floor(seconds / 1.1)) * 20);
}

std::optional<Rgb> mix(std::optional<Rgb> a, std::optional<Rgb> b) {
    // rustnarok-client src/fx/effects.rs mix_tints (line 3186).
    if (a && b) return Rgb{(*a)[0] * (*b)[0], (*a)[1] * (*b)[1], (*a)[2] * (*b)[2]};
    return a ? a : b;
}

} // namespace body_glow

namespace {

constexpr float body_glow_deg = std::numbers::pi_v<float> / 180;

const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec2 a_uv;
uniform mat4 u_projection;
out vec2 v_uv;
void main() {
    v_uv = a_uv;
    gl_Position = u_projection * vec4(a_position, 1.0);
}
)";

const char* fragment_source = R"(#version 330 core
in vec2 v_uv;
uniform sampler2D u_texture;
uniform vec4 u_color;
out vec4 frag_color;
void main() {
    vec4 texel = texture(u_texture, v_uv) * u_color;
    if (texel.a <= 0.0) discard;
    frag_color = texel;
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
        glDeleteShader(shader);
        throw std::runtime_error(std::string("body glow shader: ") + log);
    }
    return shader;
}

} // namespace

BodyGlowDraw::~BodyGlowDraw() {
    if (texture_) glDeleteTextures(1, &texture_);
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
    if (program_) glDeleteProgram(program_);
}

void BodyGlowDraw::ensure_program() {
    if (program_) return;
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
        glDeleteProgram(program);
        throw std::runtime_error("body glow shader link failed");
    }
    program_ = program;
    u_projection_ = glGetUniformLocation(program_, "u_projection");
    u_color_ = glGetUniformLocation(program_, "u_color");
    u_texture_ = glGetUniformLocation(program_, "u_texture");
    glGenVertexArrays(1, &vao_);
    glBindVertexArray(vao_);
    glGenBuffers(1, &vbo_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    glVertexAttribPointer(0, 3, GL_FLOAT, GL_FALSE, 5 * sizeof(float), nullptr);
    glEnableVertexAttribArray(0);
    glVertexAttribPointer(1, 2, GL_FLOAT, GL_FALSE, 5 * sizeof(float), reinterpret_cast<const void*>(3 * sizeof(float)));
    glEnableVertexAttribArray(1);
    glGenTextures(1, &texture_);
}

void BodyGlowDraw::draw(const ro::RasterImage& image, Vec3 feet, float scale, const std::vector<body_glow::Copy>& copies,
                        std::array<float, 4> tint, const Mat4& projection, const Mat4& view) {
    if (copies.empty() || !image.image.width || !image.image.height) return;
    ensure_program();
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, texture_);
    // smooth58: the copies follow the sprite filter switch as the body does.
    const auto feet_eye = transform(view, {feet[0], feet[1], feet[2], 1});
    sprite_filter::upload(image.image, sprite_filter::choose(sprite_filter::smooth(),
                                                             sprite_filter::pixels_per_texel(
                                                                 scale, projection[5], feet_eye[2],
                                                                 sprite_filter::viewport_height())));
    glUseProgram(program_);
    glBindVertexArray(vao_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniform1i(u_texture_, 0);
    glEnable(GL_BLEND);
    glDepthMask(GL_FALSE);
    // status-fx: a copy the body's own size (Zangetsu's and Hovering's blue,
    // Sky Net Blow's red) lies at the body's depth; with the default GL_LESS
    // it lost to the body's own depth and never showed.
    glDepthFunc(GL_LEQUAL);
    // MapRenderer::billboard's quad in eye space (5 units toward the camera).
    const auto eye = transform(view, {feet[0], feet[1], feet[2], 1});
    for (const auto& copy : copies) {
        const float alpha = copy.color[3] * tint[3];
        if (alpha <= 0) continue;
        // Corners as offsets from the feet in sprite pixels (y up), scaled
        // about the feet, moved, then grown away from the middle.
        float left = -float(image.origin_x) * copy.scale, right = float(image.image.width - image.origin_x) * copy.scale;
        float top = float(image.origin_y) * copy.scale, bottom = -float(image.image.height - image.origin_y) * copy.scale;
        left += copy.offset[0] - copy.grow - copy.edges[0];
        right += copy.offset[0] + copy.grow + copy.edges[2];
        top += -copy.offset[1] + copy.grow + copy.edges[1];
        bottom += -copy.offset[1] - copy.grow - copy.edges[3];
        top = bottom + (top - bottom) * copy.squash;
        // Corners in eye space, turned about the quad's middle (world.rs
        // sprite_corner), then lifted.
        const float mx = (left + right) / 2, my = (top + bottom) / 2;
        const float sin = std::sin(copy.angle * body_glow_deg), cos = std::cos(copy.angle * body_glow_deg);
        const auto corner = [&](float px, float py) {
            const float dx = px - mx, dy = py - my;
            // Screen y is down in rustnarok's turn; ours is up, so the turn is mirrored.
            return std::array<float, 2>{eye[0] + (mx + dx * cos + dy * sin) * scale,
                                        eye[1] + (my - dx * sin + dy * cos + copy.lift) * scale};
        };
        const auto tl = corner(left, top), tr = corner(right, top), bl = corner(left, bottom), br = corner(right, bottom);
        const float z = eye[2] + 5.0f;
        const float u0 = copy.mirrored ? 1.0f : 0.0f, u1 = 1 - u0;
        const float vertices[]{tl[0], tl[1], z, u0, 0, tr[0], tr[1], z, u1, 0, bl[0], bl[1], z, u0, 1,
                               tr[0], tr[1], z, u1, 0, br[0], br[1], z, u1, 1, bl[0], bl[1], z, u0, 1};
        glBufferData(GL_ARRAY_BUFFER, sizeof vertices, vertices, GL_DYNAMIC_DRAW);
        glUniform4f(u_color_, copy.color[0] * tint[0], copy.color[1] * tint[1], copy.color[2] * tint[2], alpha);
        gl::glBlendFuncSeparate(GL_SRC_ALPHA, copy.additive ? GL_ONE : GL_ONE_MINUS_SRC_ALPHA, GL_ZERO, GL_ONE);
        glDrawArrays(GL_TRIANGLES, 0, 6);
    }
    glDepthFunc(GL_LESS);
    glDepthMask(GL_TRUE);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
}
