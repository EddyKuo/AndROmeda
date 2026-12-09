#include "render/map_water.hpp"

#include "render/gl.hpp"

#include <cmath>
#include <optional>
#include <stdexcept>
#include <string>

// JPEG only, functions kept static so another stb_image user cannot clash.
#define STB_IMAGE_STATIC
#define STB_IMAGE_IMPLEMENTATION
#define STBI_ONLY_JPEG
#define STBI_NO_STDIO
#include <stb_image.h>

namespace {

using namespace gl;

// Water.vs, in this client's units: roBrowserLegacy positions are GAT cells
// (5 world units) with Y down, so the wave height (RSW value / 5 there) is
// the raw value here and is subtracted (Y up).
const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec2 a_uv;
uniform mat4 u_projection, u_view;
uniform float u_wave_height, u_wave_pitch, u_offset;
out vec2 v_uv;
out float v_eye_depth;
const float PI = 3.14159265358979323846264;
void main() {
    float px = a_position.x / 5.0, pz = a_position.z / 5.0;
    float x = mod(px, 2.0);
    float y = mod(pz, 2.0);
    float diff = x < 1.0 ? y < 1.0 ? 1.0 : -1.0 : 0.0;
    float height = sin((PI / 180.0) * (u_offset + 0.5 * u_wave_pitch * (px + pz + diff))) * u_wave_height;
    vec4 eye = u_view * vec4(a_position.x, a_position.y - height, a_position.z, 1.0);
    v_eye_depth = -eye.z;
    v_uv = a_uv;
    gl_Position = u_projection * eye;
}
)";

// Water.fs: the texture's own alpha is replaced by the opacity and then
// multiplied by it again (0.8 gives 0.64), as the JS shader does.
const char* fragment_head = R"(#version 330 core
in vec2 v_uv;
in float v_eye_depth;
uniform sampler2D u_texture;
uniform float u_opacity;
out vec4 frag_color;
)";
const char* fragment_body = R"(
void main() {
    vec4 color = texture(u_texture, v_uv);
    color.a = u_opacity;
    if (color.a == 0.0) discard;
    color.a *= u_opacity;
    frag_color = color;
    if (u_fog_use) frag_color = mix(frag_color, vec4(u_fog_color, frag_color.a), fog_amount(v_eye_depth));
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
        char log[2048]{};
        glGetShaderInfoLog(shader, sizeof log, nullptr, log);
        glDeleteShader(shader); // review client#35
        throw std::runtime_error(std::string("Water shader compile failed: ") + log);
    }
    return shader;
}

GLuint upload_rgba(const unsigned char* pixels, int width, int height) {
    GLuint id = 0;
    glGenTextures(1, &id);
    glBindTexture(GL_TEXTURE_2D, id);
    glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, width, height, 0, GL_RGBA, GL_UNSIGNED_BYTE, pixels);
    glGenerateMipmap(GL_TEXTURE_2D);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR_MIPMAP_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_REPEAT);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_REPEAT);
    return id;
}

} // namespace

MapWater::MapWater(const ro::Vfs& files, const ro::Ground& ground) : files_(files) {
    std::vector<float> vertices;
    std::vector<ro::WaterRegion> built;
    try {
        built = ro::build_water(ground);
    } catch (const std::exception&) {
        built.clear();
    }
    for (const auto& region : built) {
        if (region.triangles.empty()) continue;
        Region out;
        out.settings = region.settings;
        out.first = GLint(vertices.size() / 5);
        // Water.js init: types 4 and 6 are opaque, the rest 0.8.
        out.opacity = region.settings.texture != 4 && region.settings.texture != 6 ? 0.8f : 1.0f;
        for (const auto& triangle : region.triangles) {
            for (const auto& vertex : triangle) {
                vertices.insert(vertices.end(), vertex.position.begin(), vertex.position.end());
                vertices.insert(vertices.end(), vertex.uv.begin(), vertex.uv.end());
            }
        }
        out.count = GLsizei(vertices.size() / 5) - out.first;
        regions_.push_back(out);
    }
    if (regions_.empty()) return;

    // review client#35: the constructor throws before any other GL object
    // exists, freeing the shaders and the program and logging the link error
    // (the destructor does not run for a constructor that throws).
    const auto vs = compile(GL_VERTEX_SHADER, vertex_source);
    GLuint fs = 0;
    try {
        fs = compile(GL_FRAGMENT_SHADER, std::string(fragment_head) + fog_glsl + fragment_body);
    } catch (...) {
        glDeleteShader(vs);
        throw;
    }
    const auto program = glCreateProgram();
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
        throw std::runtime_error(std::string("Water shader link failed: ") + log);
    }
    program_ = program;
    const auto location = [&](const char* name) { return glGetUniformLocation(program_, name); };
    u_projection_ = location("u_projection");
    u_view_ = location("u_view");
    u_texture_ = location("u_texture");
    u_wave_height_ = location("u_wave_height");
    u_wave_pitch_ = location("u_wave_pitch");
    u_offset_ = location("u_offset");
    u_opacity_ = location("u_opacity");
    u_fog_use_ = location("u_fog_use");
    u_fog_near_ = location("u_fog_near");
    u_fog_far_ = location("u_fog_far");
    u_fog_color_ = location("u_fog_color");

    glGenVertexArrays(1, &vao_);
    glBindVertexArray(vao_);
    glGenBuffers(1, &vbo_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(), GL_STATIC_DRAW);
    glVertexAttribPointer(0, 3, GL_FLOAT, GL_FALSE, 5 * sizeof(float), nullptr);
    glEnableVertexAttribArray(0);
    glVertexAttribPointer(1, 2, GL_FLOAT, GL_FALSE, 5 * sizeof(float), reinterpret_cast<const void*>(3 * sizeof(float)));
    glEnableVertexAttribArray(1);

    const unsigned char white[4]{255, 255, 255, 255};
    white_ = upload_rgba(white, 1, 1);
}

