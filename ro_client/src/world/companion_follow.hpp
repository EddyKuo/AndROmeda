#pragma once

// The falcon above a hunter and the warg beside a ranger, while rathena's
// OPTION_FALCON 0x10 / OPTION_WUG 0x100000 (src/map/status.hpp) is set.
//
// Ported from rustnarok-client src/actor.rs (MIT OR Apache-2.0): Companion,
// falcon_step, warg_step, companion_sprites, Companion::dive and tick. The
// pictures by job agree with roBrowserLegacy
// src/DB/Jobs/ActorResourcePaths.js (its cases '..._FALCON' and '..._WUG').
//
// Distances are world units (cell_size 5), the steps are per 1/60 s.

#include <cstdint>
#include <map>
#include <optional>
#include <string>
#include <utility>
#include <vector>

namespace companion_follow {

enum class Kind : std::uint8_t { falcon, warg };

// actor.rs falcon_out, warg_out: a warg that is ridden (OPTION_WUGRIDER
// 0x200000) is the owner's body and no unit beside them.
[[nodiscard]] bool out(Kind kind, std::uint32_t option);

struct Art {
    std::string spr, act; // under the GRF, with their endings
    bool operator==(const Art&) const = default;
};
// actor.rs companion_sprites: to be tried in this order.
[[nodiscard]] std::vector<Art> pictures(Kind kind, std::uint32_t job);
// The baby warg's shadow is a body's, the others' twice that; the falcon has none.
[[nodiscard]] float shadow(Kind kind, std::uint32_t job);

// actor.rs FALCON_HEIGHT.
inline constexpr double falcon_height = 25;
// HT_BLITZBEAT (rathena src/map/skill.hpp): its damage sends the falcon at the target.
inline constexpr std::uint16_t blitz_beat = 129;

// Rows of eight directions in the ACT files.
inline constexpr std::size_t idle = 0, walk = 1, hurt = 3, dead = 4;

struct Owner {
    double x = 0, z = 0;
    unsigned direction = 0;
    bool dead = false;
    double raise = 0; // the falcon this much above falcon_height, clear of the name over the head
};
// How far to raise a falcon that hangs over its owner's head, so that its lowest pixel is above the labels there (this
// client's names and health bars are over the head, the original's under the feet). In pixels down the screen:
// falcon_bottom with no raise and label_top; pixels_per_unit: of a world unit straight up, at the owner's distance.
[[nodiscard]] double raise_above(double falcon_bottom, double label_top, double pixels_per_unit);

struct Place {
    double x = 0, z = 0;
    double lift = 0; // above the ground
    unsigned direction = 0;
    std::size_t action = idle;
    double since_ms = 0; // when that action began
    bool still = false;  // hold its first frame (a dive)
};

class Follower {
public:
    // Where it is at now_ms; a new one starts behind its owner.
    const Place& update(std::uint32_t owner_id, Kind kind, const Owner& owner, double now_ms);
    // Blitz Beat: to the target's feet, a tenth of the way each tick, on past
    // it and back. height is the target's ground above the falcon's.
    void dive(std::uint32_t owner_id, double x, double z, double height);
    // Forget those whose owner was not updated since the last sweep.
    void sweep();
    [[nodiscard]] std::size_t size() const { return entries_.size(); }

private:
    struct Dive {
        double x, y, z; // a tick
    };
    struct Entry {
        Place place;
        double stepped_ms = 0; // the steps of following
        double counted_ms = 0; // whole ticks of 16 ms
        unsigned count = 0;
        double height = falcon_height; // where it hangs when it does not dive
        bool arriving = false;
        std::optional<Dive> dive;
        bool seen = false;
    };
    static void tick(Entry& entry);
    static void play(Entry& entry, std::size_t action, double now_ms);
    std::map<std::pair<std::uint32_t, Kind>, Entry> entries_;
};

} // namespace companion_follow
