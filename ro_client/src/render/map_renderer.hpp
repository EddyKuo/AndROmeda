#pragma once

#include "app/hd_pack.hpp"
#include "render/map_city.hpp"
#include "render/map_fog.hpp"
#include "render/map_occluder_fade.hpp"
#include "render/map_water.hpp"
#include "render/math.hpp"
#include "render/sprite_filter.hpp" // smooth58
#include "world/line_of_sight.hpp"

#include "ro/map_scene.hpp"
#include "ro/sprite_raster.hpp"

#include <SDL3/SDL_opengl.h>

#include <array>
#include <cstdint>
#include <memory>
#include <optional>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <vector>

namespace unit_model {
struct Prepared;
struct Part;
}

// Draws a loaded ro::MapScene with OpenGL 3.3: GND terrain with the baked
// lightmap, RSM models (animated ones re-posed on the map clock), animated
// water, per-map fog, and camera-facing billboards. World space is ro_core's terrain space
// (X east, Y up, Z north, RO world units; one GAT cell is 5 units).
class MapRenderer {
public:
    // Floats per vertex of every mesh upload() makes (map_renderer.cpp):
    // position 3, uv 2, colour 4, normal 3, lightmap uv 2, tile colour uv 2.
    static constexpr int vertex_floats = 16;
    MapRenderer(const ro::Vfs& files, const ro::MapScene& map);
    ~MapRenderer();
    MapRenderer(const MapRenderer&) = delete;
    MapRenderer& operator=(const MapRenderer&) = delete;

    // view_projection maps world space to clip space; view maps world to eye space.
    // Terrain and models; water is drawn separately by draw_water.
    void draw(const Mat4& projection, const Mat4& view);
    // Water, after the billboards so their parts under the surface are
    // covered (roBrowserLegacy MapRenderer.js renders it after the entities).
    void draw_water(const Mat4& projection, const Mat4& view);
    // Map clock for model and water animation, in milliseconds.
    void advance(double ms) {
        time_ms_ += ms;
        steady_ms_ += ms;
    }
    void set_time(double ms) { time_ms_ = ms; }
    [[nodiscard]] double time_ms() const { return time_ms_; }
    // Fog from fogparametertable.txt (roBrowserLegacy MapPreferences.fog,
    // toggled with /fog there); on by default when the map has an entry.
    void set_map_fog(std::optional<MapFog> fog) { fog_ = fog; }
    void set_fog_enabled(bool on) { fog_enabled_ = on; }
    // entity-fx: GraphicsOption occluderFadeOpacity / occluderFadeRadius (cells).
    void set_occluder_look(float opacity, float radius_cells) {
        occluder_.opacity = opacity;
        occluder_.radius = radius_cells * 5;
    }
    // entity-fx: GraphicsOption pixelPerfectSprites off filters sprites LINEAR (EntityComposer.js).
    void set_sprite_smooth(bool smooth) { sprite_filter::set_smooth(smooth); } // smooth58: every sprite path reads it
    // The fog as drawn (with set_fog_shift).
    [[nodiscard]] std::optional<MapFog> fog() const;
    // hd2d phase 2: fog as if each fragment were `eye_units` further from
    // the eye: a wider view brings the camera closer (camera_rig.hpp
    // framed_distance) and the map's fog would thin out; with the shift it
    // stays where the classic camera has it. 0: as before.
    void set_fog_shift(float eye_units) { fog_shift_ = eye_units; }
    // See-through models between the camera and focus (the followed unit's
    // feet); map_occluder_fade.hpp. The alpha setting needs draw_faded after
    // the billboards and the water.
    void set_occluder_fade(OccluderFadeSetting setting, Vec3 focus) {
        occluder_.setting = setting;
        occluder_.set_targets({focus});
    }
    // hd2d: several points at once (up to OccluderFade::max_targets, e.g.
    // the hero and the NPC of a dialog close-up, feet and head each); the
    // first is `focus`. set_occluder_fade resets it to the one focus.
    void set_occluder_targets(OccluderFadeSetting setting, const std::vector<Vec3>& targets) {
        occluder_.setting = setting;
        occluder_.set_targets(targets);
    }
    // hd2d: the placed models' triangles (line_of_sight.hpp).
    [[nodiscard]] const line_of_sight::Scene& line_of_sight() const { return line_of_sight_; }
    void draw_faded(const Mat4& projection, const Mat4& view);
    // map_city.hpp: the map's remade 3D city, drawn in place of the terrain,
    // models and water while it is switched on and its file is read.
    void set_city(const std::filesystem::path& file) { city_ = std::make_unique<MapCity>(file); }
    void set_city_enabled(bool on) { city_on_ = on; }
    // The time of day and weather over the city (city_sky.hpp); it must last
    // until the next call. Null: none.
    void set_city_sky(const ro_city::Sky* sky) { city_sky_ = sky; }
    // The light at this place on the sprites and unit models drawn from now
    // on, so that they fit a dark city; nullopt: as they are.
    // `casts`: they throw the sun's shadow too, in the next frame: the
    // shadows are drawn with the city, before the units of this one.
    void light_units_at(const std::optional<Vec3>& place, bool casts = false) {
        unit_casts_ = place && casts && city_drawn_;
        unit_light_ = place && city_drawn_ && city_sky_ ? city_->light_on(*place) : Vec3{1, 1, 1};
    }
    // The light of the town's sky now, high over a place; 1 where no town is drawn.
    [[nodiscard]] Vec3 sky_light(const Vec3& place) const {
        return city_drawn_ && city_sky_ ? city_->light_on({place[0], place[1] + 300, place[2]}) : Vec3{1, 1, 1};
    }
    [[nodiscard]] bool has_city() const { return city_ != nullptr; }
    [[nodiscard]] bool city_drawn() const { return city_drawn_; } // by the last draw()
    [[nodiscard]] const OccluderFade& occluder_fade() const { return occluder_; }
    // A unit's ground shadow (data/sprite/shadow.spr): like draw_billboard
    // but without depth writes, so the unit drawn next stays on top.
    // Fainter in a remade city with a sun, whose shadow tells the hour.
    void draw_shadow(const Mat4& projection, const Mat4& view, Vec3 feet, const ro::RasterImage& image, float scale);
    // Character sprite, origin at the feet; scale is world units per sprite pixel.
    // render-gaps (effect_order.hpp): later draws write their depth this many
    // world units nearer the camera (0: as drawn). Stays until set again.
    void set_depth_pull(float units);
    // opacity: of the whole picture, on top of its pixels' own.
    void draw_billboard(const Mat4& projection, const Mat4& view, Vec3 feet, const ro::RasterImage& image,
                        float scale, float opacity = 1);

