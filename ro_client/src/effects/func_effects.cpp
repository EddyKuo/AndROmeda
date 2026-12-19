#include "effects/func_effects.hpp"

#include "render/gl.hpp"

#include <algorithm>
#include <cmath>
#include <iostream>
#include <numbers>
#include <stdexcept>

using namespace gl;

namespace {

constexpr double tick_ms = 1000.0 / 60; // a client tick (EffectPrimSim.js PRIM_TICK_MS)
constexpr float cell = 5;                // world units in a cell
constexpr float pi = std::numbers::pi_v<float>;
constexpr float deg = pi / 180;

// Effects use their own small program: texture times colour, with the
// discard rules and alpha overrides of each roBrowserLegacy shader.
const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec2 a_uv;
layout(location = 2) in vec4 a_color;
uniform mat4 u_projection, u_view, u_uv;
uniform float u_bias;
out vec2 v_uv;
out vec4 v_color;
void main() {
    v_uv = (u_uv * vec4(a_uv - 0.5, 0.0, 1.0)).xy + 0.5;
    v_color = a_color;
    gl_Position = u_projection * u_view * vec4(a_position, 1.0);
    gl_Position.z -= u_bias;
}
)";

const char* fragment_source = R"(#version 330 core
in vec2 v_uv;
in vec4 v_color;
uniform sampler2D u_texture;
uniform vec4 u_color;
uniform int u_mode; // 0 texture x colour, 1 texture rgb with the colour's alpha, 2 colour alone
uniform float u_min_channel, u_min_alpha, u_black;
out vec4 frag_color;
void main() {
    vec4 color = u_color * v_color;
    if (u_mode == 2) {
        frag_color = color;
        return;
    }
    vec4 texel = texture(u_texture, v_uv);
    if (texel.a <= u_min_alpha) discard;
    if (texel.r < u_min_channel || texel.g < u_min_channel || texel.b < u_min_channel) discard;
    if (texel.r < u_black && texel.g < u_black && texel.b < u_black) discard;
    frag_color = u_mode == 1 ? vec4(texel.rgb * color.rgb, color.a) : texel * color;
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
        throw std::runtime_error(std::string("func effect shader: ") + log);
    }
    return shader;
}

std::vector<std::string> split(const std::string& text, char by) {
    std::vector<std::string> parts;
    for (std::size_t from = 0;;) {
        const auto at = text.find(by, from);
        parts.push_back(text.substr(from, at - from));
        if (at == std::string::npos) break;
        from = at + 1;
    }
    return parts;
}

float number(const std::vector<std::string>& parts, std::size_t i, float fallback) {
    if (i >= parts.size() || parts[i].empty()) return fallback;
    try {
        return std::stof(parts[i]);
    } catch (const std::exception&) {
        return fallback;
    }
}

// The cast-time effects need a duration; --effect-test plays them without one.
double cast_time(double lifetime_ms) { return lifetime_ms > 0 ? lifetime_ms : 2000; }

// CasterMarks.js SCHEDULES: what effect 934, 2373 or 502 sets on the caster
// on tick `age`; only the colour is drawn here.
std::optional<std::array<float, 3>> marks_color(int effect, int age) {
    constexpr std::array<float, 3> red{255, 0, 0}, yellow{250, 250, 100}, white{255, 255, 255};
    if (effect == 2373 && age <= 30) return red;
    if (effect == 502 && age <= 140) return age % 2 == 0 ? yellow : white;
    return std::nullopt;
}

// CasterMarks.js colorAt: the last colour set, brought back by 8 a tick since.
std::optional<std::array<float, 3>> marks_color_at(int effect, int age) {
    for (int a = age; a >= 0 && age - a <= 32; --a) {
        if (const auto set = marks_color(effect, a)) {
            std::array<float, 3> out{};
            for (int c = 0; c < 3; ++c) out[std::size_t(c)] = std::min(255.0f, (*set)[std::size_t(c)] + 8.0f * float(age - a));
            return out;
        }
    }
    return std::nullopt;
}

} // namespace

FuncEffects::~FuncEffects() {
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
    if (program_) glDeleteProgram(program_);
}

bool FuncEffects::handles(std::string_view func) {
    static constexpr std::string_view names[]{"MagicTarget",    "PropertyGround", "MagicRing",   "FlatColorTile",
                                              "HoveringTexture", "FlatTexture",    "CasterStrobe", "CasterMarks",
                                              "SwirlingAura",   "GroundAura",     "RotateLine",  "Quake",
                                              "Body",           "Level99Bubble",  "WarlockSphere"};
    return std::ranges::find(names, func) != std::end(names);
}

