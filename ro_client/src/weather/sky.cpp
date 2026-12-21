#include "weather/sky.hpp"

#include "render/gl.hpp"

#include <algorithm>
#include <cmath>
#include <iostream>
#include <stdexcept>

using namespace gl;

namespace {

constexpr float cell = 5;               // world units in a cell
constexpr std::size_t max_clouds = 150; // Sky.js MAX_CLOUDS

struct SkyEntry {
    const char* map;
    std::array<float, 4> sky;
    std::array<float, 3> cloud;
};
// WeatherEffect.js Weather.sky ("<map>.rsw").
constexpr SkyEntry sky_table[]{
    {"airplane", {0.4f, 0.6f, 0.8f, 1.0f}, {1.0f, 1.0f, 1.0f}},
    {"airplane_01", {0.4f, 0.6f, 0.8f, 1.0f}, {1.0f, 1.0f, 1.0f}},
    {"gonryun", {0.4f, 0.6f, 0.8f, 1.0f}, {1.0f, 1.0f, 1.0f}},
    {"gon_dun02", {0.4f, 0.6f, 0.8f, 1.0f}, {1.0f, 1.0f, 1.0f}},
    {"himinn", {0.4f, 0.6f, 0.8f, 1.0f}, {1.0f, 1.0f, 1.0f}},
    {"ra_temsky", {0.4f, 0.6f, 0.8f, 1.0f}, {1.0f, 1.0f, 1.0f}},
    {"rwc01", {0.4f, 0.6f, 0.8f, 1.0f}, {1.0f, 1.0f, 1.0f}},
    {"sch_gld", {0.4f, 0.6f, 0.8f, 1.0f}, {1.0f, 1.0f, 1.0f}},
    {"valkyrie", {0.4f, 0.6f, 0.8f, 1.0f}, {1.0f, 1.0f, 1.0f}},
    {"yuno", {0.4f, 0.6f, 0.8f, 1.0f}, {1.0f, 1.0f, 1.0f}},
    {"5@tower", {0.2f, 0.0f, 0.2f, 1.0f}, {1.0f, 0.7f, 0.7f}},
    {"thana_boss", {0.88f, 0.83f, 0.76f, 1.0f}, {0.37f, 0.0f, 0.0f}},
};

// Clouds are eye-space quads (camera facing), like the weather sprites.
const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec2 a_uv;
layout(location = 2) in vec4 a_color;
uniform mat4 u_projection;
out vec2 v_uv;
out vec4 v_color;
void main() {
    v_uv = a_uv;
    v_color = a_color;
    gl_Position = u_projection * vec4(a_position, 1.0);
}
)";

const char* fragment_source = R"(#version 330 core
in vec2 v_uv;
in vec4 v_color;
uniform sampler2D u_texture;
out vec4 frag_color;
void main() {
    vec4 texel = texture(u_texture, v_uv);
    if (texel.a <= 0.0) discard;
    frag_color = texel * v_color;
}
)";

GLuint compile(GLenum type, const char* source) {
    const auto shader = glCreateShader(type);
    glShaderSource(shader, 1, &source, nullptr);
    glCompileShader(shader);
    GLint ok = 0;
    glGetShaderiv(shader, GL_COMPILE_STATUS, &ok);
    if (!ok) {
        char log[2048]{};
        glGetShaderInfoLog(shader, sizeof log, nullptr, log);
        glDeleteShader(shader); // review client#35
        throw std::runtime_error(std::string("sky shader: ") + log);
    }
    return shader;
}

} // namespace

Sky::~Sky() {
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
    if (program_) glDeleteProgram(program_);
}

void Sky::enter_map(const std::string& name) {
    if (name == map_) return;
    map_ = name;
    ready_ = false;
    // Sky.init: not in the table -> black, no clouds.
    clear_ = {0, 0, 0, 1};
    display_ = false;
    for (const auto& entry : sky_table) {
        if (name == entry.map) {
            clear_ = entry.sky;
            cloud_color_ = entry.cloud;
            display_ = true;
        }
    }
}

void Sky::cloud_init(Cloud& cloud, Vec3 hero, double now) {
    // cloudInit (cells): within 35 cells of the hero, 10 cells under the ground.
    const auto offset = [&] { return float(int(random() * 35)) * (random() > 0.5f ? 1.0f : -1.0f); };
    cloud.pos = {hero[0] / cell + offset(), hero[2] / cell + offset(), -10};
    cloud.dir = {random() * 0.02f - 0.01f, random() * 0.02f - 0.01f, random() * 0.002f - 0.001f};
    cloud.born_ms = cloud.death_ms != 0 ? cloud.death_ms + 2000 : now;
    cloud.death_ms = cloud.born_ms + 6000;
    cloud.last_ms = cloud.born_ms;
}

