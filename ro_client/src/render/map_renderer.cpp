#include "render/map_renderer.hpp"
#include "ui/game_cursor.hpp" // cursor
#include "ui/window_stack.hpp" // ui-finish

#include "ui/ui_scale.hpp"

#include "render/gl.hpp"
#include "render/image_textures.hpp"

#include "ro/rsm_mesh.hpp"
#include "ro/terrain.hpp"
#include "ro/texture.hpp"

#include <algorithm>
#include <chrono>
#include <cmath>
#include <iostream>
#include <numbers>
#include <stdexcept>

namespace {

using namespace gl;

// Vertex layout: position 3, uv 2, colour 4, normal 3, lightmap uv 2,
// tile colour uv 2 (ground tops only; {0, 0} elsewhere).
constexpr int stride = MapRenderer::vertex_floats;
// The scene's alpha cut (u_alpha_cut). 0.1 is this client's own value from
// before the review (inference, no reference names one); review client#9 (3).
constexpr float scene_alpha_cut = 0.1f;

const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec2 a_uv;
layout(location = 2) in vec4 a_color;
layout(location = 3) in vec3 a_normal;
layout(location = 4) in vec2 a_lightmap;
layout(location = 5) in vec2 a_tile;
uniform mat4 u_projection, u_view, u_model;
uniform mat3 u_normal;
// render-gaps (effect_order.hpp): move the depth, not the picture, this many
// units towards the camera (EffectTable.js zIndex / renderBeforeEntities).
uniform float u_depth_pull;
out vec2 v_uv, v_lightmap, v_tile;
out vec4 v_color;
out vec3 v_normal;
out float v_eye_depth;
out vec3 v_world;
void main() {
    v_uv = a_uv;
    v_tile = a_tile;
    v_lightmap = a_lightmap;
    v_color = a_color;
    // review client#9 (1): u_normal is normal_matrix(u_model) (math.hpp),
    // the inverse transpose, set with u_model by set_model().
    v_normal = u_normal * a_normal;
    vec4 world = u_model * vec4(a_position, 1.0);
    v_world = world.xyz;
    vec4 eye = u_view * world;
    v_eye_depth = -eye.z;
    gl_Position = u_projection * eye;
    if (u_depth_pull != 0.0) {
        vec4 pulled = u_projection * vec4(eye.xy, eye.z + u_depth_pull, 1.0);
        float ndc = pulled.w > 0.0001 ? max(pulled.z / pulled.w, -1.0) : -1.0;
        gl_Position.z = ndc * gl_Position.w;
    }
}
)";

// Lighting follows roBrowserLegacy src/Renderer/Map/Ground.fs: texture times
// clamp(diffuse * max(N.L, 0) + ambient) times the light environment, then
// the lightmap darkens by its alpha and adds its RGB. Fog (map_fog.hpp) mixes
// towards the fog colour last, as Ground.fs and SpriteRenderer.fs do.
const char* fragment_head = R"(#version 330 core
in vec2 v_uv, v_lightmap, v_tile;
in vec4 v_color;
in vec3 v_normal;
in float v_eye_depth;
in vec3 v_world;
uniform sampler2D u_texture, u_lightmap, u_tile_color;
uniform bool u_use_lightmap, u_lit, u_use_tile_color, u_coverage;
uniform vec3 u_light_dir, u_diffuse, u_ambient, u_env;
uniform vec4 u_tint;
uniform bool u_effect;
// review client#9 (3), user decision B (2026-12-08): the scene keeps the
// alpha < 0.1 cut (it also keeps low-alpha texels out of the depth buffer);
// the overlays (HUD, windows, text; drawn without depth) set 0 so only empty
// texels are dropped and antialiased text edges stay.
uniform float u_alpha_cut;
out vec4 frag_color;
)";
const char* fragment_body = R"(
void main() {
    vec4 color = texture(u_texture, v_uv) * v_color * u_tint;
    // Ground tops: the tile colour, blended between tile centres
    // (roBrowserLegacy src/Renderer/Map/Ground.fs: textureSample *= uTileColor).
    if (u_use_tile_color && v_tile != vec2(0.0)) color.rgb *= texture(u_tile_color, v_tile).rgb;
    // Effects fade through low alpha: drop only empty or black texels
    // (roBrowserLegacy src/Renderer/Effects/StrEffect.fs).
    if (u_effect ? (color.a <= 0.0 || color.rgb == vec3(0.0)) : (color.a < u_alpha_cut || color.a <= 0.0)) discard;
    if (!occluder_fade(v_world, color.a)) discard;
    // Alpha to coverage (models): sharpen the alpha to about one pixel round
    // the cut-out edge, so leaves stay solid where layers overlap (the same
    // alpha gives the same samples) and only the edge is smoothed.
    if (u_coverage) color.a = clamp((color.a - 0.5) / max(fwidth(color.a), 0.0001) + 0.5, 0.0, 1.0);
    if (u_lit) {
        // review client#9: a zero normal (degenerate triangle) has no
        // direction; normalize(vec3(0)) is undefined in GLSL.
        vec3 normal = dot(v_normal, v_normal) > 0.0 ? normalize(v_normal) : vec3(0.0);
        float weight = max(dot(normal, u_light_dir), 0.0);
        color.rgb *= clamp(weight * u_diffuse + u_ambient, 0.0, 1.0);
        color.rgb *= clamp(u_env, 0.0, 1.0);
    }
    if (u_use_lightmap) {
        vec4 lightmap = texture(u_lightmap, v_lightmap);
        color.rgb *= lightmap.a;
        color.rgb += clamp(lightmap.rgb, 0.0, 1.0);
    }
    frag_color = color;
    if (u_fog_use) frag_color = mix(frag_color, vec4(u_fog_color, frag_color.a), fog_amount(v_eye_depth));
    // hd2d phase 2: what an 8-bit buffer does on writing, also in the
    // RGBA16F scene (post_process.hpp): a lit ground with its lightmap added
    // goes over 1 and would glow as a whole. Only blending (additive
    // effects) carries the scene past 1. No change in an 8-bit buffer.
    frag_color.rgb = min(frag_color.rgb, vec3(1.0));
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
        glDeleteShader(shader); // review client#4
        throw std::runtime_error(std::string("Shader compile failed: ") + log);
    }
    return shader;
}

// review client#4: a failed compile or link frees its shaders and program and
// throws with the info log; only a linked program is returned.
GLuint build_program(const char* vertex, const std::string& fragment) {
    const auto vs = compile(GL_VERTEX_SHADER, vertex);
    GLuint fs = 0;
    try {
        fs = compile(GL_FRAGMENT_SHADER, fragment.c_str());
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
        throw std::runtime_error(std::string("Shader link failed: ") + log);
    }
    return program;
}

// GL_MAX_TEXTURE_SIZE, asked once when the first HD texture loads
// (hd_pack.hpp: HD textures larger than it are halved).
unsigned max_texture_size() {
    static const unsigned size = [] {
        GLint value = 0;
        glGetIntegerv(GL_MAX_TEXTURE_SIZE, &value);
        std::cerr << "HD pack: GL_MAX_TEXTURE_SIZE " << value << '\n';
        return unsigned(std::max(value, 0));
    }();
    return size;
}