std::shared_ptr<const FuncPlay> FuncEffects::spawn(const ro::EffectRow& row, const Spawn& spawn, double now_ms) {
    const auto parts = split(row.func_arg, '|');
    std::uniform_real_distribution<float> unit_random(0, 1);
    if (row.func == "Body") {
        // body_effects.cpp: the row's JS function, on the unit (or otherAID).
        const double kept = body_.spawn(row.func_arg, spawn.unit, spawn.other, spawn.duration_ms, now_ms);
        if (kept < 0) return nullptr;
        auto wait = std::make_shared<FuncPlay>();
        wait->kept_ms = kept;
        return wait;
    }
    if (row.func == "CasterStrobe" || row.func == "CasterMarks") {
        if (!spawn.unit) return nullptr; // nobody to colour
        Body body{spawn.unit, row.func, 0, 0, now_ms};
        if (row.func == "CasterMarks") {
            // CasterMarks.js: lifetime max(1, frames) ticks ("cast": cast time / 16).
            body.effect = int(number(parts, 0, 0));
            const double frames = parts.size() > 1 && parts[1] == "cast" ? cast_time(spawn.duration_ms) / 16
                                                                         : number(parts, 1, 1);
            body.frames = std::max(1, int(frames));
            // The added body, glow copy and split images: body_effects.cpp.
            body_.spawn_marks(spawn.unit, body.effect, body.frames, now_ms);
        }
        bodies_.push_back(body);
        // Kept here; the play only waits (strobe 60 ticks and 32 back; marks
        // their ticks and 32 back), so --effect-test replays after it.
        auto wait = std::make_shared<FuncPlay>();
        wait->kept_ms = (row.func == "CasterStrobe" ? 60 + 32 : body.frames + 32) * tick_ms;
        return wait;
    }
    if (row.func == "Quake") {
        // Camera.js setQuake(start, duration = 650).
        quakes_.push_back({now_ms + number(parts, 0, 0), number(parts, 1, 650), 1});
        auto wait = std::make_shared<FuncPlay>();
        wait->kept_ms = number(parts, 0, 0) + number(parts, 1, 650);
        return wait;
    }
    auto play = std::make_shared<FuncPlay>();
    play->owner = spawn.unit;
    play->caster = spawn.other;
    play->skill = spawn.skill;
    play->index = ++counter_;
    play->random = unit_random(random_);
    if (row.func == "MagicTarget") {
        // MagicTargetSim.js castSize: area + 2 cells across, area 0 for skills
        // not listed (arg "skill=area,...").
        int area = 0;
        for (const auto& entry : split(row.func_arg, ',')) {
            const auto eq = entry.find('=');
            if (eq != std::string::npos && entry.substr(0, eq) == std::to_string(spawn.skill)) {
                area = std::stoi(entry.substr(eq + 1));
            }
        }
        play->cells = std::max(0, area + 2);
    } else if (row.func == "HoveringTexture") {
        // Songs.js AbyssEffects / BragiSpellEffect: one texture of a list.
        const auto textures = split(parts.empty() ? std::string() : parts[0], ',');
        play->texture = textures[std::min(textures.size() - 1, std::size_t(play->random * float(textures.size())))];
    } else if (row.func == "GroundAura") {
        // GroundAura.js constructor: quad 0 from size + distance, quad 1
        // from size + 2 distance, turning opposite ways.
        const float size = number(parts, 0, 100), distance = number(parts, 1, 15);
        const float small = size + distance, large = size + distance * 2;
        play->aura[0] = {0, 1, {small, small}, {small, small}};
        play->aura[1] = {0, -1, {large, large}, {large, large}};
        play->aura_ms = now_ms;
    } else if (row.func == "Level99Bubble") {
        // EffectTable.js 202: new Level99Bubble(position, texture, startTick, flag1).
        play->bubble = std::make_shared<Level99Bubble>(int(number(parts, 1, 1)), random_);
    } else if (row.func == "RotateLine") {
        // RotateLineSim.js createLines: four ribbons (start 90 L degrees, 28 - 5L
        // up, radius 7 - L, 3 more for 1000), tilt 80 + 0..20.
        const int effect = int(number(parts, 0, 986));
        std::uniform_int_distribution<int> tilt(0, 20);
        for (int l = 0; l < 4; ++l) {
            FuncPlay::Line line;
            line.tilt = float(80 + tilt(random_));
            line.height = float(28 - 5 * l);
            for (auto& point : line.points) {
                point = {float(90 * l), 30, 50, float(7 - l + (effect == 1000 ? 3 : 0))};
            }
            play->lines.push_back(line);
        }
    }
    return play;
}

void FuncEffects::ensure_program() {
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
        throw std::runtime_error(std::string("func effect shader link failed: ") + log);
    }
    program_ = program;
    const auto location = [&](const char* name) { return glGetUniformLocation(program_, name); };
    u_projection_ = location("u_projection");
    u_view_ = location("u_view");
    u_uv_ = location("u_uv");
    u_bias_ = location("u_bias");
    u_color_ = location("u_color");
    u_mode_ = location("u_mode");
    u_min_channel_ = location("u_min_channel");
    u_min_alpha_ = location("u_min_alpha");
    u_black_ = location("u_black");
    u_texture_ = location("u_texture");
    glGenVertexArrays(1, &vao_);
    glBindVertexArray(vao_);
    glGenBuffers(1, &vbo_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    const int sizes[]{3, 2, 4};
    int offset = 0;
    for (GLuint i = 0; i < 3; ++i) {
        glVertexAttribPointer(i, sizes[i], GL_FLOAT, GL_FALSE, sizeof(Vertex),
                              reinterpret_cast<const void*>(std::uintptr_t(offset * sizeof(float))));
        glEnableVertexAttribArray(i);
        offset += sizes[i];
    }
}

