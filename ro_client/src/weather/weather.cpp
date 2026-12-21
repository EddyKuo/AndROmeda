#include "weather/weather.hpp"

#include "render/gl.hpp"

#include <algorithm>
#include <cmath>
#include <iostream>
#include <limits>
#include <numbers>
#include <sstream>
#include <stdexcept>

using namespace gl;

namespace {

constexpr float cell = 5; // world units in a cell
constexpr float pi = std::numbers::pi_v<float>;
constexpr double rag_tick_ms = 25; // the official client's weather tick (SnowWeather.js RAG_TICK_MS)
constexpr double fadeout_tail_ms = 1000 * rag_tick_ms;
constexpr double emit_stop_before_end_ms = 160 * rag_tick_ms;
// SpriteRenderer.js: sizes are sprite pixels, xSize 5 -> pixel / 175 * 5 cells.
constexpr float pixel = cell / 35;

// Effect sprites under data/sprite/이팩트/ (UTF-8 here, CP949 in the GRF).
const std::string sprite_dir = "data/sprite/\xec\x9d\xb4\xed\x8c\xa9\xed\x8a\xb8/";

// Weather quads are made in eye space on the CPU; puddles are world
// triangles. Texture times vertex colour.
const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec2 a_uv;
layout(location = 2) in vec4 a_color;
uniform mat4 u_projection, u_view;
uniform float u_bias;
out vec2 v_uv;
out vec4 v_color;
void main() {
    v_uv = a_uv;
    v_color = a_color;
    gl_Position = u_projection * u_view * vec4(a_position, 1.0);
    gl_Position.z -= u_bias;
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
        char log[2048];
        glGetShaderInfoLog(shader, sizeof log, nullptr, log);
        glDeleteShader(shader); // review client#35: do not leak the failed shader
        throw std::runtime_error(std::string("weather shader: ") + log);
    }
    return shader;
}

// Cells (x, map y, height up) -> world units.
Vec3 world_of(float x, float y, float z) { return {x * cell, z * cell, y * cell}; }

Vec3 eye_of(const Mat4& view, Vec3 world) {
    const auto e = transform(view, {world[0], world[1], world[2], 1});
    return {e[0], e[1], e[2]};
}

// A square of `half` world units each way, turned by `degrees` on screen
// (SpriteRenderer angle: rotateZ by -angle).
std::array<std::array<float, 2>, 4> square(float half_x, float half_y, float degrees = 0) {
    const float turn = -degrees * pi / 180, c = std::cos(turn), s = std::sin(turn);
    const std::array<std::array<float, 2>, 4> box{{{-half_x, half_y}, {half_x, half_y}, {-half_x, -half_y}, {half_x, -half_y}}};
    std::array<std::array<float, 2>, 4> out{};
    for (std::size_t i = 0; i < 4; ++i) out[i] = {box[i][0] * c - box[i][1] * s, box[i][0] * s + box[i][1] * c};
    return out;
}

// SakuraWeatherEffect.js updateSwayAngle (CEffectPrim::PrimSakura).
void sway(float& current, float& target, float r) {
    if (target > current) {
        current = std::min(current + 3, 359.0f);
        if (current > target) target = r * current;
    } else {
        current = std::max(current - 2, 0.0f);
        if (current <= target) target = 359 - r * current;
    }
}

// RainWeather.js LAYERS: weight, speed (cells a tick), width and length
// (pixels), alpha, brightness.
struct RainLayer {
    float weight, speed[2], width[2], length[2], alpha, brightness[2];
};
constexpr RainLayer rain_layers[3]{
    {0.55f, {0.35f, 0.55f}, {1.0f, 1.8f}, {22, 36}, 0.12f, {0.45f, 0.65f}},
    {0.30f, {0.55f, 0.85f}, {1.6f, 2.6f}, {36, 55}, 0.22f, {0.65f, 0.85f}},
    {0.15f, {0.85f, 1.25f}, {2.3f, 3.4f}, {55, 78}, 0.35f, {0.8f, 1.0f}},
};

// CloudWeatherEffect.js PROFILE_MAP.
struct CloudProfile {
    int effect, max_clouds;
    bool overlay;
    float speed, area, zindex;
    std::array<float, 4> color;
};
constexpr CloudProfile cloud_profiles[]{
    {229, 40, true, 0.05f, 35, -125, {1.0f, 1.0f, 1.0f, 0.18f}},   // EF_CLOUD
    {230, 60, false, 0.05f, 35, 40, {1.0f, 1.0f, 1.0f, 0.58f}},    // EF_CLOUD2
    {233, 40, true, 0.015f, 45, 1, {0.47f, 0.43f, 0.39f, 0.78f}},  // EF_CLOUD3
    {515, 80, false, 0.05f, 35, -125, {1.0f, 1.0f, 1.0f, 0.58f}},  // EF_CLOUD4
    {516, 80, false, 0.2f, 50, 40, {0.88f, 0.83f, 0.76f, 0.7f}},   // EF_CLOUD5
    {592, 80, false, 0.035f, 35, 40, {1.0f, 1.0f, 1.0f, 0.58f}},   // EF_CLOUD6
    {697, 80, false, 0.05f, 35, 40, {0.2f, 0.31f, 0.63f, 0.55f}},  // EF_CLOUD7
    {698, 80, false, 0.05f, 35, 40, {1.0f, 0.55f, 0.2f, 0.62f}},   // EF_CLOUD8
};
const CloudProfile& cloud_profile(int effect) {
    for (const auto& profile : cloud_profiles) {
        if (profile.effect == effect) return profile;
    }
    return cloud_profiles[0];
}

// Generated textures (RainWeather.js ensure*Frame, PokJukWeatherEffect.js
// createInternalTexture).
ro::TextureImage drop_image() {
    ro::TextureImage image{1, 16, {}};
    for (int i = 0; i < 16; ++i) {
        const float t = float(i) / 15;
        float a = std::min(1.0f, t / 0.7f);
        if (t > 0.7f) a *= 1 - (t - 0.7f) / 0.3f * 0.35f;
        image.pixels.push_back({255, 255, 255, std::uint8_t(std::clamp(int(a * 255), 0, 255))});
    }
    return image;
}