GLuint upload_texture(const ro::TextureImage& image, bool smooth) {
    GLuint id = 0;
    glGenTextures(1, &id);
    glBindTexture(GL_TEXTURE_2D, id);
    glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, GLsizei(image.width), GLsizei(image.height), 0, GL_RGBA,
                 GL_UNSIGNED_BYTE, image.pixels.data());
    if (smooth) {
        glGenerateMipmap(GL_TEXTURE_2D);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR_MIPMAP_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    } else {
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
    }
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_REPEAT);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_REPEAT);
    return id;
}

// An HD texture (hd_pack::Prepared): one level gets its mipmaps from
// glGenerateMipmap as upload_texture does; a longer chain (alpha coverage
// kept, ro::build_mipmaps) is uploaded level by level.
GLuint upload_prepared(const hd_pack::Prepared& prepared) {
    if (prepared.levels.size() == 1) return upload_texture(prepared.levels.front(), true);
    GLuint id = 0;
    glGenTextures(1, &id);
    glBindTexture(GL_TEXTURE_2D, id);
    glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
    for (std::size_t level = 0; level < prepared.levels.size(); ++level) {
        const auto& image = prepared.levels[level];
        glTexImage2D(GL_TEXTURE_2D, GLint(level), GL_RGBA8, GLsizei(image.width), GLsizei(image.height), 0, GL_RGBA,
                     GL_UNSIGNED_BYTE, image.pixels.data());
    }
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAX_LEVEL, GLint(prepared.levels.size() - 1));
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR_MIPMAP_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_REPEAT);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_REPEAT);
    return id;
}

void push(std::vector<float>& out, const std::array<float, 3>& position, std::array<float, 2> uv,
          std::array<float, 4> color, const std::array<float, 3>& normal, std::array<float, 2> lightmap,
          std::array<float, 2> tile = {0, 0}) {
    out.insert(out.end(), position.begin(), position.end());
    out.insert(out.end(), uv.begin(), uv.end());
    out.insert(out.end(), color.begin(), color.end());
    out.insert(out.end(), normal.begin(), normal.end());
    out.insert(out.end(), lightmap.begin(), lightmap.end());
    out.insert(out.end(), tile.begin(), tile.end());
}

} // namespace

MapRenderer::MapRenderer(const ro::Vfs& files, const ro::MapScene& map) : files_(files), map_(map) {
    // review client#4: the destructor does not run when the constructor
    // throws; free what was made so far.
    try {
        init(map);
    } catch (...) {
        release();
        throw;
    }
}

void MapRenderer::init(const ro::MapScene& map) {
    program_ = build_program(vertex_source, std::string(fragment_head) + fog_glsl + occluder_fade_glsl + fragment_body);
    const auto location = [&](const char* name) { return glGetUniformLocation(program_, name); };
    u_projection_ = location("u_projection");
    u_view_ = location("u_view");
    u_model_ = location("u_model");
    u_normal_ = location("u_normal");
    u_texture_ = location("u_texture");
    u_lightmap_ = location("u_lightmap");
    u_use_lightmap_ = location("u_use_lightmap");
    u_tile_color_ = location("u_tile_color");
    u_use_tile_color_ = location("u_use_tile_color");
    u_coverage_ = location("u_coverage");
    u_lit_ = location("u_lit");
    u_light_dir_ = location("u_light_dir");
    u_diffuse_ = location("u_diffuse");
    u_ambient_ = location("u_ambient");
    u_env_ = location("u_env");
    u_tint_ = location("u_tint");
    u_effect_ = location("u_effect");
    u_alpha_cut_ = location("u_alpha_cut");
    u_depth_pull_ = location("u_depth_pull");
    u_fog_use_ = location("u_fog_use");
    u_fog_near_ = location("u_fog_near");
    u_fog_far_ = location("u_fog_far");
    u_fog_color_ = location("u_fog_color");
    u_occluder_mode_ = location("u_occluder_mode");
    u_occluder_eye_ = location("u_occluder_eye");
    u_occluder_focus_ = location("u_occluder_focus[0]");
    u_occluder_count_ = location("u_occluder_count");
    u_occluder_radius_ = location("u_occluder_radius");
    u_occluder_opacity_ = location("u_occluder_opacity");
    u_occluder_strength_ = location("u_occluder_strength");
    glUseProgram(program_);
    glUniform1f(u_alpha_cut_, scene_alpha_cut); // overlays set 0 and put it back

    white_ = upload_texture({1, 1, {ro::Rgba{255, 255, 255, 255}}}, false);

    // Light: roBrowserLegacy src/Renderer/MapRenderer.js rotates (0, 1, 0) by
    // latitude around X and longitude around Y and negates it in RO space
    // (Y down). Flipped to Y up, the direction towards the light is below.
    const auto& light = map.scene.lighting;
    const double longitude = light.longitude * std::numbers::pi / 180;
    const double latitude = light.latitude * std::numbers::pi / 180;
    light_dir_ = normalize({float(-std::sin(latitude) * std::sin(longitude)), float(std::cos(latitude)),
                            float(-std::sin(latitude) * std::cos(longitude))});
    diffuse_ = light.diffuse;
    ambient_ = light.ambient;
    for (int i = 0; i < 3; ++i) env_[i] = 1 - (1 - diffuse_[i]) * (1 - ambient_[i]);

    if (hd_files_) {
        set_hd_cutoff();
        preload_hd_textures(map);
    }
    preload_original_textures(map); // what the HD layer does not have

    // Terrain, batched by texture.
    ro::GroundLightmap lightmap;
    try {
        lightmap = ro::build_ground_lightmap(map.ground);
    } catch (const std::exception&) {
        lightmap = {};
    }
    // The atlas tiles carry a one-texel border (ro_core build_ground_lightmap),
    // so LINEAR sampling stays inside each tile.
    if (lightmap.image.width) {
        lightmap_ = upload_texture(lightmap.image, false);
        glBindTexture(GL_TEXTURE_2D, lightmap_);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    }
    try {
        const auto colors = ro::build_tile_colors(map.ground);
        tile_color_ = upload_texture(colors, false);
        glBindTexture(GL_TEXTURE_2D, tile_color_);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    } catch (const std::exception&) {
        tile_color_ = 0; // per-vertex colours instead
    }
    std::vector<const ro::TerrainTriangle*> sorted;
    for (const auto& triangle : map.terrain) sorted.push_back(&triangle);
    std::ranges::sort(sorted, {}, [](const auto* triangle) { return triangle->texture; });
    std::vector<float> vertices;
    std::vector<Batch> batches;
    for (const auto* triangle : sorted) {
        const auto path = triangle->texture < map.ground_textures.size() ? map.ground_textures[triangle->texture]
                                                                          : std::string{};
        const auto id = path.empty() ? white_ : texture(path);
        if (batches.empty() || batches.back().texture != id) {
            batches.push_back({id, GLint(vertices.size() / stride), 0});
        }
        for (const auto& vertex : triangle->vertices) {
            std::array<float, 2> lm{0, 0};
            if (triangle->lightmap < lightmap.slices.size()) {
                const auto& slice = lightmap.slices[triangle->lightmap];
                lm = {slice[0] + vertex.lightmap_uv[0] * (slice[2] - slice[0]),
                      slice[1] + vertex.lightmap_uv[1] * (slice[3] - slice[1])};
            }
            // A top face takes its colour from the tile colour texture (smooth
            // across tiles); walls keep the surface colour per vertex.
            const auto& c = vertex.bgra;
            const bool top = tile_color_ && vertex.tile_uv != std::array<float, 2>{0, 0};
            const std::array<float, 4> color =
                top ? std::array<float, 4>{1, 1, 1, 1} : std::array<float, 4>{c[2] / 255.f, c[1] / 255.f, c[0] / 255.f, 1.f};
            push(vertices, vertex.position, vertex.texture_uv, color, vertex.normal, lm,
                 top ? vertex.tile_uv : std::array<float, 2>{0, 0});
        }
        batches.back().count += 3;
    }
    stats_.terrain_triangles = map.terrain.size();
    terrain_ = upload(vertices, std::move(batches), GL_STATIC_DRAW); // review client#17

    // Models: one mesh per asset, posed at time 0, drawn per placement.
    // Animated ones are re-posed in draw (map_model_animation.cpp).
    std::vector<std::optional<std::size_t>> mesh_of_asset(map.model_assets.size());
    for (std::size_t asset = 0; asset < map.model_assets.size(); ++asset) {
        try {
            vertices.clear();
            batches.clear();
            build_model(asset, 0, vertices, batches);
            stats_.model_triangles += vertices.size() / stride / 3;
            mesh_of_asset[asset] = models_.size();
            {
                // hd2d: the same triangles for the close-up's line of sight (line_of_sight.hpp).
                std::vector<float> corners;
                corners.reserve(vertices.size() / stride * 3);
                for (std::size_t v = 0; v + 2 < vertices.size(); v += stride)
                    corners.insert(corners.end(), {vertices[v], vertices[v + 1], vertices[v + 2]});
                line_of_sight_.add_mesh(std::move(corners));
            }
            // review client#17: animated meshes are re-specified DYNAMIC
            // (map_model_animation.cpp); the rest never change.
            models_.push_back(upload(vertices, std::move(batches), GL_STATIC_DRAW));
        } catch (const std::exception&) {
            // A model that cannot be posed is left out, like a missing one.
        }
    }
    for (std::size_t i = 0; i < map.scene.models.size(); ++i) {
        const auto asset = i < map.placement_assets.size() ? map.placement_assets[i] : std::nullopt;
        if (!asset || !mesh_of_asset[*asset]) continue;
        ro::ModelMatrix matrix;
        try {
            matrix = ro::map_model_transform(map.ground, map.scene.models[i], map.model_assets[*asset]);
        } catch (const std::exception&) {
            continue; // four ponds of t_garden have a place that is not a number; the rest of the map is fine
        }
        Mat4 model;
        std::copy(matrix.begin(), matrix.end(), model.begin());
        instances_.push_back({*mesh_of_asset[*asset], model});
        line_of_sight_.add_instance(*mesh_of_asset[*asset], model); // hd2d
    }
    stats_.placements = instances_.size();

    // Animated models: AnimatedModels.js takes every model with a key frame;
    // RSM 2.3 UV tracks count too (rustnarok-client src/model.rs
    // Tracks::moves: `|| !self.uv.is_empty()`), so texture-scrolling
    // models are re-posed like the others.
    for (std::size_t asset = 0; asset < map.model_assets.size(); ++asset) {
        if (!mesh_of_asset[asset]) continue;
        const auto& model = map.model_assets[asset].model;
        const bool keyed = std::ranges::any_of(model.nodes, [](const ro::RsmNode& node) {
            return !node.rotations.empty() || !node.translations.empty() || !node.scales.empty() ||
                   !node.uv_tracks.empty();
        });
        if (!keyed) continue;
        // updateModelBuffer: re-pose every 1000 / (fps / 1.14) ms, fps from
        // the RSM2 header or 30.
        const double fps = model.frames_per_second > 0 ? model.frames_per_second : 30.0;
        animated_.push_back({*mesh_of_asset[asset], asset, 1000.0 / (fps / 1.14)});
    }
    stats_.animated_models = animated_.size();

    water_ = std::make_unique<MapWater>(files_, map.ground);
    stats_.water_regions = water_->regions();

    // Unit quad for the billboard, rewritten each frame.
    vertices.assign(6 * stride, 0);
    quad_ = upload(vertices, {}, GL_DYNAMIC_DRAW);
}