MapWater::~MapWater() {
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
    for (const auto& [key, id] : textures_) {
        if (id != white_) glDeleteTextures(1, &id);
    }
    if (white_) glDeleteTextures(1, &white_);
    if (program_) glDeleteProgram(program_);
}

void MapWater::set_hd_layer(const ro::Vfs* layer) {
    if (layer == hd_files_) return;
    for (const auto& [key, id] : textures_) {
        if (id != white_) glDeleteTextures(1, &id);
    }
    textures_.clear();
    missing_ = 0;
    hd_files_ = layer;
}

MapWater::Phase MapWater::phase(const ro::GroundWater& water, double time_ms) {
    // Water.js render: frame = tick / (1000 / 60); wave offset
    // (frame * waveSpeed % 360) - 180; texture (frame / animSpeed) % 32.
    const double frame = time_ms / (1000.0 / 60.0);
    Phase out;
    out.offset = float(std::fmod(frame * double(water.wave_speed), 360.0) - 180.0);
    // animSpeed 0 gives NaN in JS, and NaN | 0 is texture 0.
    if (water.animation_interval > 0) {
        out.texture = int(std::fmod(frame / double(water.animation_interval), 32.0));
    }
    return out;
}

GLuint MapWater::texture(int type, int frame) {
    const auto key = std::pair{type, frame};
    if (const auto found = textures_.find(key); found != textures_.end()) return found->second;
    // MapLoader.js loadGroundTextures: data\texture\워터\water{type}{NN}.jpg.
    char name[64];
    std::snprintf(name, sizeof name, "water%d%02d.jpg", type, frame);
    GLuint id = white_;
    // hd_pack.hpp: an HD copy first (WebP or any format read_map_texture reads).
    std::optional<ro::TextureImage> hd;
    if (hd_files_) {
        GLint max_side = 0;
        glGetIntegerv(GL_MAX_TEXTURE_SIZE, &max_side);
        hd = hd_pack::read_texture(hd_files_, std::string("data/texture/워터/") + name, unsigned(max_side));
    }
    if (hd) {
        id = upload_rgba(reinterpret_cast<const unsigned char*>(hd->pixels.data()), int(hd->width), int(hd->height));
    } else if (const auto bytes = files_.read(std::string("data/texture/워터/") + name)) {
        int width = 0, height = 0, channels = 0;
        if (auto* pixels = stbi_load_from_memory(reinterpret_cast<const stbi_uc*>(bytes->data()), int(bytes->size()),
                                                 &width, &height, &channels, 4)) {
            id = upload_rgba(pixels, width, height);
            stbi_image_free(pixels);
        } else {
            ++missing_;
        }
    } else {
        ++missing_;
    }
    textures_.emplace(key, id);
    return id;
}

void MapWater::draw(const Mat4& projection, const Mat4& view, double time_ms, const std::optional<MapFog>& fog) {
    if (regions_.empty()) return;
    glUseProgram(program_);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, view.data());
    glUniform1i(u_texture_, 0);
    glUniform1i(u_fog_use_, fog.has_value());
    if (fog) {
        // MapRenderer.js onMapComplete: near / far times 240.
        glUniform1f(u_fog_near_, fog->start * 240);
        glUniform1f(u_fog_far_, fog->end * 240);
        glUniform3f(u_fog_color_, fog->color[0], fog->color[1], fog->color[2]);
    }
    glEnable(GL_DEPTH_TEST);
    glDepthMask(GL_FALSE);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    glBindVertexArray(vao_);
    gl::glActiveTexture(GL_TEXTURE0);
    for (const auto& region : regions_) {
        const auto& water = region.settings;
        const auto now = phase(water, time_ms);
        glUniform1f(u_wave_height_, water.wave_height);
        glUniform1f(u_wave_pitch_, water.wave_pitch);
        glUniform1f(u_offset_, now.offset);
        glUniform1f(u_opacity_, region.opacity);
        glBindTexture(GL_TEXTURE_2D, texture(water.texture, now.texture));
        glDrawArrays(GL_TRIANGLES, region.first, region.count);
    }
    glDepthMask(GL_TRUE);
}