    // One effect quad facing the camera: corners are offsets from the anchor
    // in eye space (world units, x right, y up) for uv (0,0), (1,0), (0,1),
    // (1,1); blends are D3DBLEND values (STR keys). Does not write depth.
    void draw_effect(const Mat4& projection, const Mat4& view, Vec3 anchor, const std::string& texture_path,
                     const std::array<std::array<float, 2>, 4>& corners, std::array<float, 4> color,
                     std::uint32_t src_blend, std::uint32_t dst_blend);

    // An effect cylinder (roBrowserLegacy Cylinder.js) standing on base in
    // world units: rings of radius bottom (at base) and top (height above),
    // turned by rotation (row-major 3x3, applied to offsets from base).
    // blend is the row's blendMode (destination factor; source is SRC_ALPHA).
    struct CylinderPose {
        float bottom = 0, top = 0, height = 0, repeat_x = 1;
        std::array<float, 9> rotation{1, 0, 0, 0, 1, 0, 0, 0, 1};
        int total_sides = 20, sides = 20, blend = 0;
        std::array<float, 4> color{1, 1, 1, 1};
    };
    void draw_cylinder(const Mat4& projection, const Mat4& view, Vec3 base, const std::string& texture_path,
                       const CylinderPose& pose);
    // Effect triangles in world space (x, y, z, u, v per corner), with the
    // Cylinder.js blendMode numbering; no depth writes.
    void draw_effect_triangles(const Mat4& projection, const Mat4& view, const std::string& texture_path,
                               const std::vector<std::array<float, 5>>& corners, std::array<float, 4> color,
                               int blend, bool repeat_u = false);
    // fx-rest: the same with a colour per corner (times color), for the
    // effects drawn in code that tint each vertex (fx_proc::Mesh::colors).
    void draw_effect_triangles(const Mat4& projection, const Mat4& view, const std::string& texture_path,
                               const std::vector<std::array<float, 5>>& corners,
                               const std::vector<std::array<float, 4>>& colors, std::array<float, 4> color, int blend);

    // Triangles in eye space with a colour per corner (the numbers over the
    // units, all in one call): unlit, no fog, no depth written; over walls and
    // the ground when over_all.
    struct SignCorner {
        std::array<float, 3> at;
        std::array<float, 2> uv;
        std::array<float, 4> color;
    };
    void draw_signs(const Mat4& projection, const std::vector<SignCorner>& corners, const std::string& texture_key,
                    bool over_all);

    // An RSM effect model's triangles in world space (x, y, z, u, v per
    // corner) with one texture (map_effect_model.cpp, after RsmEffect.js):
    // unlit, alpha-blended by alpha, depth tested and written, map fog.
    void draw_effect_model(const Mat4& projection, const Mat4& view, const std::string& texture_path,
                           const std::vector<std::array<float, 5>>& corners, float alpha);