MapRenderer::~MapRenderer() { release(); }

void MapRenderer::release() {
    for (auto* mesh : {&terrain_, &quad_}) {
        if (mesh->vbo) glDeleteBuffers(1, &mesh->vbo);
        if (mesh->vao) glDeleteVertexArrays(1, &mesh->vao);
        mesh->vbo = mesh->vao = 0;
    }
    for (auto& mesh : models_) {
        if (mesh.vbo) glDeleteBuffers(1, &mesh.vbo);
        if (mesh.vao) glDeleteVertexArrays(1, &mesh.vao);
    }
    models_.clear();
    // review client#3: missing textures share white_; delete it once, below.
    for (const auto& [path, id] : textures_) {
        if (id && id != white_) glDeleteTextures(1, &id);
    }
    textures_.clear();
    image_textures().clear();
    for (auto* id : {&white_, &lightmap_, &tile_color_}) {
        if (*id) glDeleteTextures(1, id);
        *id = 0;
    }
    if (program_) glDeleteProgram(program_); // review client#2
    program_ = 0;
}

void MapRenderer::set_hd_cutoff() {
    // hd_pack::coverage_cutoff: the samples of the framebuffer the last
    // frame drew the scene to (render_world.cpp; 1 with the
    // single-sample post-process buffer), or, before any frame, of the
    // window (MSAA is chosen once in client_run.cpp, with a fallback to
    // none). A map keeps the cutoff it was loaded (or switched on) with.
    int samples = hd_pack::scene_samples();
    if (samples < 0) glGetIntegerv(GL_SAMPLES, &samples);
    hd_cutoff_ = hd_pack::coverage_cutoff(samples, scene_alpha_cut);
    std::cerr << "HD pack: " << samples << " samples, mipmap coverage cutoff " << hd_cutoff_ << '\n';
}