ro::TextureImage splash_image() {
    ro::TextureImage image{16, 16, {}};
    const float c = 7.5f;
    for (int y = 0; y < 16; ++y) {
        for (int x = 0; x < 16; ++x) {
            const float r = std::hypot(float(x) - c, float(y) - c) / c;
            float a = 0;
            if (r <= 1) {
                a = std::exp(-r * r * 2.8f);
                const float ring = std::exp(-std::pow((r - 0.65f) / 0.12f, 2.0f));
                a = std::max(a, ring * 0.9f);
            }
            image.pixels.push_back({255, 255, 255, std::uint8_t(std::clamp(int(a * 255), 0, 255))});
        }
    }
    return image;
}

ro::TextureImage puddle_image() {
    ro::TextureImage image{64, 64, {}};
    const float c = 31.5f, max_r = c * 0.85f;
    for (int y = 0; y < 64; ++y) {
        for (int x = 0; x < 64; ++x) {
            const float dx = float(x) - c, dy = float(y) - c;
            const float angle = std::atan2(dy, dx);
            const float deform = 1.0f + 0.15f * std::sin(angle * 5) + 0.08f * std::sin(angle * 3 + 1.5f) +
                                 0.05f * std::cos(angle * 11);
            const float r = std::hypot(dx, dy) / (max_r * deform);
            const float a = r <= 1 ? std::pow(1 - r, 0.7f) : 0;
            image.pixels.push_back({18, 32, 55, std::uint8_t(std::clamp(int(a * 255), 0, 255))});
        }
    }
    return image;
}

// A 6x6 radial gradient (canvas createRadialGradient: radius 2, stops 0 -> 1,
// 0.7 -> 0.8, 1 -> 0), sampled at pixel centres.
ro::TextureImage spark_image() {
    ro::TextureImage image{6, 6, {}};
    for (int y = 0; y < 6; ++y) {
        for (int x = 0; x < 6; ++x) {
            const float t = std::hypot(float(x) + 0.5f - 3, float(y) + 0.5f - 3) / 2;
            const float a = t <= 0.7f ? 1 - t / 0.7f * 0.2f : t <= 1 ? 0.8f * (1 - (t - 0.7f) / 0.3f) : 0;
            image.pixels.push_back({255, 255, 255, std::uint8_t(std::clamp(int(a * 255), 0, 255))});
        }
    }
    return image;
}

} // namespace

Weather::~Weather() {
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
    if (program_) glDeleteProgram(program_);
}

bool Weather::start(std::string_view kind, int effect, double now) {
    if (!enabled_ && kind != "Dust" && kind != "Sunbeams") { // weather-switch
        hold(kind, effect);
        return false;
    }
    // *.startOrRestart: keep a running weather (bring back one fading out).
    if (kind == "Snow") {
        if (snow_) {
            if (snow_->end_ms > 0) snow_->end_ms = -1, snow_->last_emit_ms = now;
            return false;
        }
        snow_ = Snow{now, -1, now, {}};
        return true;
    }
    if (kind == "Rain") {
        if (rain_) {
            if (rain_->end_ms > 0) rain_->end_ms = -1, rain_->last_emit_ms = now;
            return false;
        }
        rain_ = Rain{};
        rain_->last_emit_ms = now;
        sounds_.push_back({Sound::Kind::rain_on, {}, 0}); // the constructor's initRainSound
        rain_->next_flash_ms = now + 6000 + random() * (25000 - 6000);
        return true;
    }
    if (kind == "Sakura") {
        const bool maple = effect == 333; // EF_MAPLE
        if (sakura_ && sakura_->maple == maple) {
            if (sakura_->end_ms > 0) sakura_->end_ms = -1, sakura_->last_emit_ms = now;
            return false;
        }
        sakura_ = Sakura{maple, -1, now, {}};
        return true;
    }
    if (kind == "PokJuk") {
        if (pokjuk_) return false;
        pokjuk_ = PokJuk{};
        return true;
    }
    if (kind == "Dust" || kind == "Sunbeams") { // hd2d phase 2 (ambient.hpp)
        bool& on = kind == "Dust" ? dust_command_ : beams_command_;
        const bool was = on;
        on = true;
        return !was;
    }
    if (kind == "Cloud") {
        if (clouds_) {
            if (clouds_->end_ms > 0) clouds_->end_ms = -1;
            return false;
        }
        clouds_ = Clouds{cloud_profile(effect).effect, -1, {}, false};
        return true;
    }
    return false;
}

void Weather::stop(double now) {
    if (snow_ && snow_->end_ms < 0) snow_->end_ms = now + fadeout_tail_ms;
    if (rain_ && rain_->end_ms < 0) rain_->end_ms = now + fadeout_tail_ms;
    if (sakura_ && sakura_->end_ms < 0) sakura_->end_ms = now + fadeout_tail_ms;
    if (clouds_ && clouds_->end_ms < 0) clouds_->end_ms = now + 2000; // CloudWeatherEffect.js FADEOUT_TAIL_MS
    pokjuk_.reset();                                                   // PokJukWeatherEffect.stop
    dust_command_ = beams_command_ = false; // hd2d phase 2: they fade out (options keep theirs)
}

bool Weather::running(std::string_view kind) const {
    if (kind == "Snow") return snow_ && snow_->end_ms < 0;
    return kind == "Rain" && rain_ && rain_->end_ms < 0;
}

void Weather::end(std::string_view kind, double now) {
    if (!running(kind)) return;
    (kind == "Snow" ? snow_->end_ms : rain_->end_ms) = now + fadeout_tail_ms;
}

void Weather::hold(std::string_view kind, int effect) {
    // One per kind; Sakura keeps the latest look (EF_SAKURA or EF_MAPLE).
    std::erase_if(held_, [&](const auto& h) { return h.first == kind; });
    held_.emplace_back(std::string(kind), effect);
}

