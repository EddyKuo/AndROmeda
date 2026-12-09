#include "weather/rain_puddles.hpp"

#include "render/gl.hpp"

#include <stdexcept>
#include <string>

using namespace gl;

namespace {

// RainWeather.vs: the unit quad scaled by size / 35 cells, turned about the
// vertical by uAngle. Here in world units (Y up); v_js is the same point in
// the JS world space (cells, x / -height / y) for the Fresnel term.
const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec2 a_uv;
uniform mat4 u_projection, u_view;
uniform vec3 u_world, u_js;
uniform vec4 u_size; // x, y: uSize
uniform float u_angle;
out vec2 v_uv;
out vec3 v_js;
out float v_eye_depth;
void main() {
    vec3 pos = vec3(a_position.x * u_size.x / 35.0, a_position.y, a_position.z * u_size.y / 35.0);
    float c = cos(u_angle), s = sin(u_angle);
    vec3 turned = vec3(pos.x * c - pos.z * s, pos.y, pos.x * s + pos.z * c);
    v_js = u_js + turned;
    vec4 eye = u_view * vec4(u_world + turned * 5.0, 1.0);
    v_eye_depth = -eye.z;
    gl_Position = u_projection * eye;
    gl_Position.z -= 0.01; // uZIndex 1 * 0.01
    v_uv = a_uv;
}
)";

// RainWeather.fs.
const char* fragment_body = R"(
in vec2 v_uv;
in vec3 v_js;
in float v_eye_depth;
uniform sampler2D u_texture;
uniform float u_alpha, u_time;
uniform vec3 u_camera;
out vec4 frag_color;
void main() {
    vec2 uv = v_uv;
    vec2 center = vec2(0.5, 0.5);
    float dist = distance(uv, center);
    float wave1 = sin(dist * 20.0 - u_time * 2.2) * 0.5 + 0.5;
    float wave2 = sin(dist * 12.0 + u_time * 1.4 + v_js.x * 0.5) * 0.5 + 0.5;
    float combined = (wave1 * 0.7 + wave2 * 0.3) * (1.0 - dist * 2.0);
    vec4 tex = texture(u_texture, uv + (uv - center) * combined * 0.035);
    if (tex.a < 0.01) discard;
    vec3 view_dir = normalize(u_camera - v_js);
    // review client#26: pow() of a negative base is undefined in GLSL (NaN on
    // most drivers); combined goes below 0 past dist 0.5 (the quad's corners)
    // and 1 - dot can dip below 0 by rounding. RainWeather.fs passes them
    // as they are; clamp the bases to 0 (the distortion above keeps the sign).
    float fresnel = pow(clamp(1.0 - max(0.0, dot(view_dir, vec3(0.0, 1.0, 0.0))), 0.0, 1.0), 3.5);
    float lit = max(0.0, combined);
    vec3 sky = vec3(0.88, 0.92, 1.0);
    float reflect_factor = (pow(lit, 2.5) * 0.45 + fresnel * 0.5) * 0.8;
    tex.rgb *= 0.98;
    tex.rgb = mix(tex.rgb, sky, reflect_factor);
    tex.rgb += vec3(pow(lit, 8.0) * 0.55 + fresnel * 0.1);
    vec4 color = tex * vec4(1.0, 1.0, 1.0, u_alpha);
    if (u_fog_use) color.rgb = mix(color.rgb, u_fog_color, fog_amount(v_eye_depth));
    frag_color = color;
}
)";

GLuint compile(GLenum type, const std::string& source) {
    const auto shader = glCreateShader(type);
    const char* text = source.c_str();
    glShaderSource(shader, 1, &text, nullptr);
    glCompileShader(shader);
    GLint ok = 0;
    glGetShaderiv(shader, GL_COMPILE_STATUS, &ok);
    if (!ok) {
        char log[2048];
        glGetShaderInfoLog(shader, sizeof log, nullptr, log);
        glDeleteShader(shader); // review client#35: do not leak the failed shader
        throw std::runtime_error(std::string("puddle shader: ") + log);
    }
    return shader;
}

} // namespace