MapRenderer::HdSwitch MapRenderer::switch_hd_layer(const ro::Vfs* layer) {
    HdSwitch out;
    if (layer == hd_files_) return out;
    // From one pack straight to another (hd_pack::mount again): back to the
    // originals first, so every path is asked of the new pack.
    if (layer && hd_files_) {
        const auto off = switch_hd_layer(nullptr);
        out = switch_hd_layer(layer);
        out.read += off.read;
        out.replaced += off.replaced;
        out.ms += off.ms;
        return out;
    }
    const auto start = std::chrono::steady_clock::now();
    const bool to_pack = layer != nullptr;
    if (to_pack) set_hd_cutoff();
    hd_skip_.clear();
    const auto paths = hd_pack::switch_paths(loaded_, to_pack);
    out.read = paths.size();
    std::unordered_map<GLuint, GLuint> swapped; // old id -> new id
    const auto ready = [&](const std::string& path, std::optional<hd_pack::Prepared> prepared) {
        if (!prepared) {
            // Nothing usable in the new source: the texture stays as it is
            // (the original when going on, the HD copy when an original
            // cannot be read going off).
            if (to_pack) hd_skip_.insert(path);
            return;
        }
        const GLuint id = upload_prepared(*prepared);
        auto& slot = textures_[path];
        const GLuint old = slot;
        slot = id;
        // Freed now, not after the loop, so the two sets are never held whole.
        if (old && old != white_) {
            glDeleteTextures(1, &old);
            swapped[old] = id;
        }
        auto& source = loaded_[path];
        stats_.texture_bytes -= std::min(stats_.texture_bytes, source.bytes);
        if (source.from_pack) --stats_.hd_textures;
        source = {to_pack, hd_pack::rgba_bytes(*prepared)};
        stats_.texture_bytes += source.bytes;
        if (to_pack) ++stats_.hd_textures;
        ++out.replaced;
    };
    try {
        const unsigned max_side = max_texture_size(); // GL: ask on this thread
        if (to_pack) {
            hd_pack::prepare_textures(layer, paths, max_side, hd_cutoff_, hd_pack::worker_threads(), ready);
        } else {
            hd_pack::run_parallel(
                paths, hd_pack::worker_threads(),
                [this](const std::string& path) { return hd_pack::read_original(files_, path); }, ready);
        }
    } catch (const std::exception& error) {
        // Whatever was swapped so far stays swapped (the batches are
        // remapped below), the rest keeps its texture.
        std::cerr << "HD pack: switch stopped: " << error.what() << '\n';
    }
    // Every id that was freed above is still in a batch until here.
    hd_pack::remap_textures(terrain_.batches, swapped);
    for (auto& mesh : models_) hd_pack::remap_textures(mesh.batches, swapped);
    hd_files_ = layer;
    if (water_) water_->set_hd_layer(layer);
    out.ms = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - start).count();
    return out;
}

std::vector<std::string> MapRenderer::textures_to_load(const ro::MapScene& map) const {
    std::vector<std::string> paths;
    std::unordered_set<std::string> seen;
    const auto want = [&](const std::string& path) {
        if (!path.empty() && !textures_.contains(path) && seen.insert(path).second) paths.push_back(path);
    };
    for (const auto& path : map.ground_textures) want(path);
    for (const auto& asset : map.model_assets)
        for (const auto& path : asset.textures) want(path);
    return paths;
}

// Decoded on several threads, sent on this one: one after another they held up
// the picture at every map change. What is missing or cannot be read is left
// to texture(), which says so.
void MapRenderer::preload_original_textures(const ro::MapScene& map) {
    const auto decode = [this](const std::string& path) -> std::optional<hd_pack::Prepared> {
        try {
            const auto bytes = files_.read(path);
            if (!bytes) return std::nullopt;
            hd_pack::Prepared out;
            out.levels.push_back(ro::read_map_texture(path, *bytes));
            return out;
        } catch (const std::exception&) {
            return std::nullopt;
        }
    };
    hd_pack::run_parallel(textures_to_load(map), hd_pack::worker_threads(), decode,
                          [this](const std::string& path, std::optional<hd_pack::Prepared> prepared) {
                              if (!prepared) return;
                              textures_.emplace(path, upload_prepared(*prepared));
                              const auto bytes = hd_pack::rgba_bytes(*prepared);
                              loaded_[path] = {false, bytes};
                              stats_.texture_bytes += bytes;
                          });
}

void MapRenderer::preload_hd_textures(const ro::MapScene& map) {
    const auto paths = textures_to_load(map);
    const unsigned max_side = max_texture_size(); // GL: ask on this thread
    hd_pack::prepare_textures(hd_files_, paths, max_side, hd_cutoff_, hd_pack::worker_threads(),
                              [&](const std::string& path, std::optional<hd_pack::Prepared> prepared) {
                                  if (!prepared) {
                                      hd_skip_.insert(path);
                                      return;
                                  }
                                  textures_.emplace(path, upload_prepared(*prepared));
                                  const auto bytes = hd_pack::rgba_bytes(*prepared);
                                  loaded_[path] = {true, bytes};
                                  stats_.texture_bytes += bytes;
                                  ++stats_.hd_textures;
                              });
}

void MapRenderer::add_texture(const std::string& key, const ro::TextureImage& image) {
    if (textures_.contains(key)) return;
    textures_.emplace(key, upload_texture(image, true));
    stats_.texture_bytes += hd_pack::rgba_bytes(image.width, image.height, true);
}

GLuint MapRenderer::texture(const std::string& path) {
    if (const auto found = textures_.find(path); found != textures_.end()) return found->second;
    GLuint id = white_;
    try {
        // hd_pack.hpp: the HD layer first, then the map's own file.
        std::optional<hd_pack::Prepared> hd;
        if (hd_files_ && !hd_skip_.contains(path)) hd = hd_pack::prepare_texture(hd_files_, path, max_texture_size(), hd_cutoff_);
        if (hd) {
            id = upload_prepared(*hd);
            loaded_[path] = {true, hd_pack::rgba_bytes(*hd)};
            stats_.texture_bytes += loaded_[path].bytes;
            ++stats_.hd_textures;
        } else if (const auto bytes = files_.read(path)) {
            const auto image = ro::read_map_texture(path, *bytes);
            id = upload_texture(image, true);
            loaded_[path] = {false, hd_pack::rgba_bytes(image.width, image.height, true)};
            stats_.texture_bytes += loaded_[path].bytes;
        } else {
            ++stats_.missing_textures;
            if (trace_missing) std::cerr << "texture " << path << " not found\n";
            if (on_missing) on_missing(path, "not found");
        }
    } catch (const std::exception& error) {
        ++stats_.missing_textures;
        if (trace_missing) std::cerr << "texture " << path << ": " << error.what() << '\n';
        if (on_missing) on_missing(path, error.what());
    }
    textures_.emplace(path, id);
    return id;
}

MapRenderer::Mesh MapRenderer::upload(const std::vector<float>& vertices, std::vector<Batch> batches, GLenum usage) {
    Mesh mesh;
    mesh.batches = std::move(batches);
    glGenVertexArrays(1, &mesh.vao);
    glBindVertexArray(mesh.vao);
    glGenBuffers(1, &mesh.vbo);
    glBindBuffer(GL_ARRAY_BUFFER, mesh.vbo);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(), usage);
    const int sizes[]{3, 2, 4, 3, 2, 2};
    int offset = 0;
    for (GLuint i = 0; i < 6; ++i) {
        glVertexAttribPointer(i, sizes[i], GL_FLOAT, GL_FALSE, stride * sizeof(float),
                              reinterpret_cast<const void*>(std::uintptr_t(offset * sizeof(float))));
        glEnableVertexAttribArray(i);
        offset += sizes[i];
    }
    return mesh;
}

void MapRenderer::set_model(const Mat4& model) {
    glUniformMatrix4fv(u_model_, 1, GL_FALSE, model.data());
    const auto normal = normal_matrix(model);
    glUniformMatrix3fv(u_normal_, 1, GL_FALSE, normal.data());
}