void Weather::set_enabled(bool on, double now) {
    if (on == enabled_) return;
    if (!on) {
        // Keep what runs now, so turning it on again brings it back.
        if (snow_ && snow_->end_ms < 0) hold("Snow", 162);                    // EF_SNOW
        if (rain_ && rain_->end_ms < 0) hold("Rain", 161);                    // EF_RAIN
        if (sakura_ && sakura_->end_ms < 0) hold("Sakura", sakura_->maple ? 333 : 163); // EF_MAPLE, EF_SAKURA
        if (pokjuk_) hold("PokJuk", 297);                                     // EF_POKJUK
        if (clouds_ && clouds_->end_ms < 0) hold("Cloud", clouds_->effect);
        // Gone at once, as on a map change (enter_map): stop()'s fade out
        // (fadeout_tail_ms, 25 s for the snow) is too slow for a switch.
        // The /weather dust and sunbeams stay (not weather here).
        snow_.reset();
        end_rain();
        sakura_.reset();
        pokjuk_.reset();
        clouds_.reset();
        overlay_ = {};
        enabled_ = false;
        return;
    }
    enabled_ = true;
    for (const auto& [kind, effect] : std::exchange(held_, {})) start(kind, effect, now);
}

void Weather::enter_map(const std::string& name, double now) {
    if (name == map_) return;
    map_ = name;
    held_.clear(); // weather-switch: the old map's weather
    snow_.reset();
    end_rain();
    sakura_.reset();
    pokjuk_.reset();
    clouds_.reset();
    overlay_ = {};
    dust_command_ = beams_command_ = false; // hd2d phase 2
    dust_ = {}, beams_ = {}, dust_level_ = beams_level_ = 0;
    // WeatherEffect.js Weather.effects (the commented-out payon rain left out).
    if (name == "xmas") start("Snow", 162, now);
    else if (name == "comodo") start("PokJuk", 297, now);
    else if (name == "einbroch") start("Cloud", 233, now);
}

void Weather::end_rain() {
    // free(): the AudioContext closed, RainLightning.setLightning(null, 0).
    if (rain_) sounds_.push_back({Sound::Kind::rain_off, {}, 0});
    rain_.reset();
    lightning_alpha_ = 0;
}

bool Weather::active() const { return snow_ || rain_ || sakura_ || pokjuk_ || clouds_ || ambient_on(); }

std::string Weather::describe() const {
    std::ostringstream out;
    if (snow_) out << " snow " << snow_->flakes.size();
    if (rain_) {
        out << " rain " << rain_->drops.size() << "/" << rain_->splashes.size() << "/" << rain_->puddles.size();
        out << " strikes " << strikes_;
        if (lightning_alpha_ > 0) out << " flash " << lightning_alpha_ << " (" << lightning_segments_ << " segments)";
    }
    if (sakura_) out << (sakura_->maple ? " maple " : " sakura ") << sakura_->leaves.size();
    if (pokjuk_) {
        out << " fireworks";
        for (const auto& f : pokjuk_->fireworks) {
            out << (f.process <= 0 ? " wait" : f.state == 0 ? " rise" : " burst") << "(" << f.sparks.size() << ")";
        }
    }
    if (clouds_) out << " clouds " << clouds_->effect << " " << clouds_->clouds.size();
    if (dust_level_ > 0) out << " dust " << dust_.motes().size() << " level " << dust_level_;
    if (beams_level_ > 0) out << " sunbeams " << beams_.beams().size() << " level " << beams_level_;
    return out.str();
}

void Weather::ensure_program() {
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
        throw std::runtime_error(std::string("weather shader link failed: ") + log);
    }
    program_ = program;
    u_projection_ = glGetUniformLocation(program_, "u_projection");
    u_view_ = glGetUniformLocation(program_, "u_view");
    u_bias_ = glGetUniformLocation(program_, "u_bias");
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
}

std::string Weather::ensure_texture(const Frame& frame, const std::string& key, const ro::TextureImage& image) {
    if (!frame.renderer.has_texture(key)) frame.renderer.add_texture(key, image);
    return key;
}

Weather::Art* Weather::art(const std::string& path) {
    auto found = art_.find(path);
    if (found == art_.end()) {
        std::unique_ptr<Art> loaded;
        const auto spr = files_.read(path + ".spr");
        const auto act = files_.read(path + ".act");
        if (spr && act) {
            try {
                loaded = std::make_unique<Art>(Art{ro::read_spr(*spr), ro::read_act(*act), {}});
            } catch (const std::exception& error) {
                std::cerr << "weather " << path << ": " << error.what() << '\n';
            }
        } else {
            std::cerr << "weather " << path << ".spr not found\n";
        }
        found = art_.emplace(path, std::move(loaded)).first;
    }
    return found->second.get();
}

const ro::RasterImage* Weather::frame_image(Art& art, std::size_t frame) {
    if (art.animation.actions.empty() || frame >= art.animation.actions[0].frames.size()) return nullptr;
    auto image = art.frames.find(frame);
    if (image == art.frames.end()) {
        std::vector<ro::DrawCommand> commands;
        for (const auto& layer : art.animation.actions[0].frames[frame].layers) commands.push_back({0, layer, 0, 0});
        const auto* sprite = &art.sprite;
        image = art.frames.emplace(frame, ro::rasterize(commands, [&](std::uint32_t) -> const ro::Sprite* { return sprite; }))
                    .first;
    }
    return &image->second;
}

void Weather::push_sprite(Batch& batch, const Frame& frame, const std::string& path, double age_ms, Vec3 world, float scale,
                          float alpha) {
    // SnowWeather.js / SakuraWeatherEffect.js render: action 0, one frame per
    // action delay, each layer scaled by the particle size.
    auto* sprite = art(path);
    if (!sprite || sprite->animation.actions.empty() || sprite->animation.actions[0].frames.empty()) return;
    const auto& action = sprite->animation.actions[0];
    const double delay = std::max(1.0, double(action.interval) * 24.0);
    const std::size_t index = std::size_t(age_ms / delay) % action.frames.size();
    const auto* image = frame_image(*sprite, index);
    if (!image || !image->image.width) return;
    const auto key = "weather:" + path + "#" + std::to_string(index);
    if (batch.texture.empty()) batch.texture = ensure_texture(frame, key, image->image);
    const float k = pixel * scale;
    const float left = -float(image->origin_x) * k, right = float(int(image->image.width) - image->origin_x) * k;
    const float top = float(image->origin_y) * k, bottom = -float(int(image->image.height) - image->origin_y) * k;
    batch.quads.push_back({eye_of(frame.view, world), {{{left, top}, {right, top}, {left, bottom}, {right, bottom}}},
                           {1, 1, 1, alpha}});
}