RainPuddles::~RainPuddles() {
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
    if (program_) glDeleteProgram(program_);
}

void RainPuddles::ensure_program() {
    if (program_) return;
    // review client#35: build into a local; on failure free the shaders and the
    // program and leave program_ at 0 instead of caching a broken program.
    const auto vs = compile(GL_VERTEX_SHADER, vertex_source);
    GLuint fs = 0;
    try {
        fs = compile(GL_FRAGMENT_SHADER, std::string("#version 330 core\n") + fog_glsl + fragment_body);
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
        throw std::runtime_error(std::string("puddle shader link failed: ") + log);
    }
    program_ = program;
    const auto location = [&](const char* name) { return glGetUniformLocation(program_, name); };
    u_projection_ = location("u_projection");
    u_view_ = location("u_view");
    u_texture_ = location("u_texture");
    u_world_ = location("u_world");
    u_js_ = location("u_js");
    u_size_ = location("u_size");
    u_angle_ = location("u_angle");
    u_alpha_ = location("u_alpha");
    u_time_ = location("u_time");
    u_camera_ = location("u_camera");
    u_fog_use_ = location("u_fog_use");
    u_fog_near_ = location("u_fog_near");
    u_fog_far_ = location("u_fog_far");
    u_fog_color_ = location("u_fog_color");
    glGenVertexArrays(1, &vao_);
    glBindVertexArray(vao_);
    glGenBuffers(1, &vbo_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    // RainWeather.js initPuddleShader: two triangles, x / z in -0.5..0.5.
    const float vertices[]{-0.5f, 0, -0.5f, 0, 0, 0.5f, 0, -0.5f, 1, 0, 0.5f, 0, 0.5f, 1, 1,
                           0.5f,  0, 0.5f,  1, 1, -0.5f, 0, 0.5f, 0, 1, -0.5f, 0, -0.5f, 0, 0};
    glBufferData(GL_ARRAY_BUFFER, sizeof vertices, vertices, GL_STATIC_DRAW);
    glVertexAttribPointer(0, 3, GL_FLOAT, GL_FALSE, 5 * sizeof(float), nullptr);
    glEnableVertexAttribArray(0);
    glVertexAttribPointer(1, 2, GL_FLOAT, GL_FALSE, 5 * sizeof(float), reinterpret_cast<const void*>(3 * sizeof(float)));
    glEnableVertexAttribArray(1);
}

void RainPuddles::draw(const Mat4& projection, const Mat4& view, GLuint texture, const std::optional<MapFog>& fog,
                       Vec3 camera_js, float time_s, const std::vector<Puddle>& puddles) {
    if (puddles.empty()) return;
    ensure_program();
    glUseProgram(program_);
    glBindVertexArray(vao_);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, view.data());
    glUniform1i(u_fog_use_, fog.has_value());
    if (fog) {
        glUniform1f(u_fog_near_, fog->start * 240);
        glUniform1f(u_fog_far_, fog->end * 240);
        glUniform3f(u_fog_color_, fog->color[0], fog->color[1], fog->color[2]);
    }
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, texture);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    glUniform1i(u_texture_, 0);
    glUniform1f(u_time_, time_s);
    glUniform3f(u_camera_, camera_js[0], camera_js[1], camera_js[2]);
    glEnable(GL_BLEND);
    gl::glBlendFuncSeparate(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA, GL_ZERO, GL_ONE);
    const bool had_depth = glIsEnabled(GL_DEPTH_TEST);
    glEnable(GL_DEPTH_TEST);
    glDepthMask(GL_FALSE);
    for (const auto& p : puddles) {
        glUniform3f(u_world_, p.world[0], p.world[1], p.world[2]);
        glUniform3f(u_js_, p.js[0], p.js[1], p.js[2]);
        glUniform4f(u_size_, p.size, p.size, 0, 0);
        glUniform1f(u_angle_, p.angle);
        glUniform1f(u_alpha_, p.alpha);
        glDrawArrays(GL_TRIANGLES, 0, 6);
    }
    glDepthMask(GL_TRUE);
    if (!had_depth) glDisable(GL_DEPTH_TEST);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
}