void MapRenderer::draw_mesh(const Mesh& mesh) {
    glBindVertexArray(mesh.vao);
    for (const auto& batch : mesh.batches) {
        gl::glActiveTexture(GL_TEXTURE0);
        glBindTexture(GL_TEXTURE_2D, batch.texture);
        glDrawArrays(GL_TRIANGLES, batch.first, batch.count);
        ++stats_.draw_calls;
    }
}

void MapRenderer::apply_fog(bool on) {
    const bool use = on && fog_enabled_ && fog_.has_value();
    glUniform1i(u_fog_use_, use);
    if (!use) return;
    // MapRenderer.js onMapComplete: near / far times 240.
    const auto shown = fog();
    glUniform1f(u_fog_near_, shown->start * 240);
    glUniform1f(u_fog_far_, shown->end * 240);
    glUniform3f(u_fog_color_, shown->color[0], shown->color[1], shown->color[2]);
}

std::optional<MapFog> MapRenderer::fog() const {
    auto shifted = fog_;
    if (shifted && city_drawn_ && city_sky_) {
        // The table's colour is one hour's. Here it is the sky's, further off.
        if (!city_->own_light() && has_color(*shifted)) {
            // But the lilac of Geffen, the sand of Veins, the green of Payon: they make the town.
            shifted->color = by_daylight(shifted->color, city_->haze());
        } else {
            shifted->color = city_->haze();
            shifted->start = std::max(shifted->start, 0.6f);
            shifted->end = std::max(shifted->end, 1.0f) + 0.6f;
        }
    }
    if (!shifted || fog_shift_ == 0) return shifted;
    // hd2d phase 2: fog_amount's depth is f (d / 5 - n) / (f - n) with n 1,
    // f 1000 (map_fog.cpp), linear in the eye depth d, so a depth shift S is
    // near and far lowered by S / 5 * 1000 / 999, in the table's fractions
    // divided by 240.
    const float k = fog_shift_ / 5 * 1000.0f / 999.0f / 240;
    shifted->start -= k, shifted->end -= k;
    return shifted;
}

MapCity::View MapRenderer::city_view(const Mat4& projection, const Mat4& view) const {
    MapCity::View out{projection, view, time_ms_};
    for (std::size_t i = 0; i < 3; ++i) { // night.cpp moves env_ from this
        const float day = 1 - (1 - diffuse_[i]) * (1 - ambient_[i]);
        if (day > 0) out.light[i] = env_[i] / day;
    }
    if (fog_enabled_) out.fog = fog();
    out.fade = &occluder_;
    out.models = !hide_models;
    out.sky = city_sky_;
    return out;
}

void MapRenderer::draw_water(const Mat4& projection, const Mat4& view) {
    if (city_drawn_) {
        city_->draw_water(city_view(projection, view));
        glUseProgram(program_);
        return;
    }
    if (!water_) return;
    std::optional<MapFog> fog;
    if (fog_enabled_) fog = this->fog();
    water_->draw(projection, view, time_ms_, fog);
    glUseProgram(program_);
}

void MapRenderer::apply_occluder(int mode, float radius) {
    glUniform1i(u_occluder_mode_, mode);
    if (mode == occluder_mode::off) return;
    const auto eye = occluder_.eye();
    glUniform3f(u_occluder_eye_, eye[0], eye[1], eye[2]);
    glUniform3fv(u_occluder_focus_, occluder_.target_count, occluder_.targets[0].data()); // hd2d: several
    glUniform1i(u_occluder_count_, occluder_.target_count);
    glUniform1f(u_occluder_radius_, radius < 0 ? occluder_.radius : radius);
    glUniform1f(u_occluder_opacity_, occluder_.opacity); // entity-fx: GraphicsOption
    glUniform1f(u_occluder_strength_, occluder_.strength());
}

void MapRenderer::draw_models() {
    if (hide_models) return;
    for (const auto& instance : instances_) {
        set_model(instance.model);
        draw_mesh(models_[instance.mesh]);
    }
}

void MapRenderer::draw_faded(const Mat4& projection, const Mat4& view) {
    // Models.js / AnimatedModels.js renderFaded: only the fade capsule,
    // translucent, depth tested without depth writes (OccluderFade.renderBlend).
    if (city_drawn_ || !occluder_.needs_blend_pass()) return; // the city fades in draw()
    glUseProgram(program_);
    apply_fog(true);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, view.data());
    glUniform1i(u_texture_, 0);
    glUniform1i(u_lit_, 1);
    glUniform1i(u_use_lightmap_, 0);
    glUniform1i(u_effect_, 0);
    glUniform4f(u_tint_, 1, 1, 1, 1);
    apply_occluder(occluder_mode::alpha_blend);
    glEnable(GL_DEPTH_TEST);
    glDepthMask(GL_FALSE);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    draw_models();
    glDepthMask(GL_TRUE);
    apply_occluder(occluder_mode::off);
    apply_fog(false);
}

void MapRenderer::draw(const Mat4& projection, const Mat4& view) {
    stats_.draw_calls = 0;
    update_animated_models();
    occluder_.begin_frame(view, steady_ms_);
    city_drawn_ = city_ && city_on_ && city_->draw(city_view(projection, view));
    if (city_drawn_) stats_.draw_calls += city_->stats().draw_calls;
    glUseProgram(program_);
    apply_fog(true);
    apply_occluder(occluder_mode::off);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, view.data());
    glUniform1i(u_texture_, 0);
    glUniform1i(u_lightmap_, 1);
    glUniform1i(u_tile_color_, 2);
    glUniform1i(u_use_tile_color_, 0);
    glUniform3f(u_light_dir_, light_dir_[0], light_dir_[1], light_dir_[2]);
    glUniform3f(u_diffuse_, diffuse_[0], diffuse_[1], diffuse_[2]);
    glUniform3f(u_ambient_, ambient_[0], ambient_[1], ambient_[2]);
    glUniform3f(u_env_, env_[0], env_[1], env_[2]);
    glUniform4f(u_tint_, 1, 1, 1, 1);
    glEnable(GL_DEPTH_TEST);
    glDisable(GL_CULL_FACE);
    glDisable(GL_BLEND);

    const auto model = identity();
    set_model(model);
    glUniform1i(u_lit_, 1);
    glUniform1i(u_use_lightmap_, lightmap_ != 0);
    gl::glActiveTexture(GL_TEXTURE1);
    glBindTexture(GL_TEXTURE_2D, lightmap_ ? lightmap_ : white_);
    glUniform1i(u_use_tile_color_, tile_color_ != 0);
    gl::glActiveTexture(GL_TEXTURE2);
    glBindTexture(GL_TEXTURE_2D, tile_color_ ? tile_color_ : white_);
    if (!city_drawn_) draw_mesh(terrain_);

    glUniform1i(u_use_tile_color_, 0);
    glUniform1i(u_use_lightmap_, 0);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    // OccluderFade.renderOpaque, then renderQuery: the line of sight pass
    // without colour or depth writes and without the depth test.
    apply_occluder(occluder_.opaque_mode());
    // With MSAA, alpha to coverage softens the cut-out edges of leaves and
    // fences over the samples, in any draw order (roBrowserLegacy keeps the
    // texels above alpha 0 and blends them, Effects/Shaders/GLSL/Models.fs).
    // Not while the alpha occluder fade is on: its fading would be
    // counted twice (blend and coverage).
    const int opaque = occluder_.opaque_mode();
    const bool coverage = opaque != occluder_mode::alpha_opaque && opaque != occluder_mode::alpha_blend;
    // Blending off meanwhile: coverage alone carries the alpha (both would
    // square it and leave the canopy see-through).
    if (coverage) {
        glEnable(GL_SAMPLE_ALPHA_TO_COVERAGE);
        glDisable(GL_BLEND);
        glUniform1i(u_coverage_, 1);
    }
    if (!city_drawn_) draw_models();
    if (coverage) {
        glUniform1i(u_coverage_, 0);
        glDisable(GL_SAMPLE_ALPHA_TO_COVERAGE);
        glEnable(GL_BLEND);
    }
    if (occluder_.begin_query()) {
        apply_occluder(occluder_mode::query, OccluderFade::query_radius);
        glColorMask(GL_FALSE, GL_FALSE, GL_FALSE, GL_FALSE);
        glDepthMask(GL_FALSE);
        glDisable(GL_DEPTH_TEST);
        draw_models();
        occluder_.end_query();
        glEnable(GL_DEPTH_TEST);
        glDepthMask(GL_TRUE);
        glColorMask(GL_TRUE, GL_TRUE, GL_TRUE, GL_TRUE);
    }
    apply_occluder(occluder_mode::off);
    apply_fog(false);
}

