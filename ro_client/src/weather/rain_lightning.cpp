#include "weather/rain_lightning.hpp"

#include "render/gl.hpp"

#include <algorithm>
#include <cmath>
#include <functional>
#include <stdexcept>
#include <string>

using namespace gl;

namespace {

constexpr int canvas_width = 1024, canvas_height = 512;

struct Segment {
    float x1, y1, x2, y2, width;
};

// RainLightning.fs: scene + bolt.rgb * (bolt.a * alpha). The texture holds
// rgb already times a (premultiplied), so the pass adds texel.rgb * alpha.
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
uniform sampler2D u_texture;
uniform float u_alpha;
out vec4 frag_color;
void main() {
    // UNPACK_FLIP_Y_WEBGL: the canvas's top row at the top of the screen.
    vec4 bolt = texture(u_texture, vec2(v_uv.x, 1.0 - v_uv.y));
    frag_color = vec4(bolt.rgb * u_alpha, 1.0);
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
        throw std::runtime_error(std::string("lightning shader: ") + log);
    }
    return shader;
}

// Three box blurs approximating a Gaussian of sigma (canvas shadowBlur / 2).
void box_blur(std::vector<float>& data, int width, int height, float sigma) {
    const double ideal = std::sqrt(12.0 * sigma * sigma / 3 + 1);
    int lower = int(std::floor(ideal));
    if (lower % 2 == 0) --lower;
    const int upper = lower + 2;
    const int m = int(std::lround((12.0 * sigma * sigma - 3.0 * lower * lower - 12.0 * lower - 9) / (-4.0 * lower - 4)));
    std::vector<float> scratch(data.size());
    const auto pass = [&](int radius, bool horizontal) {
        const int lines = horizontal ? height : width, length = horizontal ? width : height;
        const auto at = [&](int line, int i) -> std::size_t {
            return horizontal ? std::size_t(line) * std::size_t(width) + std::size_t(i)
                              : std::size_t(i) * std::size_t(width) + std::size_t(line);
        };
        const float scale = 1.0f / float(2 * radius + 1);
        for (int line = 0; line < lines; ++line) {
            float sum = 0;
            for (int i = -radius; i <= radius; ++i) {
                if (i >= 0 && i < length) sum += data[at(line, i)];
            }
            for (int i = 0; i < length; ++i) {
                scratch[at(line, i)] = sum * scale;
                const int out = i - radius, in = i + radius + 1;
                if (out >= 0) sum -= data[at(line, out)];
                if (in < length) sum += data[at(line, in)];
            }
        }
        data.swap(scratch);
    };
    for (int i = 0; i < 3; ++i) {
        const int radius = ((i < m ? lower : upper) - 1) / 2;
        pass(radius, true);
        pass(radius, false);
    }
}

} // namespace