void FuncEffects::submit(const Frame& frame, const std::vector<Vertex>& vertices, const Look& look) {
    if (vertices.empty()) return;
    GLuint texture = 0;
    if (!look.texture.empty()) {
        if (missing_.contains(look.texture)) return;
        const auto before = frame.renderer.stats().missing_textures;
        texture = frame.renderer.texture(look.texture);
        if (frame.renderer.stats().missing_textures != before) {
            missing_.insert(look.texture);
            std::cerr << "func effect: no texture " << look.texture << '\n';
            return;
        }
    }
    ensure_program();
    glUseProgram(program_);
    glBindVertexArray(vao_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(Vertex)), vertices.data(), GL_DYNAMIC_DRAW);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, frame.projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, frame.view.data());
    // uv turn about the middle; Tiles.js textures are drawn turned 180 degrees.
    const float flip = look.flip ? -1.0f : 1.0f;
    const Mat4 uv{look.uv[0] * flip, look.uv[1] * flip, 0, 0, look.uv[2] * flip, look.uv[3] * flip, 0, 0,
                  0, 0, 1, 0, 0, 0, 0, 1};
    glUniformMatrix4fv(u_uv_, 1, GL_FALSE, uv.data());
    glUniform1f(u_bias_, look.bias);
    glUniform4f(u_color_, look.color[0], look.color[1], look.color[2], look.color[3]);
    glUniform1i(u_mode_, look.texture.empty() ? 2 : look.replace_alpha ? 1 : 0);
    glUniform1f(u_min_channel_, look.min_channel);
    glUniform1f(u_min_alpha_, look.min_alpha);
    glUniform1f(u_black_, look.black);
    glUniform1i(u_texture_, 0);
    gl::glActiveTexture(GL_TEXTURE0);
    if (texture) {
        glBindTexture(GL_TEXTURE_2D, texture);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    }
    glEnable(GL_BLEND);
    gl::glBlendFuncSeparate(GL_SRC_ALPHA, look.additive ? GL_ONE : GL_ONE_MINUS_SRC_ALPHA, GL_ZERO, GL_ONE);
    const bool had_depth = glIsEnabled(GL_DEPTH_TEST);
    if (look.depth_test) glEnable(GL_DEPTH_TEST);
    else glDisable(GL_DEPTH_TEST);
    glDepthMask(GL_FALSE);
    glDrawArrays(GL_TRIANGLES, 0, GLsizei(vertices.size()));
    glDepthMask(GL_TRUE);
    if (had_depth) glEnable(GL_DEPTH_TEST);
    else glDisable(GL_DEPTH_TEST);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    ++drawn;
}