void MapRenderer::draw_overlay(const ro::RasterImage& image, float x, float y, int width, int height, float alpha) {
    if (!image.image.width || !image.image.height || width <= 0 || height <= 0) return;
    // ui-finish: while the windows are recorded (window_stack.hpp) they are
    // drawn later, group by group in the stack's order.
    if (ui_stack::recorder().capture(image, x, y, game_cursor::probe::clickable_now(image))) return;
    game_cursor::probe::note(image, x - float(image.origin_x), y - float(image.origin_y)); // cursor: over a window?
    draw_overlay_now(image, x, y, width, height, alpha);
}

void MapRenderer::draw_overlay_now(const ro::RasterImage& image, float x, float y, int width, int height, float alpha) {
    if (!image.image.width || !image.image.height || width <= 0 || height <= 0) return;
    // dpi-scale: x, y, width and height are logical pixels (ui_scale.hpp); the
    // viewport has ui_scale::current() real pixels to each. An image with a
    // sharper copy at that scale draws the copy, one texel to a real pixel.
    const auto& detail = image.image.detail;
    const float scale = ui_scale::current();
    const bool sharp = detail.scale > 0 && std::abs(detail.scale - scale) < 0.001f && !detail.pixels.empty();
    const bool enlarged = !sharp && std::abs(scale - 1) >= 0.001f;
    gl::glActiveTexture(GL_TEXTURE0); // review client#8: not over unit 1's binding
    // An image without a sharper copy is enlarged smoothly rather than in
    // uneven blocks.
    if (sharp) image_textures().bind(detail.pixels.data(), detail.width, detail.height, false);
    else image_textures().bind(image.image.pixels.data(), image.image.width, image.image.height, enlarged);
    // Whole (real) pixels keep the text sharp.
    const float left = std::round((x - float(image.origin_x)) * scale) / scale,
                top = std::round((y - float(image.origin_y)) * scale) / scale;
    const float right = left + (sharp ? float(detail.width) / scale : float(image.image.width)),
                bottom = top + (sharp ? float(detail.height) / scale : float(image.image.height));
    std::vector<float> vertices;
    const std::array<float, 4> white{1, 1, 1, 1};
    const std::array<float, 3> up{0, 1, 0};
    push(vertices, {left, top, 0}, {0, 0}, white, up, {0, 0});
    push(vertices, {right, top, 0}, {1, 0}, white, up, {0, 0});
    push(vertices, {left, bottom, 0}, {0, 1}, white, up, {0, 0});
    push(vertices, {right, top, 0}, {1, 0}, white, up, {0, 0});
    push(vertices, {right, bottom, 0}, {1, 1}, white, up, {0, 0});
    push(vertices, {left, bottom, 0}, {0, 1}, white, up, {0, 0});
    glBindVertexArray(quad_.vao);
    glBindBuffer(GL_ARRAY_BUFFER, quad_.vbo);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(), GL_DYNAMIC_DRAW);

    // Pixels to clip space, y down (column-major).
    const Mat4 pixels{2.0f / float(width), 0, 0, 0, 0, -2.0f / float(height), 0, 0, 0, 0, -1, 0, -1, 1, 0, 1};
    const auto id = identity();
    glUseProgram(program_);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, pixels.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, id.data());
    set_model(id);
    glUniform1i(u_lit_, 0);
    glUniform1i(u_use_lightmap_, 0);
    glUniform4f(u_tint_, 1, 1, 1, alpha);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    glDisable(GL_DEPTH_TEST);
    glUniform1f(u_alpha_cut_, 0.0f); // review client#9 (3): keep antialiased edges
    glDrawArrays(GL_TRIANGLES, 0, 6);
    glUniform1f(u_alpha_cut_, scene_alpha_cut);
    glEnable(GL_DEPTH_TEST);
}

void MapRenderer::draw_overlay_triangles(const std::vector<std::array<float, 6>>& vertices, int width, int height,
                                         bool additive) {
    if (vertices.empty() || width <= 0 || height <= 0) return;
    std::vector<float> data;
    data.reserve(vertices.size() * 16);
    const std::array<float, 3> up{0, 1, 0};
    for (const auto& v : vertices) push(data, {v[0], v[1], 0}, {0, 0}, {v[2], v[3], v[4], v[5]}, up, {0, 0});
    glBindVertexArray(quad_.vao);
    glBindBuffer(GL_ARRAY_BUFFER, quad_.vbo);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(data.size() * sizeof(float)), data.data(), GL_DYNAMIC_DRAW);
    // Logical pixels to clip space, as draw_overlay_now.
    const Mat4 pixels{2.0f / float(width), 0, 0, 0, 0, -2.0f / float(height), 0, 0, 0, 0, -1, 0, -1, 1, 0, 1};
    const auto id = identity();
    glUseProgram(program_);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, pixels.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, id.data());
    set_model(id);
    glUniform1i(u_lit_, 0);
    glUniform1i(u_use_lightmap_, 0);
    glUniform4f(u_tint_, 1, 1, 1, 1);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, additive ? GL_ONE : GL_ONE_MINUS_SRC_ALPHA);
    glDisable(GL_DEPTH_TEST);
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, white_);
    glUniform1f(u_alpha_cut_, 0.0f); // review client#9 (3), as draw_overlay_now
    glDrawArrays(GL_TRIANGLES, 0, GLsizei(vertices.size()));
    glUniform1f(u_alpha_cut_, scene_alpha_cut);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    glEnable(GL_DEPTH_TEST);
}