RainLightning::Image RainLightning::rasterize(std::mt19937& random, std::size_t* segment_count) {
    auto uniform = [&] { return std::uniform_real_distribution<float>(0, 1)(random); };
    auto range = [&](float min, float max) { return min + uniform() * (max - min); };
    const float w = canvas_width, h = canvas_height;
    std::vector<Segment> segments;

    // drawBoltSegment: midpoint displacement down to displacements under 4,
    // with a 28% chance of a side branch while the displacement is over 12.
    std::function<void(float, float, float, float, float, float)> bolt = [&](float x1, float y1, float x2, float y2,
                                                                          float displacement, float line_width) {
        if (displacement < 4) {
            segments.push_back({x1, y1, x2, y2, line_width});
            return;
        }
        const float mid_x = (x1 + x2) * 0.5f + (uniform() - 0.5f) * displacement;
        const float mid_y = (y1 + y2) * 0.5f + (uniform() - 0.5f) * displacement;
        bolt(x1, y1, mid_x, mid_y, displacement * 0.5f, line_width);
        bolt(mid_x, mid_y, x2, y2, displacement * 0.5f, line_width);
        if (uniform() < 0.28f && displacement > 12) {
            const float direction = x2 >= x1 ? 1.0f : -1.0f;
            const float branch_x = mid_x + (uniform() * 0.8f + 0.2f) * 60 * direction;
            const float branch_y = mid_y + range(10, 45);
            bolt(mid_x, mid_y, branch_x, branch_y, displacement * 0.45f, std::max(1.0f, line_width * 0.6f));
        }
    };
    // Origin in the top 5-15% of the canvas, 20-80% across; 2-4 main
    // branches of 3-5 steps each, mostly sideways, never below half height.
    const float start_x = range(w * 0.2f, w * 0.8f), start_y = range(h * 0.05f, h * 0.15f);
    const int branches = int(std::floor(range(2, 5)));
    for (int b = 0; b < branches; ++b) {
        const float dir = b % 2 == 0 ? (uniform() < 0.8f ? 1.0f : -1.0f) : (uniform() < 0.8f ? -1.0f : 1.0f);
        float x = start_x, y = start_y;
        const int steps = int(std::floor(range(3, 6)));
        for (int s = 0; s < steps; ++s) {
            const float step_x = range(40, 85), step_y = range(10, 35);
            const float next_x = x + dir * step_x + range(-15, 15);
            const float next_y = std::min(h * 0.5f, y + step_y);
            bolt(x, y, next_x, next_y, range(40, 65), range(2.8f, 3.8f));
            x = next_x;
            y = next_y;
        }
    }
    if (segment_count) *segment_count = segments.size();

    // Stroke coverage (antialiased by distance to the segment; round ends
    // instead of the canvas's butt caps, an approximation).
    std::vector<float> core(std::size_t(canvas_width) * canvas_height, 0.0f);
    for (const auto& s : segments) {
        const float half = s.width / 2 + 1;
        const int x0 = std::max(0, int(std::floor(std::min(s.x1, s.x2) - half)));
        const int x1 = std::min(canvas_width - 1, int(std::ceil(std::max(s.x1, s.x2) + half)));
        const int y0 = std::max(0, int(std::floor(std::min(s.y1, s.y2) - half)));
        const int y1 = std::min(canvas_height - 1, int(std::ceil(std::max(s.y1, s.y2) + half)));
        const float dx = s.x2 - s.x1, dy = s.y2 - s.y1, length2 = std::max(dx * dx + dy * dy, 1e-6f);
        for (int y = y0; y <= y1; ++y) {
            for (int x = x0; x <= x1; ++x) {
                const float px = float(x) + 0.5f, py = float(y) + 0.5f;
                const float t = std::clamp(((px - s.x1) * dx + (py - s.y1) * dy) / length2, 0.0f, 1.0f);
                const float d = std::hypot(px - (s.x1 + t * dx), py - (s.y1 + t * dy));
                const float cover = std::clamp(s.width / 2 + 0.5f - d, 0.0f, 1.0f);
                auto& c = core[std::size_t(y) * canvas_width + std::size_t(x)];
                c = std::max(c, cover);
            }
        }
    }
    // shadowColor #80bfff, shadowBlur 18 (a Gaussian of sigma 9) under the
    // strokes. The canvas composites a shadow per stroke; one blur of all
    // the strokes is used here (推論: the same look, overlaps aside).
    std::vector<float> glow = core;
    box_blur(glow, canvas_width, canvas_height, 9);

    Image image{canvas_width, canvas_height, {}};
    image.pixels.resize(core.size());
    const float shadow[3]{128 / 255.0f, 191 / 255.0f, 1.0f};
    for (std::size_t i = 0; i < core.size(); ++i) {
        const float c = core[i], g = std::min(1.0f, glow[i]) * (1 - c);
        const auto byte = [](float v) { return std::uint8_t(std::clamp(int(std::lround(v * 255)), 0, 255)); };
        image.pixels[i] = {byte(c + g * shadow[0]), byte(c + g * shadow[1]), byte(c + g * shadow[2]), byte(c + g)};
    }
    return image;
}

RainLightning::~RainLightning() {
    if (texture_) glDeleteTextures(1, &texture_);
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
    if (program_) glDeleteProgram(program_);
}

std::size_t RainLightning::strike(std::mt19937& random) {
    std::size_t segments = 0;
    const auto image = rasterize(random, &segments);
    if (!texture_) glGenTextures(1, &texture_);
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, texture_);
    glPixelStorei(GL_UNPACK_ALIGNMENT, 4);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, image.width, image.height, 0, GL_RGBA, GL_UNSIGNED_BYTE, image.pixels.data());
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    return segments;
}

void RainLightning::ensure_program() {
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
        throw std::runtime_error(std::string("lightning shader link failed: ") + log);
    }
    program_ = program;
    u_texture_ = glGetUniformLocation(program_, "u_texture");
    u_alpha_ = glGetUniformLocation(program_, "u_alpha");
    glGenVertexArrays(1, &vao_);
    glBindVertexArray(vao_);
    glGenBuffers(1, &vbo_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    const float corners[]{-1, -1, 1, -1, -1, 1, -1, 1, 1, -1, 1, 1};
    glBufferData(GL_ARRAY_BUFFER, sizeof corners, corners, GL_STATIC_DRAW);
    glVertexAttribPointer(0, 2, GL_FLOAT, GL_FALSE, 2 * sizeof(float), nullptr);
    glEnableVertexAttribArray(0);
}

void RainLightning::draw(int width, int height, float alpha) {
    if (!texture_ || alpha <= 0 || width <= 0 || height <= 0) return;
    ensure_program();
    const bool had_depth = glIsEnabled(GL_DEPTH_TEST);
    glDisable(GL_DEPTH_TEST);
    glDepthMask(GL_FALSE);
    glEnable(GL_BLEND);
    // Added to the scene; the framebuffer's alpha kept.
    gl::glBlendFuncSeparate(GL_ONE, GL_ONE, GL_ZERO, GL_ONE);
    glUseProgram(program_);
    glBindVertexArray(vao_);
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, texture_);
    glUniform1i(u_texture_, 0);
    glUniform1f(u_alpha_, alpha);
    glDrawArrays(GL_TRIANGLES, 0, 6);
    glDepthMask(GL_TRUE);
    if (had_depth) glEnable(GL_DEPTH_TEST);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
}
