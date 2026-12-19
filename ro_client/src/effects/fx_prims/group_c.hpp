#pragma once

// fx-proc group c (see the .cpp for the ported rustnarok-client sources):
// soul lights (506, 931), Baby's ribbons (408), Lope (411), Adaptation and
// Eternal Chaos (848, 864), Shrink and Close Confine (599, 602), the tubes of
// Marionette Control, Shadow Form and Soul Unity (395, 819, 1210), Kaute's
// glow (1207, 1208), Soul Change's glow (385), Crescent Elbow's lines (892),
// Great Echo's V (863), Eswhoo's discs (1206) and Xeno Slasher (1082).

#include "effects/fx_proc_types.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <memory>
#include <optional>

namespace fx_proc {

[[nodiscard]] std::unique_ptr<Prim> make_group_c();
// The same, with the draws advance() makes (rustnarok asks rand(n) while it
// runs the shapes; Prim::advance has none, so the group keeps its own).
[[nodiscard]] std::unique_ptr<Prim> make_group_c(std::function<std::uint32_t(std::uint32_t)> advance_rand);

// A status packet (EFST) on or off for `unit`: Marionette Control's tube goes
// with EFST 121, Shadow Form's with 394. Does nothing to a Prim that is not
// group c. rn fx/prims/transcend.rs Transcend::forget_status (line 199).
void group_c_forget_status(Prim& prim, std::uint32_t unit, std::uint16_t status);

namespace group_c {
// Pieces kept public for the tests (rustnarok-client names).

// rn fx/prims.rs flight_direction (line 522): the ground direction (x, z)
// for the heading of (dx, dz), the whole degree before the heading's own.
[[nodiscard]] std::array<float, 2> flight_direction(float dx, float dz);

// rn fx/prims/tanji.rs bearing: whole degrees of (dx, dz), x = cos, z = sin.
[[nodiscard]] int bearing(float dx, float dz);
// rn fx/prims/souls.rs soul_alpha.
[[nodiscard]] float soul_alpha(std::uint32_t n);
// rn fx/prims/petals.rs wander (souls.rs Band::step turns its angles the same way).
[[nodiscard]] std::array<int, 2> wander(int angle, int target, const std::function<std::uint32_t(std::uint32_t)>& rand);
// rn fx/prims/sphere.rs ribbon_alpha.
[[nodiscard]] float ribbon_alpha(std::uint32_t n);
// rn fx/prims/petals.rs mote_alpha, petal_alpha, petal_height.
[[nodiscard]] int mote_alpha(std::uint32_t n);
[[nodiscard]] int petal_alpha(std::uint32_t n);
[[nodiscard]] float petal_height(std::uint32_t n);
// rn fx/prims/songs.rs confine_tint, shrink_glow (whether they show at e), streak_travel.
[[nodiscard]] bool confine_tint(std::uint32_t e);
[[nodiscard]] bool shrink_glow(std::uint32_t e);
[[nodiscard]] float streak_travel(std::uint32_t k);
// rn fx/prims/burst.rs alpha.
[[nodiscard]] float burst_alpha(std::uint32_t n, float start, float step, float max, std::uint32_t fade, std::uint32_t life);
// rn fx/prims/transcend.rs tube_growth, marionette_width, marionette_alpha, shadow_alpha.
[[nodiscard]] float tube_growth(std::uint32_t n);
[[nodiscard]] float marionette_width(std::uint32_t n);
[[nodiscard]] float marionette_alpha(std::uint32_t n);
[[nodiscard]] float shadow_alpha(std::uint32_t n);
// rn fx/prims/sniper.rs line_alpha with Crescent Elbow's rates.
[[nodiscard]] float elbow_alpha(std::uint32_t e);
// rn fx/prims/spears.rs chevron_alpha, orbit, orbit_back.
[[nodiscard]] float chevron_alpha(std::uint32_t n);
[[nodiscard]] Vec3 orbit(std::uint32_t age);
[[nodiscard]] Vec3 orbit_back(std::uint32_t age);
// rn fx/prims/knight.rs slash_distance, slash_alpha.
[[nodiscard]] float slash_distance(std::uint32_t a);
[[nodiscard]] float slash_alpha(int a);

// rn fx/prims/linker.rs Disc (Esma's and Eswhoo's wind discs).
struct DiscElement {
    Vec3 at{};
    float spin = 0;
    int alpha = 0;
    bool dead = false;
};
enum class DiscState { homing, fading, home };
struct Disc {
    int sense = 0; // 0 turns the heading down, 1 up
    int age = 0;
    Vec3 home{};
    int heading = 0;
    DiscState state = DiscState::homing;
    std::array<DiscElement, 4> elements{};
};
[[nodiscard]] Disc make_disc(Vec3 from, int sense);
// One tick; target is where the target stands now (nullopt: gone).
void disc_step(Disc& disc, std::optional<Vec3> target);
} // namespace group_c

} // namespace fx_proc