namespace {
// D3DBLEND values used by STR keys (roBrowserLegacy StrEffect.js init).
// skill-fx: roBrowserLegacy draws into a drawing buffer without alpha
// (src/Utils/WebGL.js getContext: alpha false), where the destination alpha
// always reads 1. Ours has alpha, and translucent passes (water, sprites)
// leave it under 1; DST_ALPHA then darkened what lies behind an effect into
// dark squares (ef_cd_reparatio over water). So the destination alpha is
// taken as 1: DST_ALPHA is ONE, ONE_MINUS_DST_ALPHA is ZERO, and
// SRC_ALPHA_SATURATE (min(As, 1 - Ad)) is ZERO.
GLenum d3d_blend(std::uint32_t value, GLenum fallback) {
    switch (value) {
    case 1: return GL_ZERO;
    case 2: return GL_ONE;
    case 3: return GL_SRC_COLOR;
    case 4: return GL_ONE_MINUS_SRC_COLOR;
    case 5: return GL_SRC_ALPHA;
    case 6: return GL_ONE_MINUS_SRC_ALPHA;
    case 7: return GL_ONE;  // DST_ALPHA, see above
    case 8: return GL_ZERO; // ONE_MINUS_DST_ALPHA
    case 9: return GL_DST_COLOR;
    case 10: return GL_ONE_MINUS_DST_COLOR;
    case 11: return GL_ZERO; // SRC_ALPHA_SATURATE
    case 14: return GL_CONSTANT_COLOR;
    case 15: return GL_ONE_MINUS_CONSTANT_ALPHA;
    default: return fallback;
    }
}
} // namespace

void MapRenderer::draw_effect(const Mat4& projection, const Mat4& view, Vec3 anchor, const std::string& texture_path,
                              const std::array<std::array<float, 2>, 4>& corners, std::array<float, 4> color,
                              std::uint32_t src_blend, std::uint32_t dst_blend) {
    const auto texture_id = texture(texture_path);
    if (texture_id == white_) return;
    const auto eye = transform(view, {anchor[0], anchor[1], anchor[2], 1});
    const float z = eye[2] + 5.0f;
    std::vector<float> vertices;
    const std::array<float, 3> up{0, 1, 0};
    const auto corner = [&](std::size_t i, std::array<float, 2> uv) {
        push(vertices, {eye[0] + corners[i][0], eye[1] + corners[i][1], z}, uv, color, up, {0, 0});
    };
    // corners: uv (0,0), (1,0), (0,1), (1,1).
    corner(0, {0, 0});
    corner(1, {1, 0});
    corner(2, {0, 1});
    corner(1, {1, 0});
    corner(3, {1, 1});
    corner(2, {0, 1});
    glBindVertexArray(quad_.vao);
    glBindBuffer(GL_ARRAY_BUFFER, quad_.vbo);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(), GL_DYNAMIC_DRAW);
    glUseProgram(program_);
    const auto id = identity();
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, id.data());
    set_model(id);
    glUniform1i(u_lit_, 0);
    glUniform1i(u_use_lightmap_, 0);
    glUniform1i(u_effect_, 1);
    glUniform4f(u_tint_, 1, 1, 1, 1);
    glEnable(GL_BLEND);
    // The framebuffer's alpha is left as it is (d3d_blend takes it as 1).
    gl::glBlendFuncSeparate(d3d_blend(src_blend, GL_SRC_ALPHA), d3d_blend(dst_blend, GL_ONE_MINUS_SRC_ALPHA), GL_ZERO,
                        GL_ONE);
    glDepthMask(GL_FALSE);
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, texture_id);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    glDrawArrays(GL_TRIANGLES, 0, 6);
    glDepthMask(GL_TRUE);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    glUniform1i(u_effect_, 0);
}

void MapRenderer::draw_effect_triangles(const Mat4& projection, const Mat4& view, const std::string& texture_path,
                                        const std::vector<std::array<float, 5>>& corners, std::array<float, 4> color,
                                        int blend, bool repeat_u) {
    draw_effect_triangles_with(projection, view, texture_path, corners, nullptr, color, blend, repeat_u);
}

void MapRenderer::draw_effect_triangles(const Mat4& projection, const Mat4& view, const std::string& texture_path,
                                        const std::vector<std::array<float, 5>>& corners,
                                        const std::vector<std::array<float, 4>>& colors, std::array<float, 4> color,
                                        int blend) {
    draw_effect_triangles_with(projection, view, texture_path, corners, &colors, color, blend, false);
}

void MapRenderer::draw_effect_triangles_with(const Mat4& projection, const Mat4& view, const std::string& texture_path,
                                             const std::vector<std::array<float, 5>>& corners,
                                             const std::vector<std::array<float, 4>>* colors, std::array<float, 4> color,
                                             int blend, bool repeat_u) {
    const auto texture_id = texture(texture_path);
    if (texture_id == white_ || corners.empty()) return;
    std::vector<float> vertices;
    const std::array<float, 3> up{0, 1, 0};
    for (std::size_t i = 0; i < corners.size(); ++i) {
        const auto& c = corners[i];
        auto tint = color;
        if (colors && i < colors->size()) {
            for (std::size_t k = 0; k < 4; ++k) tint[k] *= (*colors)[i][k];
        }
        push(vertices, {c[0], c[1], c[2]}, {c[3], c[4]}, tint, up, {0, 0});
    }
    glBindVertexArray(quad_.vao);
    glBindBuffer(GL_ARRAY_BUFFER, quad_.vbo);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(), GL_DYNAMIC_DRAW);
    glUseProgram(program_);
    const auto id = identity();
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, view.data());
    set_model(id);
    glUniform1i(u_lit_, 0);
    glUniform1i(u_use_lightmap_, 0);
    glUniform1i(u_effect_, 1);
    glUniform4f(u_tint_, 1, 1, 1, 1);
    // Cylinder.js / QuadHorn.js init: 1 ZERO ... 15 SRC_ALPHA_SATURATE;
    // the destination alpha taken as 1 (skill-fx, see d3d_blend).
    static constexpr GLenum factors[16]{GL_ONE_MINUS_SRC_ALPHA, GL_ZERO, GL_ONE, GL_SRC_COLOR,
                                        GL_ONE_MINUS_SRC_COLOR, GL_DST_COLOR, GL_ONE_MINUS_DST_COLOR, GL_SRC_ALPHA,
                                        GL_ONE_MINUS_SRC_ALPHA, GL_ONE, GL_ZERO, GL_CONSTANT_COLOR,
                                        GL_ONE_MINUS_CONSTANT_COLOR, GL_CONSTANT_ALPHA,
                                        GL_ONE_MINUS_CONSTANT_ALPHA, GL_ZERO};
    glEnable(GL_BLEND);
    gl::glBlendFuncSeparate(GL_SRC_ALPHA, factors[blend > 0 && blend < 16 ? blend : 0], GL_ZERO, GL_ONE);
    glDepthMask(GL_FALSE);
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, texture_id);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, repeat_u ? GL_REPEAT : GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    glDrawArrays(GL_TRIANGLES, 0, GLsizei(corners.size()));
    glDepthMask(GL_TRUE);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    glUniform1i(u_effect_, 0);
}