void Weather::submit(const Frame& frame, const Batch& batch) {
    if (batch.texture.empty() || (batch.quads.empty() && batch.world.empty())) return;
    if (missing_.contains(batch.texture)) return;
    const auto before = frame.renderer.stats().missing_textures;
    const GLuint texture = frame.renderer.texture(batch.texture);
    if (frame.renderer.stats().missing_textures != before) {
        missing_.insert(batch.texture);
        std::cerr << "weather: no texture " << batch.texture << '\n';
        return;
    }
    std::vector<float> vertices;
    const auto put = [&](Vec3 p, float u, float v, const std::array<float, 4>& c) {
        vertices.insert(vertices.end(), {p[0], p[1], p[2], u, v, c[0], c[1], c[2], c[3]});
    };
    for (const auto& quad : batch.quads) {
        const auto at = [&](std::size_t i) { return Vec3{quad.eye[0] + quad.xy[i][0], quad.eye[1] + quad.xy[i][1], quad.eye[2]}; };
        put(at(0), 0, 0, quad.color);
        put(at(1), 1, 0, quad.color);
        put(at(2), 0, 1, quad.color);
        put(at(1), 1, 0, quad.color);
        put(at(3), 1, 1, quad.color);
        put(at(2), 0, 1, quad.color);
    }
    const std::size_t eye_vertices = vertices.size() / 9;
    for (const auto& corner : batch.world) put({corner[0], corner[1], corner[2]}, corner[3], corner[4], batch.world_color);
    ensure_program();
    glUseProgram(program_);
    glBindVertexArray(vao_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(), GL_DYNAMIC_DRAW);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, frame.projection.data());
    glUniform1f(u_bias_, batch.bias);
    glUniform1i(u_texture_, 0);
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, texture);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    glEnable(GL_BLEND);
    gl::glBlendFuncSeparate(GL_SRC_ALPHA, batch.additive ? GL_ONE : GL_ONE_MINUS_SRC_ALPHA, GL_ZERO, GL_ONE);
    const bool had_depth = glIsEnabled(GL_DEPTH_TEST);
    if (batch.depth_test) glEnable(GL_DEPTH_TEST);
    else glDisable(GL_DEPTH_TEST);
    glDepthMask(GL_FALSE);
    const auto id = identity();
    if (eye_vertices) {
        glUniformMatrix4fv(u_view_, 1, GL_FALSE, id.data());
        glDrawArrays(GL_TRIANGLES, 0, GLsizei(eye_vertices));
    }
    if (vertices.size() / 9 > eye_vertices) {
        glUniformMatrix4fv(u_view_, 1, GL_FALSE, frame.view.data());
        glDrawArrays(GL_TRIANGLES, GLint(eye_vertices), GLsizei(vertices.size() / 9 - eye_vertices));
    }
    glDepthMask(GL_TRUE);
    if (had_depth) glEnable(GL_DEPTH_TEST);
    else glDisable(GL_DEPTH_TEST);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    drawn_ += batch.quads.size();
}

void Weather::rain_puddle(Rain& rain, float x, float y, float z, double now) {
    // RainWeather.js updatePuddle (sizes in pixels, positions in cells).
    constexpr float max_size = 1000, growth = 1.5f;
    Puddle* best = nullptr;
    float best_distance = std::numeric_limits<float>::infinity();
    for (auto& p : rain.puddles) {
        const float dx = p.x - x, dy = p.y - y, d = dx * dx + dy * dy;
        const float impact = std::max(1.5f, p.size / 35 * 0.8f);
        if (d < impact * impact && d < best_distance) best_distance = d, best = &p;
    }
    if (best) {
        best->size = std::min(max_size, best->size + growth);
        best->alpha = std::min(0.45f, best->alpha + 0.02f);
        const double life = std::max(0.0, (best->next_dry_ms ? best->next_dry_ms : now) - now);
        best->next_dry_ms = now + std::min(10000.0, life + 1500);
        return;
    }
    if (random() >= 0.8f) return; // PUDDLE_SEED_CHANCE
    for (auto& p : rain.puddles) {
        const float dx = p.x - x, dy = p.y - y;
        if (dx * dx + dy * dy < max_size / 4) {
            p.size = std::min(max_size, p.size + growth * 0.5f);
            return;
        }
    }
    if (rain.puddles.size() >= 20) {
        const auto worst = std::min_element(rain.puddles.begin(), rain.puddles.end(), [](const Puddle& a, const Puddle& b) {
            return a.size * a.alpha < b.size * b.alpha;
        });
        rain.puddles.erase(worst);
    }
    rain.puddles.push_back({x, y, z, 20, 0.12f, random() * 2 * pi, now + 3500, -1});
}

void Weather::draw_ground(const Frame& frame) {
    // RainWeather.js renderPuddles: evaporate, then the puddle shader
    // (rain_puddles.hpp), depth tested.
    if (!rain_ || rain_->puddles.empty()) return;
    const double now = frame.now_ms;
    const auto key = ensure_texture(frame, "weather:puddle", puddle_image());
    std::vector<RainPuddles::Puddle> shown;
    for (auto it = rain_->puddles.begin(); it != rain_->puddles.end();) {
        auto& p = *it;
        if (now > p.next_dry_ms) {
            const double dt = p.last_ms < 0 ? 0 : now - p.last_ms;
            const float fade = float(0.00004 / (1.0 + p.size * 0.003) * dt);
            p.alpha -= fade;
            p.size -= fade * 8500;
        }
        p.last_ms = now;
        if (p.size <= 0.1f || p.alpha <= 0.0001f) {
            it = rain_->puddles.erase(it);
            continue;
        }
        // uWorldPosition (x, y, z + 0.01): the cells here already hold the
        // JS +0.5 (they come from the hero's world position).
        shown.push_back({{p.x * cell, p.z * cell + 0.05f, p.y * cell}, p.size, p.angle, p.alpha, {p.x, -(p.z + 0.01f), p.y}});
        ++it;
    }
    // uCameraPos is Camera.position: the followed unit's cell, x and y
    // negated, and its height (Camera.js update) -- not the eye.
    const Vec3 camera{-(frame.hero[0] / cell - 0.5f), -(frame.hero[2] / cell - 0.5f), frame.hero[1] / cell};
    puddles_.draw(frame.projection, frame.view, frame.renderer.texture(key), frame.fog, camera, float(now * 0.001), shown);
}

