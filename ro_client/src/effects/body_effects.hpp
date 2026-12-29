#pragma once

#include "world/scene_clock.hpp"
#include "render/math.hpp"
#include "world/second_body.hpp"

#include "ro/sprite_raster.hpp"

#include <SDL3/SDL_opengl.h>

#include <array>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <random>
#include <set>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

// What effects do to a unit's own body (roBrowserLegacy):
//  - the FUNC rows of src/DB/Effects/EffectTable.js that change the entity
//    instead of drawing ("Body" rows, arg = the effect key): its colour
//    (_flashColor), its halo (_enableHalo, EntityRender.js renderSecondBody),
//    after-images (_enableTrail), size (xSize / ySize) and facing
//    (entity.direction), one JS function each, translated in body_effects.cpp;
//  - the marks of src/Renderer/Effects/CasterMarks.js: the body drawn adding
//    light, its glow copy and its split images (EntityRender.js
//    renderCasterMarks); the colour stays in func_effects.cpp;
//  - which units carry the level 99 aura (src/Renderer/Entity/EntityAura.js)
//    and how many Warlock spheres (src/Engine/MapEngine/Entity.js
//    updateWarlockSpheres).
//
// Times are ms. The extra copies are drawn with a small program of their own:
// camera-facing quads like MapRenderer::draw_billboard.
class BodyEffects {
public:
    // review client#25: owns GL objects (program, vao, vbo, texture).
    BodyEffects() = default;
    ~BodyEffects();
    BodyEffects(const BodyEffects&) = delete;
    BodyEffects& operator=(const BodyEffects&) = delete;

    // A "Body" row starts on unit (other: the row works on the effect's
    // otherAID, effect 217's second row). duration_ms is EF_Init_Par
    // duration (effect 166). Returns how long the play lasts, for the
    // effect's wait play.
    double spawn(std::string_view arg, std::uint32_t unit, std::uint32_t other, double duration_ms, double now_ms);
    // --trace: print each after-image snapshot taken (blur type, unit).
    bool trace = false;
    // CasterMarks.js: effect 934, 2373 or 502 on unit for `frames` ticks.
    void spawn_marks(std::uint32_t unit, int effect, int frames, double now_ms);

    // The unit's _flashColor this frame (rgba; nothing when white): casting
    // is whether the unit is casting (effects 339_beforecast and 805 end
    // with the cast).
    [[nodiscard]] std::optional<std::array<float, 4>> color(std::uint32_t unit, bool casting, double now_ms);
    // How many directions to add to the unit's facing (effects 122, 501, 775,
    // ef_moonslasher, ef_windmill); `direction` is its facing without them.
    // A turn left over at the end stays until the facing changes.
    [[nodiscard]] unsigned turn(std::uint32_t unit, unsigned direction, double now_ms);
    // The unit's size factor (xSize / 5, effects 420-423).
    [[nodiscard]] float size(std::uint32_t unit, double now_ms) const;

    struct Sprite {
        const ro::RasterImage& image; // the composed sprite before its tint
        Vec3 feet;                    // world units
        float scale = 1;              // world units per sprite pixel
        std::array<float, 4> tint{1, 1, 1, 1}; // the body's colour (effectColor)
        bool walking = false;
        // Blur type 5 snapshots while attacking (EntityRender.js renderSecondBody).
        bool attacking = false;
        // The EFST on the unit (second_body.hpp: ASSUMPTIO halo, status
        // after-images); may be null.
        const std::set<std::uint32_t>* statuses = nullptr;
        std::optional<int> blur_test; // --blur-test: after-images of this blur type
        unsigned direction = 0;       // status-fx: the body's facing (0 south), for Kagemusya's copies
    };
    // The copies drawn before the body: halo (an effect row's, or ASSUMPTIO),
    // after-images (EF_MAKEBLUR's or a status's, blur types 1, 3, 4, 5), glow
    // copy and split images.
    void draw_before(std::uint32_t unit, const Sprite& sprite, const Mat4& projection, const Mat4& view,
                     double now_ms);
    // CasterMarks.js added body: draws the (tinted) body adding light and
    // returns true; false when the body is drawn the usual way.
    bool draw_added(std::uint32_t unit, const Sprite& sprite, const Mat4& projection, const Mat4& view,
                    double now_ms);
    // Whether draw_added will draw this unit now.
    [[nodiscard]] bool adds(std::uint32_t unit, double now_ms) { return unit && marks(unit, now_ms).add; }

