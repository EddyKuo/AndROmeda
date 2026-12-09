#pragma once

#include "ro/rsw.hpp"

#include <array>
#include <cstddef>
#include <string>
#include <vector>

// The map's ambient sounds: the RSW's type-3 objects (ro::SceneSound: a WAV,
// a box width x height around a position, a range, a volume and a cycle).
// Ported from rustnarok-client src/ambient.rs (MIT OR Apache-2.0) and its
// call in src/tick.rs (~59): every source plays its WAV once a cycle, heard
// from the point of its box nearest the hero, at full volume within a sixth
// of its range, fading as (range / 6) / distance beyond, silent from the range
// on. roBrowserLegacy src/Renderer/Map/Sounds.js (GPL, behaviour only) does
// the same with a point source and no fade. No GL, no SDL: the caller plays
// what update() returns through Audio::play_result.
class AmbientSounds {
public:
    // A source in this project's world units (X east, Z north, the map
    // centred as map_model_transform does; see map_effects.cpp).
    struct Source {
        std::string file;            // under data/wav/ (Audio::path)
        std::array<float, 2> center; // world X, Z
        std::array<float, 2> size;   // box width along X, height along Z
        float volume = 0, range = 0;
        double cycle_ms = 0;
        double last_ms = 0;
        bool played = false; // last_ms is set
    };
    struct Play {
        std::size_t index; // into sources()
        std::string file;
        float distance; // world units from the box's nearest point
        float volume;   // loudness * the source's volume (0: a silent play that restarts the cycle)
    };
    struct Changes {
        bool reset = false;             // a new map: the old map's sources are gone
        std::vector<std::string> stop;  // files the old map had started (to stop on reset)
        std::vector<Play> plays;        // due now
    };

    // rustnarok ambient.rs BEYOND_RANGE: how far past its range a source
    // still keeps time (a play there is silent but restarts the cycle).
    static constexpr float beyond_range = 75;
    // rustnarok map.rs read: an RSW before 2.0 stores no cycle; 4 seconds.
    static constexpr double default_cycle_ms = 4000;

    // The sources of `scene`, placed with half the map (world units).
    [[nodiscard]] static std::vector<Source> place(const ro::Scene& scene, float half_x, float half_z);
    // ambient.rs nearest: the point of a `size` box around `center` nearest
    // `at` (`at` itself when inside the box).
    [[nodiscard]] static std::array<float, 2> nearest(std::array<float, 2> center, std::array<float, 2> size,
                                                      std::array<float, 2> at);
    // ambient.rs loudness: 1 within trunc(range / 6), that over the distance
    // beyond, 0 from the range on.
    [[nodiscard]] static float loudness(float distance, float range);

    // name is the map's (a new scene or name starts over and asks to stop
    // what the old map started); hero is the hero's feet (world X, Z).
    Changes update(const ro::Scene& scene, const std::string& name, float half_x, float half_z,
                   std::array<float, 2> hero, double now_ms);
    // ambient.rs Ambient::due: the plays due at now_ms for a listener at
    // `hero`. A source with no width is skipped, one farther than its range
    // + beyond_range waits; the first play comes at once, then one per cycle
    // (strictly more than cycle_ms after the last).
    std::vector<Play> due(std::array<float, 2> hero, double now_ms);

    [[nodiscard]] const std::vector<Source>& sources() const { return sources_; }

private:
    const ro::Scene* scene_ = nullptr;
    std::string name_;
    std::vector<Source> sources_;
    std::vector<std::string> started_; // files played on this map (unique)
};