Weather::Firework Weather::new_firework(Vec3 hero) {
    // PokJukWeatherEffect.js createFirework (cells).
    Firework f;
    f.process = -(600 + int(random() * 400));
    f.pos = {hero[0] / cell + (random() * 20 - 10), hero[2] / cell + (random() * 20 - 10), hero[1] / cell};
    f.start_alt = f.pos[2];
    f.color = int(random() * 5);
    f.arc_direction = random() > 0.5f ? 1.0f : -1.0f;
    f.arc_amplitude = 3 + random() * 2;
    return f;
}

void Weather::spark_wave(Firework& f, bool gunpowder, int color) {
    const float phi = random() * 2 * pi, theta = random() * pi;
    const float speed = gunpowder ? 0.02f + random() * 0.04f : 0.08f + random() * 0.07f;
    Spark spark;
    spark.pos = {f.pos[0], f.pos[1], f.pos[2] + (gunpowder ? 0.5f : 0.0f)};
    spark.vel = {std::sin(theta) * std::cos(phi) * speed, std::sin(theta) * std::sin(phi) * speed, std::cos(theta) * speed};
    spark.color = gunpowder ? -1 : color;
    spark.fade = gunpowder ? 6.0f : 3.0f;
    f.sparks.push_back(spark);
}

void Weather::cloud_init(Cloud& cloud, const Clouds& clouds, Vec3 hero, double now) {
    // CloudWeatherEffect.js cloudInit (cells; height -10, under the ground).
    const auto& profile = cloud_profile(clouds.effect);
    const auto offset = [&] { return float(int(random() * profile.area)) * (random() > 0.5f ? 1.0f : -1.0f); };
    cloud.pos = {hero[0] / cell + offset(), hero[2] / cell + offset(), -10};
    cloud.dir = {(random() * 2 - 1) * profile.speed, (random() * 2 - 1) * profile.speed, (random() * 0.1f - 0.05f) * profile.speed};
    cloud.born_ms = cloud.death_ms ? cloud.death_ms + 2000 : now;
    cloud.death_ms = cloud.born_ms + 6000;
    cloud.last_ms = cloud.born_ms;
}