bool FuncEffects::draw(const ro::EffectRow& row, const FuncPlay& play, Vec3 anchor, double age_ms,
                       double lifetime_ms, bool loops, const Frame& frame) {
    if (play.kept_ms >= 0) return age_ms > play.kept_ms; // CasterStrobe, CasterMarks, Quake
    const auto parts = split(row.func_arg, '|');
    const double now = frame.now_ms;
    std::vector<Vertex> vertices;
    const auto put = [&](float x, float y, float z, float u, float v, std::array<float, 4> c = {1, 1, 1, 1}) {
        vertices.push_back({x, y, z, u, v, c[0], c[1], c[2], c[3]});
    };
    // A flat square, half `half` world units across, at height y: Tiles.js
    // quad (-1..1 on x and map y, uv 0..1 the same way).
    const auto flat = [&](float cx, float y, float cz, float half) {
        put(cx - half, y, cz - half, 0, 0);
        put(cx + half, y, cz - half, 1, 0);
        put(cx + half, y, cz + half, 1, 1);
        put(cx + half, y, cz + half, 1, 1);
        put(cx - half, y, cz + half, 0, 1);
        put(cx - half, y, cz - half, 0, 0);
    };
    // PropertyGround.js / MagicRing.js generate*: 20 bands between a bottom
    // ring and a top ring half a band round, both (sin, cos) on (x, map y),
    // turned about the vertical by `turn` (vec4 * rotateY in the shader).
    const auto cone = [&](float top, float bottom, float height, float turn) {
        const float c = std::cos(turn), s = std::sin(turn);
        const auto at = [&](float a, float radius, float up, float u, float v) {
            const float x = std::sin(a * 2 * pi) * radius, z = std::cos(a * 2 * pi) * radius;
            put(anchor[0] + (c * x - s * z) * cell, anchor[1] + up * cell, anchor[2] + (s * x + c * z) * cell, u, v);
        };
        for (int i = 0; i < 20; ++i) {
            const float a0 = float(i) / 20, a1 = float(i + 1) / 20;
            const float b0 = (float(i) + 0.5f) / 20, b1 = (float(i) + 1.5f) / 20;
            at(a0, bottom, 0, a0, 1);
            at(b0, top, height, b0, 0);
            at(a1, bottom, 0, a1, 1);
            at(b0, top, height, b0, 0);
            at(a1, bottom, 0, a1, 1);
            at(b1, top, height, b1, 0);
        }
    };
    // Tiles.js odd/even: every other play swings the other way.
    const float odd_even = play.index % 2 == 0 ? pi : 0;

    if (row.func == "MagicTarget") {
        // MagicTarget.js / MagicTargetSim.js: magic_target.tga on an N x N
        // square of cells following the ground (Altitude.generatePlane: an
        // even N is centred on the cell's lower-left corner), turning 0.5 / N
        // radians a tick inside it, alpha 128 + int(40 sin(angle)). Drops
        // texels with a channel under 0.1. Ends after the cast time.
        const bool done = age_ms > cast_time(lifetime_ms) || (play.caster && frame.casting && !frame.casting(play.caster));
        const int n = play.cells;
        if (done || n <= 0) return done;
        const int middle = n / 2;
        const int cx = int(std::floor(anchor[0] / cell)), cz = int(std::floor(anchor[2] / cell));
        for (int i = 0; i < n; ++i) {
            for (int j = 0; j < n; ++j) {
                const float x0 = float(cx - middle + i) * cell, z0 = float(cz - middle + j) * cell;
                const float x1 = x0 + cell, z1 = z0 + cell;
                const float inset = 0.01f;
                const float h0 = frame.ground(x0 + inset, z0 + inset), h1 = frame.ground(x1 - inset, z0 + inset);
                const float h2 = frame.ground(x0 + inset, z1 - inset), h3 = frame.ground(x1 - inset, z1 - inset);
                const float u0 = float(i) / float(n), u1 = float(i + 1) / float(n);
                const float v0 = float(j) / float(n), v1 = float(j + 1) / float(n);
                put(x0, h0, z0, u0, v0);
                put(x1, h1, z0, u1, v0);
                put(x1, h3, z1, u1, v1);
                put(x1, h3, z1, u1, v1);
                put(x0, h2, z1, u0, v1);
                put(x0, h0, z0, u0, v0);
            }
        }
        const int t = std::max(0, int(age_ms / tick_ms));
        const float angle = 0.5f / float(n) * float(t);
        Look look;
        look.texture = "data/texture/effect/magic_target.tga";
        look.color = {1, 1, 1, float(128 + int(40 * std::sin(angle))) / 255};
        look.min_channel = 0.1f;
        look.uv = {std::cos(angle), std::sin(angle), -std::sin(angle), std::cos(angle)};
        look.bias = 0.05f;
        submit(frame, vertices, look);
        return false;
    }
    if (row.func == "PropertyGround") {
        // PropertyGround.js (Volcano, Deluge, Violent Gale): a cone of
        // ring_*.tga, bottom 1 and top 3 cells by 2 high, both sizes times
        // max(0.5, sin(tick / 360 pi + random 0..10)); one of 16 turns
        // (i / 16 of a circle + tick / 8 degrees). Alpha 0.42; texels with a
        // channel under 0.5 dropped. No end of its own.
        const float size = std::max(0.5f, float(std::sin(now / (360 * std::numbers::pi) + play.random * 10)));
        const float turn = float(play.index % 16) * 2 * pi / 16 + float(now / 8 / 180) * pi;
        cone(number(parts, 0, 3) * size, number(parts, 1, 1) * size, number(parts, 2, 2), turn);
        Look look;
        look.texture = "data/texture/effect/" + (parts.size() > 3 ? parts[3] : std::string("ring_red")) + ".tga";
        look.color = {1, 1, 1, 0.42f};
        look.replace_alpha = true;
        look.min_channel = 0.5f;
        submit(frame, vertices, look);
        return !loops && lifetime_ms > 0 && age_ms > lifetime_ms;
    }
    if (row.func == "MagicRing") {
        // MagicRing.js (Preserve's cast): the same cone, top 2.45 / bottom
        // 0.8 cells, 2.8 high, turning tick / 4 degrees; alpha 0.7, texels
        // with a channel under 0.5 dropped; ends 10 s after it starts or when
        // the caster's cast ends (target.cast.display).
        const double end = number(parts, 4, 10000);
        const bool done = age_ms > end || (lifetime_ms > 0 && play.owner && frame.casting && !frame.casting(play.owner));
        if (done) return true;
        cone(number(parts, 0, 2.45f), number(parts, 1, 0.8f), number(parts, 2, 2.8f), float(now / 4 / 180) * pi);
        Look look;
        look.texture = "data/texture/effect/" + (parts.size() > 3 ? parts[3] : std::string("ring_jadu")) + ".tga";
        look.color = {1, 1, 1, 0.7f};
        look.replace_alpha = true;
        look.min_channel = 0.5f;
        submit(frame, vertices, look);
        return false;
    }
    if (row.func == "FlatColorTile") {
        // FlatColorTile.js (song and dance cells, Sheltering Bliss): a flat
        // square of one colour, half size 0.5 cell, at the cell's height.
        flat(anchor[0], anchor[1], anchor[2], number(parts, 4, 0.5f) * cell);
        Look look;
        look.color = {number(parts, 0, 1), number(parts, 1, 1), number(parts, 2, 1), number(parts, 3, 0.5f)};
        look.bias = 0.05f;
        submit(frame, vertices, look);
        return !loops && lifetime_ms > 0 && age_ms > lifetime_ms;
    }
    if (row.func == "HoveringTexture") {
        // Tiles.js HoveringTexture (Songs.js): a flat texture, half size
        // `size` cells, 0.4 - 0.2 sin(odd/even + tick / 540 pi) cells above
        // the cell; texture turned 180 degrees, alpha `alpha`, texels with a
        // channel under 0.1 dropped.
        const float lift = 0.4f - 0.2f * float(std::sin(odd_even + now / (540 * std::numbers::pi)));
        flat(anchor[0], anchor[1] + lift * cell, anchor[2], number(parts, 1, 0.5f) * cell);
        Look look;
        look.texture = play.texture;
        look.color = {1, 1, 1, number(parts, 2, 0.7f)};
        look.replace_alpha = true;
        look.min_channel = 0.1f;
        look.flip = true;
        submit(frame, vertices, look);
        return !loops && lifetime_ms > 0 && age_ms > lifetime_ms;
    }
    if (row.func == "FlatTexture") {
        // SpiderWeb.js (Fiber Lock) / LPEffect.js (Magnetic Earth): a flat
        // texture at the cell's height, half size base + swing sin(odd/even +
        // tick / 540 pi) cells, turned 180 degrees, alpha 0.7, texels with a
        // channel under 0.5 dropped.
        const float half = number(parts, 1, 1) + number(parts, 2, 0.05f) *
                                                     float(std::sin(odd_even + now / (540 * std::numbers::pi)));
        flat(anchor[0], anchor[1], anchor[2], half * cell);
        Look look;
        look.texture = parts.empty() ? std::string() : parts[0];
        look.color = {1, 1, 1, 0.7f};
        look.replace_alpha = true;
        look.min_channel = 0.5f;
        look.flip = true;
        look.bias = 0.05f;
        submit(frame, vertices, look);
        return !loops && lifetime_ms > 0 && age_ms > lifetime_ms;
    }
    if (row.func == "SwirlingAura") {
        // SwirlingAura.js (level 99 aura, EF_LEVEL99): three bands of 21
        // points over 315 degrees (15.75 apart), turning 3/4/5 degrees per
        // 25 ms from 0/90/180, feet (3.9 + 0.2 ec) x 0.132 cells out, humps
        // (15 - 2 ec) x 0.22 cells high leaning at 55/50/45 degrees, grown in
        // over 90 steps. Blue (100, 100, 255), alpha 120, additive.
        const float process = float(age_ms / 25);
        for (int ec = 0; ec < 3; ++ec) {
            const float rot = std::fmod(float(ec * 90) + process * float(ec + 3), 360.0f);
            const float max_height = float(15 - 2 * ec) * 0.22f, distance = (3.9f + 0.2f * float(ec)) * 0.22f * 0.6f;
            const float rise = float(55 - 5 * ec) * deg;
            std::array<std::array<float, 4>, 21> base{}, top{};
            for (int k = 0; k < 21; ++k) {
                const float limit = std::sin((90 + float(k - 10) * 9) * deg);
                const float full = max_height * limit;
                const float h = process <= 90 ? std::clamp(full * std::sin(process * deg), 0.0f, full) : full;
                const float angle = (rot + float(k) * 15.75f) * deg;
                const float c = std::cos(angle), s = std::sin(angle);
                base[std::size_t(k)] = {distance * c, 0, distance * s, float(k) / 20};
                top[std::size_t(k)] = {distance * c + std::cos(rise) * h * c, std::sin(rise) * h,
                                       distance * s + std::cos(rise) * h * s, float(k) / 20};
            }
            const auto at = [&](const std::array<float, 4>& p, float v) {
                put(anchor[0] + p[0] * cell, anchor[1] + p[1] * cell, anchor[2] + p[2] * cell, p[3], v);
            };
            for (std::size_t k = 0; k + 1 < 21; ++k) {
                at(base[k], 1);
                at(top[k], 0);
                at(base[k + 1], 1);
                at(top[k], 0);
                at(top[k + 1], 0);
                at(base[k + 1], 1);
            }
        }
        Look look;
        look.texture = "data/texture/effect/" + (parts.empty() ? std::string("ring_blue.tga") : parts[0]);
        look.color = {100.0f / 255, 100.0f / 255, 1, 120.0f / 255};
        look.min_alpha = 0.01f;
        look.black = 0.01f;
        look.additive = true;
        look.bias = 0.01f;
        submit(frame, vertices, look);
        return !loops && lifetime_ms > 0 && age_ms > lifetime_ms;
    }
    if (row.func == "GroundAura") {
        // GroundAura.js (EF_LEVEL99_2): two flat pikapika2.bmp squares turned
        // 0 and 23 degrees, sizes (size + distance, size + 2 distance) / 35
        // cells breathing every 25 ms (calculateSize, its degree / radian
        // mix kept); white at 0.8, additive.
        const double step_ms = 25;
        const double dt = std::min(now - play.aura_ms, 250.0);
        play.aura_ms = now;
        play.aura_accum_ms += std::max(0.0, dt);
        const float size = number(parts, 0, 100);
        while (play.aura_accum_ms >= step_ms) {
            play.aura_accum_ms -= step_ms;
            for (int i = 0; i < 2; ++i) {
                auto& quad = play.aura[std::size_t(i)];
                quad.rise += 3;
                if (quad.rise != 0 && std::fmod(quad.rise, 180.0f) == 0) {
                    quad.direction *= -1;
                    if ((quad.direction < 0 && quad.size[0] < quad.initial[0]) ||
                        (quad.direction > 0 && quad.size[0] > quad.initial[0])) {
                        quad.size = quad.initial;
                    }
                }
                if (quad.rise >= 360) quad.rise -= 360;
                // calculateSize: Math.sin / Math.cos of degree numbers.
                const float distance = 15;
                const float reach = distance * 0.8f + distance * 0.1f * (std::sin(quad.rise) + 1);
                float angle = float(i * 23);
                const auto next = [&] {
                    angle += 90;
                    if (angle >= 360) angle -= 360;
                    return angle;
                };
                const float start_x = std::cos(angle) * reach, end_x = std::cos(next()) * reach;
                const float start_y = std::sin(next()) * reach, end_y = std::sin(next()) * reach;
                quad.size[0] += std::abs(end_x - start_x) * quad.direction / (size / 2);
                quad.size[1] += std::abs(end_y - start_y) * quad.direction / (size / 2);
            }
        }
        for (int i = 0; i < 2; ++i) {
            vertices.clear();
            const auto& quad = play.aura[std::size_t(i)];
            const float sx = quad.size[0] / 35 * cell, sz = quad.size[1] / 35 * cell;
            const float a = float(i * 23) * deg, c = std::cos(a), s = std::sin(a);
            const auto at = [&](float px, float pz, float u, float v) {
                const float x = px * sx, z = pz * sz;
                put(anchor[0] + x * c - z * s, anchor[1] + 0.05f * cell, anchor[2] + x * s + z * c, u, v);
            };
            at(-0.5f, -0.5f, 0, 0);
            at(0.5f, -0.5f, 1, 0);
            at(-0.5f, 0.5f, 0, 1);
            at(0.5f, -0.5f, 1, 0);
            at(0.5f, 0.5f, 1, 1);
            at(-0.5f, 0.5f, 0, 1);
            Look look;
            look.texture = "data/texture/effect/" + (parts.size() > 2 ? parts[2] : std::string("pikapika2.bmp"));
            look.color = {1, 1, 1, 0.8f};
            look.min_alpha = 0.01f;
            look.additive = true;
            look.bias = 0.01f * float(1 + i);
            submit(frame, vertices, look);
        }
        return !loops && lifetime_ms > 0 && age_ms > lifetime_ms;
    }
    if (row.func == "RotateLine") {
        // RotateLine.js / RotateLineSim.js (Huuma / Kunai cast, 986): four
        // cloud11.tga ribbons round the caster for cast time / 16 ticks,
        // stepped a tick at a time; the circle turns with the camera (0
        // degrees screen right, 90 away). 986 dark grey (50, 50, 50), normal
        // blending; 1000 blue (100, 100, 255), additive.
        const int effect = int(number(parts, 0, 986));
        // Client batch 11: 1000 with no cast time (played by the server, e.g.
        // KO_HUUMARANKA) lasts rustnarok world_fx.rs LENGTH (line 28), 60
        // ticks: ninja.rs Ribbons::begin sets no length of its own.
        const int frames = effect == 1000 && lifetime_ms <= 0 ? 60 : std::max(0, int(cast_time(lifetime_ms) / 16));
        if (age_ms > frames * tick_ms) return true;
        const int t = std::min(frames, int(age_ms / tick_ms) + 1);
        for (; play.line_age < t; ++play.line_age) {
            const int age = play.line_age;
            for (auto& line : play.lines) {
                auto& head = line.points[0];
                head.angle = std::fmod(head.angle + 5, 360.0f);
                head.span = std::min(180.0f, head.span + 3);
                if (age < 13) {
                    head.alpha += 1;
                } else {
                    head.radius += 0.1f;
                    if (age > 50) head.alpha = std::max(0.0f, head.alpha - 1);
                }
                for (int i = 1; i < 21; ++i) {
                    auto& point = line.points[std::size_t(i)];
                    point.angle = std::fmod(head.angle + 5.0f * float(i), 360.0f);
                    point.span = std::min(180.0f, head.span + 3.0f * float(i));
                    if (age < 13) {
                        point.alpha = head.alpha + float(i);
                    } else {
                        point.radius = head.radius + 0.1f * float(i);
                        if (age > 50) point.alpha = std::max(0.0f, head.alpha - float(i));
                    }
                }
            }
        }
        // cameraFrame: screen right and away from the camera, on the ground.
        const auto& m = frame.view;
        float rx = m[0], rz = m[8];
        float length = std::hypot(rx, rz);
        if (length <= 0) length = 1;
        rx /= length;
        rz /= length;
        float ax = m[1], az = m[9];
        length = std::hypot(ax, az);
        if (length < 1e-6f) {
            ax = -rz;
            az = rx;
        } else {
            ax /= length;
            az /= length;
        }
        const bool blue = effect == 1000;
        const std::array<float, 3> rgb = blue ? std::array<float, 3>{100, 100, 255} : std::array<float, 3>{50, 50, 50};
        for (const auto& line : play.lines) {
            const float lean = std::cos(line.tilt * deg);
            struct Corner {
                float x, y, z;
            };
            std::array<std::array<Corner, 2>, 21> corners{};
            for (int i = 0; i < 21; ++i) {
                const auto& point = line.points[std::size_t(i)];
                const float p = std::fmod(std::trunc(point.span / 21) * float(i) + point.angle, 360.0f) * deg;
                const float c = std::cos(p), s = std::sin(p);
                const auto place = [&](float px, float pz, float up) {
                    return Corner{anchor[0] + rx * px + ax * pz, anchor[1] + up, anchor[2] + rz * px + az * pz};
                };
                corners[std::size_t(i)][0] = place(c * point.radius, s * point.radius, line.height);
                corners[std::size_t(i)][1] = place(c * (point.radius + lean), s * (point.radius + lean),
                                                   line.height - 3 + std::sin(line.tilt * deg));
            }
            for (int i = 1; i < 21; ++i) {
                const float alpha = line.points[std::size_t(i)].alpha;
                if (alpha <= 0) continue;
                const std::array<float, 4> color{rgb[0] / 255, rgb[1] / 255, rgb[2] / 255, std::min(255.0f, alpha) / 255};
                const float u0 = float(i - 1) / 21, u1 = float(i) / 21;
                const auto& prev = corners[std::size_t(i - 1)];
                const auto& cur = corners[std::size_t(i)];
                const std::array<std::array<float, 5>, 4> quad{{{prev[1].x, prev[1].y, prev[1].z, u0, 0},
                                                                {cur[1].x, cur[1].y, cur[1].z, u1, 0},
                                                                {prev[0].x, prev[0].y, prev[0].z, u0, 1},
                                                                {cur[0].x, cur[0].y, cur[0].z, u1, 1}}};
                for (const int k : {0, 1, 2, 2, 1, 3}) {
                    const auto& q = quad[std::size_t(k)];
                    put(q[0], q[1], q[2], q[3], q[4], color);
                }
            }
        }
        Look look;
        look.texture = "data/texture/effect/cloud11.tga";
        look.additive = blue;
        submit(frame, vertices, look);
        return false;
    }
    // Camera-facing squares: the view's right and up in world space.
    const auto& view = frame.view;
    const Vec3 right{view[0], view[4], view[8]}, up{view[1], view[5], view[9]};
    const auto facing = [&](Vec3 center, float half, std::array<float, 4> c) {
        const auto corner = [&](float sx, float sy, float u, float v) {
            put(center[0] + (right[0] * sx + up[0] * sy) * half, center[1] + (right[1] * sx + up[1] * sy) * half,
                center[2] + (right[2] * sx + up[2] * sy) * half, u, v, c);
        };
        corner(-1, -1, 0, 0);
        corner(1, -1, 1, 0);
        corner(1, 1, 1, 1);
        corner(1, 1, 1, 1);
        corner(-1, 1, 0, 1);
        corner(-1, -1, 0, 0);
    };
    if (row.func == "Level99Bubble" && play.bubble) {
        // Level99Bubble.js render (level99_bubble.cpp): squares of radius
        // 2.4 x 0.22 x 0.6 cells, (80, 80, 255) at their alpha, drawn twice,
        // additive, depth tested without depth writes. The JS turns each
        // square by the camera's angles; here they face the camera.
        play.bubble->advance(now);
        const auto color = play.bubble->color();
        for (const auto& quad : play.bubble->quads(anchor)) {
            for (int pass = 0; pass < play.bubble->passes(); ++pass) {
                facing(quad.center, play.bubble->radius(), {color[0], color[1], color[2], quad.alpha});
            }
        }
        Look look;
        look.texture = "data/texture/effect/" + (parts.empty() || parts[0].empty() ? std::string("whitelight.tga") : parts[0]);
        look.additive = true;
        look.bias = 0.01f;
        submit(frame, vertices, look);
        return !loops && lifetime_ms > 0 && age_ms > lifetime_ms;
    }
    if (row.func == "WarlockSphere") {
        // WarlockSphere.js: one sphere per summon (Entity.js counts
        // Summon1..5), circling 1 cell out and 2 cells up, each turned
        // (i % 5) x 72 degrees on, all turning tick / 64 degrees (tick in
        // ms); up to 5 spheres: a blue square of half size 0.25 cell under
        // a (0.8, 0.8, 1) one of 0.15, alpha rising 0.005 a draw;
        // thunder_center.bmp, additive, no depth test.
        // --effect-test (not tied to statuses) shows 5 for 3 s (this
        // project's own choice, to have something to look at).
        const int count = loops ? body_.spheres(play.owner) : 5;
        if (!loops && age_ms > 3000) return true;
        const float fade = std::min(1.0f, float(age_ms / tick_ms) * 0.005f);
        for (int i = count; i > 0; --i) {
            const float angle = float(i % 5) * 2 * pi / 5 - float(now / 64 / 180) * pi;
            const Vec3 center{anchor[0] + std::cos(angle) * cell, anchor[1] + 2 * cell, anchor[2] + std::sin(angle) * cell};
            if (i > 10) {
                facing(center, 0.55f * cell, {0, 0, 1, 0.2f * fade});
            } else if (i > 5) {
                facing(center, 0.35f * cell, {0, 0, 1, 0.6f * fade});
            } else {
                facing(center, 0.25f * cell, {0, 0, 1, fade});
                facing(center, 0.15f * cell, {0.8f, 0.8f, 1, fade});
            }
        }
        Look look;
        look.texture = "data/texture/effect/" + (parts.empty() || parts[0].empty() ? std::string("thunder_center.bmp") : parts[0]);
        look.additive = true;
        look.depth_test = false;
        submit(frame, vertices, look);
        return false;
    }
    return true;
}