    // Units for the aura and the spheres, every frame.
    struct Unit {
        std::uint32_t id = 0;
        int level = 0;        // clevel
        bool visible = true;  // EntityState.js isVisible
        bool dead = false;    // a non-player that died (Entity.js VT.DEAD)
        int spheres = 0;      // EFST_SUMMON1..5 on it
    };
    // The effects to start (unit, effect key) for units that now qualify:
    // aura preference 0 none, 1 EF_LEVEL99_3 only, 2 all three (Preferences
    // Map.js aura, default 1); temporary_warlock_sphere while any sphere.
    std::vector<std::pair<std::uint32_t, std::string>> track(const std::vector<Unit>& units, int aura);
    // The status the endless events of track carry, and whether one is still
    // on its owner (the effect loop drops it otherwise).
    static constexpr std::uint32_t aura_status = 0x7fff0001, sphere_status = 0x7fff0002;
    [[nodiscard]] static bool tracks(std::uint32_t status) { return status == aura_status || status == sphere_status; }
    [[nodiscard]] bool tracked(std::uint32_t unit, std::uint32_t status) const;
    // Spheres round the unit (WarlockSphere.js draws one per summon).
    [[nodiscard]] int spheres(std::uint32_t unit) const;
    // What is left on units that are not there any more: trails hold up to a dozen pictures each.
    void forget(const std::function<bool(std::uint32_t)>& gone) {
        std::erase_if(halo_, gone);
        for (auto* of : {&auras_, &spheres_}) std::erase_if(*of, [&](const auto& entry) { return gone(entry.first); });
        std::erase_if(sizes_, [&](const auto& entry) { return gone(entry.first); });
        std::erase_if(trails_, [&](const auto& entry) { return gone(entry.first); });
        std::erase_if(ghosts_, [&](const auto& entry) { return gone(entry.first); });
    }
    void clear() { // everything at once
        plays_.clear(), halo_.clear(), turns_.clear(), sizes_.clear(), trails_.clear(), ghosts_.clear(), marks_.clear();
        auras_.clear(), spheres_.clear();
    }

private:
    struct Play {
        std::uint32_t unit = 0;
        std::string key;
        double start_ms = 0, duration_ms = 0;
        bool seen_casting = false;
    };
    struct State {
        std::optional<std::array<float, 4>> color;
        bool halo = false, done = false;
    };
    State state(Play& play, bool casting, double age_ms);
    std::vector<Play> plays_;
    std::set<std::uint32_t> halo_; // units with the halo on (set by color)

    struct Turn {
        std::uint32_t unit = 0;
        std::string key;
        double start_ms = 0;
        std::optional<unsigned> base; // the facing it started from
    };
    std::vector<Turn> turns_;
    struct Size {
        float from = 5, to = 5;
        double start_ms = 0, duration_ms = 0;
    };
    std::map<std::uint32_t, Size> sizes_;
    struct Trail {
        double until_ms = 0, last_ms = -1e9;
        struct Snapshot {
            ro::RasterImage image;
            Vec3 feet;
            float scale;
            std::array<float, 4> tint;
            double at_ms;
        };
        std::vector<Snapshot> snapshots; // newest first
    };
    std::map<std::uint32_t, Trail> trails_;
    // status-fx: Kagemusya's and Warg Dash's copies (second_body.hpp ghosts).
    struct Ghosts {
        struct Copy {
            ro::RasterImage image;
            Vec3 feet;
            float scale;
            second_body::Ghost kind;
            double at_ms;
        };
        std::vector<Copy> copies; // oldest first
        std::map<second_body::Ghost, double> clock; // each kind's last whole tick
    };
    std::map<std::uint32_t, Ghosts> ghosts_;
    struct Marks {
        std::uint32_t unit = 0;
        int effect = 0, frames = 0;
        double start_ms = 0;
    };
    std::vector<Marks> marks_;
    struct MarkState {
        bool add = false, glow = false;
        int split = -1; // the split images' age, or -1
    };
    MarkState marks(std::uint32_t unit, double now_ms);

    std::map<std::uint32_t, int> auras_;   // units with the aura: the preference it was loaded with
    std::map<std::uint32_t, int> spheres_; // units with spheres: how many

    std::mt19937 random_{client::scene_clock::seed()};

    // Drawing.
    struct Quad {
        const ro::RasterImage* image;
        Vec3 feet;
        float scale;
        float grow_x = 1, grow_y = 1;     // about the sprite's middle
        float shift_x = 0, shift_y = 0;   // sprite pixels (right, down)
        std::array<float, 4> color{1, 1, 1, 1};
        bool additive = false;
        float depth = 0;                  // eye-space pull (+ toward the camera)
    };
    void draw(const Quad& quad, const Mat4& projection, const Mat4& view);
    void ensure_program();
    GLuint program_ = 0, vao_ = 0, vbo_ = 0;
    GLint u_projection_ = -1, u_color_ = -1, u_texture_ = -1;
};