void MapRenderer::draw_signs(const Mat4& projection, const std::vector<SignCorner>& corners,
                             const std::string& texture_key, bool over_all) {
    const auto texture_id = texture(texture_key);
    if (texture_id == white_ || corners.empty()) return;
    std::vector<float> vertices;
    vertices.reserve(corners.size() * 16);
    for (const auto& corner : corners) push(vertices, corner.at, corner.uv, corner.color, {0, 1, 0}, {0, 0});
    glBindVertexArray(quad_.vao);
    glBindBuffer(GL_ARRAY_BUFFER, quad_.vbo);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(), GL_DYNAMIC_DRAW);
    glUseProgram(program_);
    const auto id = identity();
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, id.data());
    set_model(id);
    glUniform1i(u_lit_, 0);
    glUniform1i(u_use_lightmap_, 0);
    glUniform4f(u_tint_, 1, 1, 1, 1);
    glUniform1f(u_alpha_cut_, 0.0f); // they fade out below the scene's cut
    glEnable(GL_BLEND);
    gl::glBlendFuncSeparate(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA, GL_ZERO, GL_ONE); // as draw_effect
    glDepthMask(GL_FALSE);
    if (over_all) glDisable(GL_DEPTH_TEST);
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, texture_id);
    // As the units' sprites: pixels, or smoothed with the option (sprite_filter.hpp).
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, sprite_filter::smooth() ? GL_LINEAR : GL_NEAREST);
    glDrawArrays(GL_TRIANGLES, 0, GLsizei(corners.size()));
    ++stats_.draw_calls;
    glEnable(GL_DEPTH_TEST);
    glDepthMask(GL_TRUE);
    glUniform1f(u_alpha_cut_, scene_alpha_cut);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
}

void MapRenderer::draw_cylinder(const Mat4& projection, const Mat4& view, Vec3 base,
                                const std::string& texture_path, const CylinderPose& pose) {
    if (pose.total_sides <= 0) return;
    const auto& r = pose.rotation;
    const auto point = [&](std::array<float, 3> offset) -> std::array<float, 3> {
        return {base[0] + r[0] * offset[0] + r[1] * offset[1] + r[2] * offset[2],
                base[1] + r[3] * offset[0] + r[4] * offset[1] + r[5] * offset[2],
                base[2] + r[6] * offset[0] + r[7] * offset[1] + r[8] * offset[2]};
    };
    // generateCylinder: ring i at angle i / total, u = i / sides * repeat_x;
    // the bottom ring has v = 1, the top v = 0.
    std::vector<std::array<float, 5>> corners;
    const auto ring = [&](int i, bool top) {
        const float a = float(i) / float(pose.total_sides) * 2 * std::numbers::pi_v<float>;
        const float size = top ? pose.top : pose.bottom;
        const float u = float(i) / float(std::max(1, pose.sides)) * pose.repeat_x;
        const auto at = point({std::sin(a) * size, top ? pose.height : 0.0f, std::cos(a) * size});
        corners.push_back({at[0], at[1], at[2], u, top ? 0.0f : 1.0f});
    };
    for (int i = 0; i < pose.sides; ++i) {
        ring(i, false);
        ring(i, true);
        ring(i + 1, false);
        ring(i, true);
        ring(i + 1, false);
        ring(i + 1, true);
    }
    draw_effect_triangles(projection, view, texture_path, corners, pose.color, pose.blend, pose.repeat_x > 1);
}

void MapRenderer::set_depth_pull(float units) {
    if (units == depth_pull_) return;
    depth_pull_ = units;
    glUseProgram(program_);
    glUniform1f(u_depth_pull_, units);
}

void MapRenderer::draw_billboard(const Mat4& projection, const Mat4& view, Vec3 feet, const ro::RasterImage& image,
                                 float scale, float opacity) {
    if (unit_casts_ && opacity < 1) { // the shadow fades with the body
        auto faded = image;
        for (auto& pixel : faded.image.pixels) pixel[3] = std::uint8_t(float(pixel[3]) * opacity);
        city_->cast_shadow(feet, faded, scale);
    } else if (unit_casts_) {
        city_->cast_shadow(feet, image, scale);
    }
    billboard(projection, view, feet, image, scale, true, opacity);
}

void MapRenderer::draw_shadow(const Mat4& projection, const Mat4& view, Vec3 feet, const ro::RasterImage& image,
                              float scale) {
    // EntityRender.js: the shadow is depth tested but does not write depth.
    billboard(projection, view, feet, image, scale, false, city_drawn_ && city_sky_ ? 0.4f : 1.f);
}

void MapRenderer::billboard(const Mat4& projection, const Mat4& view, Vec3 feet, const ro::RasterImage& image,
                            float scale, bool depth_write, float strength) {
    if (!image.image.width || !image.image.height) return;
    // Build the quad in eye space so it always faces the camera; pull it a few
    // units towards the camera so it does not sink into slopes (the PRD's
    // depth offset).
    const auto eye = transform(view, {feet[0], feet[1], feet[2], 1});
    gl::glActiveTexture(GL_TEXTURE0); // review client#8: not over unit 1's binding
    // smooth58 (sprite_filter.hpp): NEAREST, or LINEAR with the edge colour
    // bled outward and mipmaps when drawn smaller than its texels; picked
    // per draw, so the switch shows on the next frame.
    image_textures().bind(image.image, sprite_filter::choose(sprite_filter::smooth(),
                                                             sprite_filter::pixels_per_texel(
                                                                 scale, projection[5], eye[2],
                                                                 sprite_filter::viewport_height())));
    const float depth_offset = 5.0f;
    const float left = eye[0] - image.origin_x * scale, right = eye[0] + (float(image.image.width) - image.origin_x) * scale;
    const float top = eye[1] + image.origin_y * scale, bottom = eye[1] - (float(image.image.height) - image.origin_y) * scale;
    const float z = eye[2] + depth_offset;
    std::vector<float> vertices;
    const std::array<float, 4> white{1, 1, 1, 1};
    const std::array<float, 3> up{0, 1, 0};
    push(vertices, {left, top, z}, {0, 0}, white, up, {0, 0});
    push(vertices, {right, top, z}, {1, 0}, white, up, {0, 0});
    push(vertices, {left, bottom, z}, {0, 1}, white, up, {0, 0});
    push(vertices, {right, top, z}, {1, 0}, white, up, {0, 0});
    push(vertices, {right, bottom, z}, {1, 1}, white, up, {0, 0});
    push(vertices, {left, bottom, z}, {0, 1}, white, up, {0, 0});
    glBindVertexArray(quad_.vao);
    glBindBuffer(GL_ARRAY_BUFFER, quad_.vbo);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(), GL_DYNAMIC_DRAW);

    glUseProgram(program_);
    const auto id = identity();
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, id.data());
    set_model(id);
    glUniform1i(u_lit_, 0);
    glUniform1i(u_use_lightmap_, 0);
    glUniform4f(u_tint_, unit_light_[0], unit_light_[1], unit_light_[2], strength);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    apply_fog(true);
    if (!depth_write) glDepthMask(GL_FALSE);
    glDrawArrays(GL_TRIANGLES, 0, 6);
    glDepthMask(GL_TRUE);
    apply_fog(false);
}