bool Sky::ensure_program() {
    if (program_) return true;
    // review client#35: a shader that fails is reported once and the clouds
    // are left out, instead of keeping (and drawing with) a broken program.
    if (failed_) return false;
    GLuint vs = 0, fs = 0;
    try {
        vs = compile(GL_VERTEX_SHADER, vertex_source);
        fs = compile(GL_FRAGMENT_SHADER, fragment_source);
    } catch (const std::exception& error) {
        if (vs) glDeleteShader(vs);
        std::cerr << error.what() << '\n';
        failed_ = true;
        return false;
    }
    const GLuint program = glCreateProgram();
    glAttachShader(program, vs);
    glAttachShader(program, fs);
    glLinkProgram(program);
    glDeleteShader(vs); // flagged; freed with the program
    glDeleteShader(fs);
    GLint ok = 0;
    glGetProgramiv(program, GL_LINK_STATUS, &ok);
    if (!ok) {
        char log[2048]{};
        glGetProgramInfoLog(program, sizeof log, nullptr, log);
        glDeleteProgram(program);
        std::cerr << "sky shader link failed: " << log << '\n';
        failed_ = true;
        return false;
    }
    program_ = program;
    u_projection_ = glGetUniformLocation(program_, "u_projection");
    u_texture_ = glGetUniformLocation(program_, "u_texture");
    glGenVertexArrays(1, &vao_);
    glBindVertexArray(vao_);
    glGenBuffers(1, &vbo_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    const int sizes[]{3, 2, 4};
    int offset = 0;
    for (GLuint i = 0; i < 3; ++i) {
        glVertexAttribPointer(i, sizes[i], GL_FLOAT, GL_FALSE, 9 * sizeof(float),
                              reinterpret_cast<const void*>(std::uintptr_t(offset * sizeof(float))));
        glEnableVertexAttribArray(i);
        offset += sizes[i];
    }
    return true;
}

void Sky::draw(const Mat4& projection, const Mat4& view, MapRenderer& renderer, Vec3 hero, double now) {
    drawn_ = 0;
    if (!display_) return;
    if (!ready_) {
        // setUpCloudData: staggered first lives, texture 0..6 (the JS
        // reserves 8 slots and picks (random * 7) | 0), sorted by texture.
        clouds_.assign(max_clouds, Cloud{});
        for (auto& cloud : clouds_) {
            cloud_init(cloud, hero, now);
            cloud.sprite = int(random() * 7);
            cloud.death_ms = cloud.born_ms + random() * 8000;
            cloud.born_ms -= 2000;
        }
        std::sort(clouds_.begin(), clouds_.end(), [](const Cloud& a, const Cloud& b) { return a.sprite < b.sprite; });
        ready_ = true;
    }
    // SpriteRenderer size 500 pixels (xSize 5: pixel / 35 cells).
    const float half = 500.0f / 35 * cell / 2;
    const auto light = renderer.sky_light(hero);
    std::array<std::vector<float>, 7> vertices;
    for (auto& c : clouds_) {
        float opacity;
        if (c.born_ms + 1000 > now) opacity = float((now - c.born_ms) / 1000);  // appear
        else if (c.death_ms + 2000 < now) cloud_init(c, hero, now), opacity = 0; // remove
        else if (c.death_ms < now) opacity = 1 - float((now - c.death_ms) / 2000); // disappear
        else opacity = 1;
        // Moved by dt / 25 ms (dt at most 250).
        const double dt = std::min(now - c.last_ms, 250.0);
        c.last_ms = now;
        for (std::size_t k = 0; k < 3; ++k) c.pos[k] += c.dir[k] * float(dt / 25);
        if (opacity <= 0) continue;
        const auto e = transform(view, {c.pos[0] * cell, c.pos[2] * cell, c.pos[1] * cell, 1});
        auto& out = vertices[std::size_t(std::clamp(c.sprite, 0, 6))];
        // Not in the original: by night over a remade town its clouds are dark too.
        const auto put = [&](float dx, float dy, float u, float v) {
            out.insert(out.end(), {e[0] + dx, e[1] + dy, e[2], u, v, cloud_color_[0] * light[0], cloud_color_[1] * light[1], cloud_color_[2] * light[2], opacity});
        };
        put(-half, half, 0, 0);
        put(half, half, 1, 0);
        put(-half, -half, 0, 1);
        put(half, half, 1, 0);
        put(half, -half, 1, 1);
        put(-half, -half, 0, 1);
        ++drawn_;
    }
    if (!ensure_program()) return;
    glUseProgram(program_);
    glBindVertexArray(vao_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniform1i(u_texture_, 0);
    glEnable(GL_BLEND);
    gl::glBlendFuncSeparate(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA, GL_ZERO, GL_ONE);
    const bool had_depth = glIsEnabled(GL_DEPTH_TEST);
    glEnable(GL_DEPTH_TEST); // runWithDepth(true, false, ...): tested, not written
    glDepthMask(GL_FALSE);
    for (std::size_t i = 0; i < vertices.size(); ++i) {
        if (vertices[i].empty()) continue;
        const std::string path = "data/texture/effect/cloud" + std::to_string(i + 1) + ".tga";
        const GLuint texture = renderer.texture(path);
        // review client#33: the miss count only grows on the first lookup;
        // later frames got the shared white fallback (a white square, and the
        // wrap below changed it for every other user).
        if (renderer.is_fallback(texture)) continue;
        gl::glActiveTexture(GL_TEXTURE0);
        glBindTexture(GL_TEXTURE_2D, texture);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
        glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices[i].size() * sizeof(float)), vertices[i].data(), GL_DYNAMIC_DRAW);
        glDrawArrays(GL_TRIANGLES, 0, GLsizei(vertices[i].size() / 9));
    }
    glDepthMask(GL_TRUE);
    if (!had_depth) glDisable(GL_DEPTH_TEST);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
}