std::optional<std::array<float, 4>> FuncEffects::body_color(std::uint32_t unit, double now_ms, bool casting) {
    std::optional<std::array<float, 4>> out = body_.color(unit, casting, now_ms);
    const auto multiply = [&](std::array<float, 3> color) {
        if (!out) out = std::array<float, 4>{1, 1, 1, 1};
        for (int c = 0; c < 3; ++c) (*out)[std::size_t(c)] *= color[std::size_t(c)];
    };
    std::erase_if(bodies_, [&](const Body& body) {
        const double age_ms = now_ms - body.start_ms;
        if (age_ms < 0) return false;
        const int frame = int(age_ms / tick_ms);
        if (body.func == "CasterStrobe") {
            // CasterStrobe.js: white on odd ticks and black on even ones from
            // tick 6 to 60, then back by 8 out of 255 a tick.
            float shade = 1;
            if (frame >= 6 && frame <= 60) shade = frame % 2 ? 1.0f : 0.0f;
            else if (frame > 60) shade = std::min(1.0f, float(frame - 60) * 8 / 255);
            if (frame > 60 && shade >= 1) return true;
            if (body.unit == unit) multiply({shade, shade, shade});
            return false;
        }
        // CasterMarks.js: the schedule's colour while it plays, then the last
        // colour brought back by 8 a tick (recoverColor).
        std::optional<std::array<float, 3>> color;
        if (frame < body.frames) {
            color = marks_color_at(body.effect, frame);
        } else if (const auto last = marks_color_at(body.effect, body.frames - 1)) {
            const int steps = frame - body.frames;
            bool back = true;
            color = std::array<float, 3>{};
            for (int c = 0; c < 3; ++c) {
                (*color)[std::size_t(c)] = std::min(255.0f, (*last)[std::size_t(c)] + 8.0f * float(steps));
                back = back && (*color)[std::size_t(c)] >= 255;
            }
            if (back) return true;
        } else {
            return true;
        }
        if (color && body.unit == unit) multiply({(*color)[0] / 255, (*color)[1] / 255, (*color)[2] / 255});
        return false;
    });
    return out;
}

float FuncEffects::quake_side(double now_ms) {
    // Camera.js processQuake: each frame the camera moves sideways by
    // (random -0.25..0.25 + side) x 0.1 cells, side flipping between 1 and -1.
    std::uniform_real_distribution<float> jitter(-0.25f, 0.25f);
    float side = 0;
    std::erase_if(quakes_, [&](Quake& quake) {
        if (now_ms < quake.start_ms) return false;
        if (now_ms >= quake.start_ms + quake.duration_ms) return true;
        side += (jitter(random_) + quake.side) * 0.1f * cell;
        quake.side = -quake.side;
        return false;
    });
    return side;
}