    // A unit's Granny model (map_unit_model.cpp, 318-gr2.md): parts (the
    // model's triangles as unit_model::animate posed them, textured from
    // model) turned to rot_degrees (0 south, 90 east), standing at feet, lit
    // by the map's light as the RSM models are, depth tested and written, map
    // fog; tint multiplies colour and alpha.
    void draw_unit_model(const Mat4& projection, const Mat4& view, const unit_model::Prepared& model,
                         const std::vector<unit_model::Part>& parts, Vec3 feet, float rot_degrees,
                         std::array<float, 4> tint);

    // A texture made in memory (an effect sprite frame), registered under key
    // so draw_effect can use key as its texture path. Kept until exit.
    void add_texture(const std::string& key, const ro::TextureImage& image);
    [[nodiscard]] bool has_texture(const std::string& key) const { return textures_.contains(key); }
    GLuint texture(const std::string& path);
    // review client#33: true for the white fallback texture() gives for a
    // missing or unreadable file (shared, so callers must not change it).
    [[nodiscard]] bool is_fallback(GLuint id) const { return id == white_; }
    // skill-fx: print each texture texture() cannot load (--trace), once.
    bool trace_missing = false;
    // control (docs/2-dev/21-client/215-mcp-checklist.md MCP-05): told of each texture texture() cannot load, once.
    std::function<void(const std::string& path, const std::string& why)> on_missing;
    // --no-models: leave out the map's RSM models (trees, houses), so skill
    // sweep screenshots show the units under them.
    bool hide_models = false;

    // A screen-space image (labels): its origin lands on pixel (x, y) of a
    // width x height viewport, top-left origin, drawn over everything. alpha
    // fades it, but not a window's while the windows are recorded.
    void draw_overlay(const ro::RasterImage& image, float x, float y, int width, int height, float alpha = 1);
    // ui-finish: draw_overlay without the window recorder and the cursor
    // probe (window_stack.hpp flush).
    void draw_overlay_now(const ro::RasterImage& image, float x, float y, int width, int height, float alpha = 1);
    // window-chrome: screen-space triangles with a colour per vertex
    // (x, y, r, g, b, a each, logical pixels), added light when `additive`.
    void draw_overlay_triangles(const std::vector<std::array<float, 6>>& vertices, int width, int height,
                                bool additive);

    struct Stats {
        std::size_t terrain_triangles = 0, model_triangles = 0, placements = 0, draw_calls = 0;
        std::size_t missing_textures = 0;
        std::size_t animated_models = 0, water_regions = 0;
        std::size_t hd_textures = 0; // hd_pack.hpp: textures taken from the HD layer
        // Video memory of the map, model and effect textures cached here
        // (RGBA8 with mipmaps, hd_pack::rgba_bytes); not the lightmap or water.
        std::size_t texture_bytes = 0;
    };
    [[nodiscard]] const Stats& stats() const { return stats_; }
    // hd_pack.hpp: this map reads from the HD layer (loaded or switched with it on).
    [[nodiscard]] bool uses_hd_pack() const { return hd_files_ != nullptr; }
    [[nodiscard]] const ro::Vfs* hd_layer() const { return hd_files_; }
    // hd_pack.hpp: the settings switch while the map is shown (user request
    // 2026-12-09). Reads the map's file-read textures again from `layer`
    // (hd_pack::active(): the pack, or null for the originals) on worker
    // threads, uploads each here and frees the one it replaces at once, so
    // only a few textures of the new set are held beside the old one; the
    // terrain and model batches are pointed at the new ids, the water
    // textures are dropped and read again as they are drawn. A path the new
    // source has nothing for (or cannot read) keeps its texture. Units,
    // effects, camera and fog are not touched.
    struct HdSwitch {
        std::size_t read = 0;     // paths asked for
        std::size_t replaced = 0; // textures swapped
        double ms = 0;            // wall time of the switch
    };
    HdSwitch switch_hd_layer(const ro::Vfs* layer);