void Weather::draw(const Frame& frame) {
    const double now = frame.now_ms;
    drawn_ = 0;
    draw_ambient(frame); // hd2d phase 2 (ambient_draw.cpp)
    const Vec3 hero = frame.hero;
    const auto ground = [&](float x, float y) { return frame.ground(x * cell, y * cell) / cell; };

    // SnowWeather.js: 2 flakes a 25 ms tick within 60 cells, 18-22 cells up,
    // falling 0.1 cells a tick for 320 ticks; no depth test.
    if (snow_) {
        auto& snow = *snow_;
        const double remaining = snow.end_ms > 0 ? snow.end_ms - now : std::numeric_limits<double>::infinity();
        if (remaining <= 0) {
            snow_.reset();
        } else {
            constexpr double life = 320 * rag_tick_ms, fade_in = 10 * rag_tick_ms, fade_out = life * 4 / 5;
            if (remaining > emit_stop_before_end_ms) {
                const auto ticks = std::int64_t((now - snow.last_emit_ms) / rag_tick_ms);
                for (std::int64_t i = 0; i < ticks && snow.end_ms < 0; ++i) {
                    const double at = snow.last_emit_ms + double(i) * rag_tick_ms;
                    if (now - at >= life) continue;
                    for (int n = 0; n < 2; ++n) {
                        const float theta = random() * 2 * pi, radius = random() * 60;
                        Flake flake;
                        flake.spawn_ms = flake.last_ms = at;
                        flake.x = hero[0] / cell + std::cos(theta) * radius;
                        flake.y = hero[2] / cell + std::sin(theta) * radius;
                        flake.z = ground(flake.x, flake.y) + 18 + random() * 4;
                        flake.size = 0.5f + random() * 0.3f;
                        snow.flakes.push_back(flake);
                    }
                }
                snow.last_emit_ms += double(ticks) * rag_tick_ms;
            }
            std::map<std::string, Batch> batches;
            std::erase_if(snow.flakes, [&](const Flake& f) { return now - f.spawn_ms >= life; });
            for (auto& flake : snow.flakes) {
                const double age = now - flake.spawn_ms;
                flake.z -= float(0.1 / rag_tick_ms * (now - flake.last_ms));
                flake.last_ms = now;
                float alpha = 1;
                if (age < fade_in) alpha = float(age / fade_in);
                else if (age > fade_out) alpha = std::max(0.0f, float(1 - (age - fade_out) / (life - fade_out)));
                Batch one;
                push_sprite(one, frame, sprite_dir + "ef_snow", age, world_of(flake.x, flake.y, flake.z), flake.size, alpha);
                if (one.quads.empty()) continue;
                auto& batch = batches[one.texture];
                batch.texture = one.texture;
                batch.quads.push_back(one.quads.front());
            }
            for (const auto& [key, batch] : batches) submit(frame, batch);
        }
    }

    // RainWeather.js: 10 drops a tick in three layers, blown by a slow
    // wind; splashes and puddles where they land; a blue screen overlay and
    // lightning flashes (RainOverlay.js).
    overlay_ = {};
    if (rain_) {
        auto& rain = *rain_;
        // computeGlobalWind: x along the screen's right, y into the screen.
        const double t = now * 0.0001;
        const double gust = std::sin(t * 1.4) * std::cos(t * 0.7) + std::sin(t * 2.8) * 0.3;
        const double strength = 0.14 + 0.06 * (std::sin(t * 0.4) * 0.5 + gust * 0.7);
        const double angle = (std::sin(t * 0.25) * 0.6 + std::sin(t * 0.9) * 0.4) * 0.55;
        const float cam_x = float(std::cos(angle) * std::max(0.01, strength));
        const float cam_y = float(std::sin(angle) * std::max(0.01, strength) * 0.35);
        Vec3 right{frame.view[0], 0, frame.view[8]}, ahead{-frame.view[2], 0, -frame.view[10]};
        right = normalize(right);
        ahead = normalize(ahead);
        const float wind_x = cam_x * right[0] + cam_y * ahead[0], wind_y = cam_x * right[2] + cam_y * ahead[2]; // cells a tick
        rain.wind = {wind_x / float(rag_tick_ms), wind_y / float(rag_tick_ms)};

        if (!rain.flashing && now >= rain.next_flash_ms) {
            rain.flashing = true;
            rain.flash_start_ms = now;
            rain.flashes = random() > 0.6f ? 2 : 1;
            rain.next_flash_ms = now + 6000 + random() * (25000 - 6000);
            // The thunder, delayed by the strike's distance (15..55 cells),
            // and a new bolt shape (ensureLightningTexture(gl, true)).
            sounds_.push_back({Sound::Kind::thunder, {}, 15 + random() * 40});
            lightning_segments_ = lightning_.strike(random_);
            ++strikes_;
        }
        std::array<float, 4> color{0.35f, 0.37f, 0.9f, 0.15f};
        if (rain.flashing) {
            constexpr double in = 40, out = 350;
            const double elapsed = now - rain.flash_start_ms;
            double flash = 0;
            const auto single = [&](double e) {
                if (e < in) flash = e / in * 0.6;
                else if (e < in + out) flash = std::max(double(color[3]), 0.6 * (1 - (e - in) / out));
                else rain.flashing = false;
            };
            if (rain.flashes == 2) {
                if (elapsed < 80) flash = std::max(double(color[3]), 0.45 * (1 - elapsed / 80));
                else if (elapsed < 160) flash = color[3];
                else single(elapsed - 160);
            } else {
                single(elapsed);
            }
            if (rain.flashing) color = {1, 1, 1, float(flash)};
            lightning_alpha_ = rain.flashing ? float(flash) : 0; // RainLightning.setLightning
        }
        if (rain.end_ms > 0 && !rain.flashing) color[3] *= float(std::clamp((rain.end_ms - now) / fadeout_tail_ms, 0.0, 1.0));
        overlay_ = color;

        const double remaining = rain.end_ms > 0 ? rain.end_ms - now : std::numeric_limits<double>::infinity();
        if (remaining <= 0) {
            end_rain();
            overlay_ = {};
        } else {
            if (remaining > emit_stop_before_end_ms) {
                const auto ticks = std::int64_t((now - rain.last_emit_ms) / rag_tick_ms);
                const std::int64_t first = std::max<std::int64_t>(0, ticks - 80); // older drops would have landed
                for (std::int64_t i = first; i < ticks && rain.end_ms < 0; ++i) {
                    const double at = rain.last_emit_ms + double(i) * rag_tick_ms;
                    for (int e = 0; e < 10; ++e) {
                        float pick = random(), sum = 0;
                        std::size_t li = 2;
                        for (std::size_t l = 0; l < 3; ++l) {
                            sum += rain_layers[l].weight;
                            if (pick <= sum) {
                                li = l;
                                break;
                            }
                        }
                        const auto& layer = rain_layers[li];
                        const auto range = [&](const float (&r)[2]) { return r[0] + random() * (r[1] - r[0]); };
                        const float theta = random() * 2 * pi, radius = random() * 70;
                        const float speed = range(layer.speed), height = 22 + random() * 20;
                        const float drift = height / speed;
                        Drop drop;
                        drop.spawn_ms = drop.last_ms = at;
                        drop.x = hero[0] / cell + std::cos(theta) * radius - wind_x * drift;
                        drop.y = hero[2] / cell + std::sin(theta) * radius - wind_y * drift;
                        drop.ground = ground(drop.x, drop.y);
                        drop.z = drop.spawn_z = drop.ground + height;
                        drop.speed = speed / float(rag_tick_ms);
                        drop.tilt = random() * 4 - 2;
                        drop.width = range(layer.width);
                        drop.length = range(layer.length);
                        drop.alpha = layer.alpha;
                        drop.brightness = range(layer.brightness);
                        drop.flicker = random() * 100;
                        rain.drops.push_back(drop);
                    }
                    if (rain.drops.size() > 1100) rain.drops.erase(rain.drops.begin(), rain.drops.end() - 1100);
                }
                rain.last_emit_ms += double(ticks) * rag_tick_ms;
            }
            Batch drops{ensure_texture(frame, "weather:drop", drop_image())};
            Batch splashes{ensure_texture(frame, "weather:splash", splash_image())};
            std::vector<Drop> kept;
            kept.reserve(rain.drops.size());
            for (auto drop : rain.drops) {
                if (drop.z <= drop.ground + 0.05f) {
                    if (random() < drop.alpha * 0.6f) {
                        rain.splashes.push_back({now, drop.x, drop.y, drop.ground + 0.02f, 10 + random() * 8});
                        if (rain.splashes.size() > 300) rain.splashes.erase(rain.splashes.begin(), rain.splashes.end() - 300);
                        if (random() < 0.25f) sounds_.push_back({Sound::Kind::drop, {}, 0}); // triggerRainDropSound
                    }
                    rain_puddle(rain, drop.x, drop.y, drop.ground, now);
                    continue;
                }
                const double dt = now - drop.last_ms;
                drop.last_ms = now;
                drop.z -= float(drop.speed * dt);
                drop.x += float(rain.wind[0] * dt);
                drop.y += float(rain.wind[1] * dt);
                const float span = drop.spawn_z - drop.ground;
                const float progress = std::clamp(span > 0.0001f ? (drop.spawn_z - drop.z) / span : 0.0f, 0.0f, 1.0f);
                float alpha = drop.alpha;
                if (progress < 0.08f) alpha *= progress / 0.08f;
                else if (progress > 0.85f) alpha *= (1 - progress) / 0.15f;
                alpha *= 0.9f + 0.1f * float(std::sin((now + drop.flicker) * 0.015));
                // computeDropTilt: the streak along its screen motion, plus jitter.
                const Vec3 velocity{rain.wind[0] * cell, -drop.speed * cell, rain.wind[1] * cell};
                const float vx = frame.view[0] * velocity[0] + frame.view[4] * velocity[1] + frame.view[8] * velocity[2];
                const float vy = frame.view[1] * velocity[0] + frame.view[5] * velocity[1] + frame.view[9] * velocity[2];
                const float tilt = -std::atan2(vx, -vy) * 180 / pi + drop.tilt;
                Quad quad;
                quad.eye = eye_of(frame.view, world_of(drop.x, drop.y, drop.z));
                quad.xy = square(drop.width * pixel / 2, drop.length * pixel / 2, tilt);
                quad.color = {0.6f * drop.brightness, 0.72f * drop.brightness, drop.brightness, alpha};
                drops.quads.push_back(quad);
                kept.push_back(drop);
            }
            rain.drops = std::move(kept);
            std::erase_if(rain.splashes, [&](const Splash& s) { return now - s.start_ms >= 220; });
            for (const auto& s : rain.splashes) {
                // SPLASH_LIFE_MS 220, grows 0.6 -> 1.4 of its size; the JS angle
                // is drop.angle * 0.2 (undefined, so no turn).
                const float sp = float((now - s.start_ms) / 220);
                const float size = s.size * (0.6f + sp * 0.8f);
                Quad quad;
                quad.eye = eye_of(frame.view, world_of(s.x, s.y, s.z));
                quad.xy = square(size * pixel / 2, size * pixel / 2);
                quad.color = {0.75f, 0.8f, 0.9f, 0.8f * (1 - sp)};
                splashes.quads.push_back(quad);
            }
            submit(frame, drops);
            submit(frame, splashes);
        }
    }

    // SakuraWeatherEffect.js: a leaf every 150 ms within 70 cells, 32-42
    // cells up, swaying as it falls; sakura01 or 단풍 (maple).
    if (sakura_) {
        auto& sakura = *sakura_;
        const double remaining = sakura.end_ms > 0 ? sakura.end_ms - now : std::numeric_limits<double>::infinity();
        if (remaining <= 0) {
            sakura_.reset();
        } else {
            constexpr double life = 600 * rag_tick_ms, fade_in = 20 * rag_tick_ms, fade_out = life * 4 / 5;
            if (remaining > emit_stop_before_end_ms && now - sakura.last_emit_ms >= 150) {
                if (sakura.end_ms < 0) {
                    const float theta = random() * 2 * pi, radius = random() * 70;
                    Leaf leaf;
                    leaf.spawn_ms = leaf.last_ms = now;
                    leaf.x = hero[0] / cell + std::cos(theta) * radius;
                    leaf.y = hero[2] / cell + std::sin(theta) * radius;
                    leaf.z = ground(leaf.x, leaf.y) + 32 + random() * 10;
                    leaf.size = 0.5f + random() * 0.3f;
                    const float base = sakura.maple ? (2 + random() * 4) * 0.03f : (2 + random() * 2) * 0.1f;
                    leaf.speed = base * 0.5f;
                    leaf.sway_x = sakura.maple ? 0.12f : 0.24f;
                    leaf.sway_y = sakura.maple ? 0.15f : 0.3f;
                    leaf.ang_x = random() * 360;
                    leaf.target_x = random() * 360;
                    leaf.ang_y = random() * 360;
                    leaf.target_y = random() * 360;
                    sakura.leaves.push_back(leaf);
                }
                sakura.last_emit_ms = now;
            }
            const std::string path = sprite_dir + (sakura.maple ? "\xeb\x8b\xa8\xed\x92\x8d" : "sakura01");
            std::map<std::string, Batch> batches;
            std::erase_if(sakura.leaves, [&](const Leaf& l) { return now - l.spawn_ms >= life; });
            for (auto& leaf : sakura.leaves) {
                const double age = now - leaf.spawn_ms;
                sway(leaf.ang_x, leaf.target_x, random());
                sway(leaf.ang_y, leaf.target_y, random());
                const float dt = float(now - leaf.last_ms);
                leaf.z -= leaf.speed * (dt / float(rag_tick_ms));
                const float scale = dt / float(rag_tick_ms);
                leaf.x += leaf.sway_x * std::sin(leaf.ang_x * pi / 180) * 0.1f * scale;
                leaf.y += leaf.sway_y * std::sin(leaf.ang_y * pi / 180) * 0.1f * scale;
                leaf.last_ms = now;
                // Sakura is capped at 0.5 alpha only while fading (as in the JS).
                const float cap = sakura.maple ? 1.0f : 0.5f;
                float alpha = 1;
                if (age < fade_in) alpha = float(age / fade_in) * cap;
                else if (age > fade_out) alpha = std::max(0.0f, float(1 - (age - fade_out) / (life - fade_out)) * cap);
                Batch one;
                push_sprite(one, frame, path, age, world_of(leaf.x, leaf.y, leaf.z), leaf.size, alpha);
                if (one.quads.empty()) continue;
                auto& batch = batches[one.texture];
                batch.texture = one.texture;
                batch.quads.push_back(one.quads.front());
            }
            for (const auto& [key, batch] : batches) submit(frame, batch);
        }
    }

    // PokJukWeatherEffect.js: 1-3 fireworks near the hero, stepped every
    // 16 ms; each rises 0.04 cells a step, bursts above 8 cells into waves of
    // sparks for a second, then starts over. Additive, no depth test.
    if (pokjuk_) {
        auto& pokjuk = *pokjuk_;
        if (pokjuk.last_ms < 0) {
            const int count = int(random() * 3) + 1;
            for (int i = 0; i < count; ++i) {
                auto f = new_firework(hero);
                f.process -= i * 100;
                pokjuk.fireworks.push_back(f);
            }
            pokjuk.last_ms = now;
        }
        const double dt = std::min(now - pokjuk.last_ms, 250.0);
        pokjuk.last_ms = now;
        pokjuk.accum_ms += dt;
        while (pokjuk.accum_ms >= 16) {
            pokjuk.accum_ms -= 16;
            for (auto& f : pokjuk.fireworks) {
                ++f.process;
                if (f.process <= 0) continue;
                // Launch sound: effect/폭죽.wav (UTF-8 here, CP949 in the GRF).
                if (f.process == 1) sounds_.push_back({Sound::Kind::wav, "effect/폭죽.wav", 0});
                if (f.state == 0) {
                    f.pos[2] += 0.04f;
                    const float ascent = std::clamp((f.pos[2] - f.start_alt) / 8.0f, 0.0f, 1.0f);
                    const float arc = std::pow(std::max(0.0f, (ascent - 0.3f) / 0.7f), 2.0f);
                    f.pos[0] += arc * f.arc_amplitude * f.arc_direction * 0.02f;
                    f.alpha = std::floor(std::min(ascent * 255 * 2, 255.0f));
                    if (f.pos[2] - f.start_alt > 8) {
                        f.state = 1;
                        f.timer = 0;
                        f.last_wave = -50;
                        for (int p = 0; p < 30; ++p) spark_wave(f, true, f.color);
                    }
                } else {
                    f.timer += 16;
                    if (f.timer < 1000 && f.timer - f.last_wave >= 50) {
                        const int color = int(random() * 5);
                        for (int i = 0; i < 15; ++i) spark_wave(f, false, color);
                        for (int i = 0; i < 60; ++i) spark_wave(f, true, color);
                        f.last_wave = f.timer;
                    }
                    int active = 0;
                    for (auto& s : f.sparks) {
                        if (s.alpha <= 0) continue;
                        for (int k = 0; k < 3; ++k) s.pos[std::size_t(k)] += s.vel[std::size_t(k)];
                        s.vel[2] -= 0.003f;
                        s.alpha -= s.fade;
                        ++active;
                    }
                    std::erase_if(f.sparks, [](const Spark& s) { return s.alpha <= 0; });
                    if (active == 0 && f.timer > 1000) f = new_firework(hero);
                }
            }
        }
        Batch batch{ensure_texture(frame, "weather:spark", spark_image())};
        batch.additive = true;
        const float half = 6 * pixel / 2; // PARTICLE_SIZE 6 (fw.size)
        const auto put = [&](const std::array<float, 3>& p, float alpha, std::array<float, 3> rgb) {
            Quad quad;
            quad.eye = eye_of(frame.view, world_of(p[0], p[1], p[2]));
            quad.xy = square(half, half);
            quad.color = {rgb[0] / 255, rgb[1] / 255, rgb[2] / 255, alpha / 255};
            batch.quads.push_back(quad);
        };
        constexpr std::array<float, 3> colors[5]{{100, 160, 255}, {255, 100, 100}, {100, 255, 100}, {255, 255, 130}, {255, 130, 255}};
        for (const auto& f : pokjuk.fireworks) {
            if (f.process <= 0) continue;
            if (f.state == 0) {
                put(f.pos, f.alpha, {255, 255, 255});
            } else {
                for (const auto& s : f.sparks) {
                    put(s.pos, s.alpha, s.color >= 0 && s.color < 5 ? colors[s.color] : std::array<float, 3>{255, 255, 255});
                }
            }
        }
        submit(frame, batch);
    }

    // CloudWeatherEffect.js: up to 80 clouds of 1000 pixels drifting under
    // the map, fading in over 1 s and out over 2 s; overlay profiles skip
    // the depth test.
    if (clouds_) {
        auto& clouds = *clouds_;
        const auto& profile = cloud_profile(clouds.effect);
        if (clouds.end_ms > 0 && now >= clouds.end_ms) {
            clouds_.reset();
        } else {
            if (!clouds.ready) {
                // setUpCloudData: staggered first lives.
                clouds.clouds.resize(std::size_t(profile.max_clouds));
                for (auto& c : clouds.clouds) {
                    cloud_init(c, clouds, hero, now);
                    c.sprite = int(random() * 2); // (random * (3 - 1)) | 0
                    c.death_ms = c.born_ms + random() * 8000;
                    c.born_ms -= 2000;
                }
                std::sort(clouds.clouds.begin(), clouds.clouds.end(), [](const Cloud& a, const Cloud& b) { return a.sprite < b.sprite; });
                clouds.ready = true;
            }
            static const char* cloud_files[3]{"cloud4", "cloud1", "cloud2"};
            static const char* fog_files[3]{"fog1", "fog2", "fog3"};
            std::array<Batch, 3> batches;
            for (std::size_t i = 0; i < 3; ++i) {
                batches[i].texture = std::string("data/texture/effect/") + (clouds.effect == 233 ? fog_files[i] : cloud_files[i]) + ".tga";
                batches[i].depth_test = !profile.overlay;
                batches[i].bias = profile.zindex * 0.01f / std::max(frame.zoom, 1.0f);
            }
            const float half = 1000 * pixel / 2;
            for (auto& c : clouds.clouds) {
                float opacity;
                if (c.born_ms + 1000 > now) opacity = std::min(float((now - c.born_ms) / 1000), profile.color[3]);
                else if (c.death_ms + 2000 < now) cloud_init(c, clouds, hero, now), opacity = 0;
                else if (c.death_ms < now) opacity = profile.color[3] - float((now - c.death_ms) / 2000);
                else opacity = profile.color[3];
                const double dt = std::min(now - c.last_ms, 250.0);
                c.last_ms = now;
                for (int k = 0; k < 3; ++k) c.pos[std::size_t(k)] += c.dir[std::size_t(k)] * float(dt / 25);
                if (opacity <= 0) continue;
                Quad quad;
                quad.eye = eye_of(frame.view, world_of(c.pos[0], c.pos[1], c.pos[2]));
                quad.xy = square(half, half);
                quad.color = {profile.color[0], profile.color[1], profile.color[2], opacity};
                batches[std::size_t(std::clamp(c.sprite, 0, 2))].quads.push_back(quad);
            }
            for (const auto& batch : batches) submit(frame, batch);
        }
    }
}