    // The RSW light and the light environment the terrain and model shaders
    // multiply by (env = 1 - (1 - diffuse) * (1 - ambient), MapRenderer.js);
    // night.hpp moves env for the night tint.
    [[nodiscard]] Vec3 light_diffuse() const { return diffuse_; }
    [[nodiscard]] Vec3 light_ambient() const { return ambient_; }
    // hd2d phase 2 (weather/ambient.hpp): towards the light, Y up.
    [[nodiscard]] Vec3 light_direction() const { return light_dir_; }
    void set_light_env(Vec3 env) { env_ = env; }

private:
    void draw_effect_triangles_with(const Mat4& projection, const Mat4& view, const std::string& texture_path,
                                    const std::vector<std::array<float, 5>>& corners,
                                    const std::vector<std::array<float, 4>>* colors, std::array<float, 4> color,
                                    int blend, bool repeat_u);
    struct Batch {
        GLuint texture;
        GLint first;
        GLsizei count;
    };
    struct Mesh {
        GLuint vao = 0, vbo = 0;
        std::vector<Batch> batches;
    };
    struct Instance {
        std::size_t mesh;
        Mat4 model;
    };

    // One RSM model posed at time_ms (map_model_animation.cpp).
    struct AnimatedModel {
        std::size_t mesh, asset;
        double frame_ms; // re-pose interval
        long long step = -1;
    };
    void build_model(std::size_t asset, double time_ms, std::vector<float>& vertices, std::vector<Batch>& batches);
    void update_animated_models();
    void billboard(const Mat4& projection, const Mat4& view, Vec3 feet, const ro::RasterImage& image, float scale,
                   bool depth_write, float strength = 1);
    void apply_fog(bool on);
    // u_model and its normal matrix (review client#9 (1)); program_ in use.
    void set_model(const Mat4& model);
    void apply_occluder(int mode, float radius = -1); // -1: the set fade radius (entity-fx)
    void draw_models();

    void init(const ro::MapScene& map);
    // hd_pack.hpp: decodes the map's ground and model textures from the HD
    // layer on worker threads and uploads them here, before init() asks
    // for them one by one.
    void preload_hd_textures(const ro::MapScene& map);
    // The same for the map's own files, after the HD layer.
    void preload_original_textures(const ro::MapScene& map);
    [[nodiscard]] std::vector<std::string> textures_to_load(const ro::MapScene& map) const; // not in textures_ yet
    void set_hd_cutoff(); // hd_cutoff_ for the current framebuffer (hd_pack::coverage_cutoff)
    void release(); // frees every GL object; safe on a half-built renderer
    Mesh upload(const std::vector<float>& vertices, std::vector<Batch> batches, GLenum usage);
    void draw_mesh(const Mesh& mesh);

    const ro::Vfs& files_;
    // hd_pack.hpp: the HD layer as it was when this map was loaded (null: off).
    const ro::Vfs* hd_files_ = hd_pack::active();
    const ro::MapScene& map_;
    GLuint program_ = 0, white_ = 0, lightmap_ = 0, tile_color_ = 0;
    GLint u_tile_color_ = -1, u_use_tile_color_ = -1, u_coverage_ = -1;
    GLint u_projection_, u_view_, u_model_, u_texture_, u_lightmap_, u_use_lightmap_, u_lit_, u_light_dir_,
        u_diffuse_, u_ambient_, u_env_, u_tint_, u_effect_, u_alpha_cut_ = -1, u_normal_ = -1, u_depth_pull_, u_fog_use_, u_fog_near_, u_fog_far_, u_fog_color_,
        u_occluder_mode_, u_occluder_eye_, u_occluder_focus_, u_occluder_radius_, u_occluder_opacity_,
        u_occluder_strength_, u_occluder_count_ = -1;
    std::unordered_map<std::string, GLuint> textures_;
    // Paths preload_hd_textures() found nothing usable for in the HD layer:
    // texture() reads the map's own file for them without asking again.
    std::unordered_set<std::string> hd_skip_;
    // Where each texture read from a file came from (switch_hd_layer).
    std::unordered_map<std::string, hd_pack::Loaded> loaded_;
    float hd_cutoff_ = hd_pack::coverage_centre; // hd_pack::coverage_cutoff, set when the map is built
    Mesh terrain_, quad_;
    std::vector<Mesh> models_;
    std::vector<AnimatedModel> animated_;
    std::unique_ptr<MapWater> water_;
    std::unique_ptr<MapCity> city_;
    const ro_city::Sky* city_sky_ = nullptr;
    bool unit_casts_ = false;
    Vec3 unit_light_{1, 1, 1};
    bool city_on_ = true, city_drawn_ = false;
    MapCity::View city_view(const Mat4& projection, const Mat4& view) const;
    std::optional<MapFog> fog_;
    bool fog_enabled_ = true;
    float fog_shift_ = 0; // hd2d phase 2: set_fog_shift
    float depth_pull_ = 0; // set_depth_pull
    double time_ms_ = 0, steady_ms_ = 0;
    OccluderFade occluder_;
    std::vector<Instance> instances_;
    line_of_sight::Scene line_of_sight_; // hd2d
    Vec3 light_dir_{}, diffuse_{}, ambient_{}, env_{};
    Stats stats_;
};
