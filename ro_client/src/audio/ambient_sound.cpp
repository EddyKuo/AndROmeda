// RSW ambient sounds, ported from rustnarok-client src/ambient.rs (MIT OR
// Apache-2.0; see ambient_sound.hpp).
#include "audio/ambient_sound.hpp"

#include "ro/grf.hpp"

#include <algorithm>
#include <cmath>

std::vector<AmbientSounds::Source> AmbientSounds::place(const ro::Scene& scene, float half_x, float half_z) {
    std::vector<Source> sources;
    sources.reserve(scene.sounds.size());
    for (const auto& sound : scene.sounds) {
        // ambient.rs Source::placed: position from the map's centre moved by
        // half the map (X, Z as map_effects.cpp places the RSW's effects);
        // the cycle in seconds, negative read as 0.
        const double cycle_s = sound.cycle ? std::max(0.0, double(*sound.cycle)) : default_cycle_ms / 1000;
        // The name is stored CP949 (as model names, map_scene.cpp); Audio
        // reads data/wav/{name} through the UTF-8 file system.
        sources.push_back({ro::decode_legacy_path(sound.file),
                           {sound.position[0] + half_x, sound.position[2] + half_z},
                           {float(sound.width), float(sound.height)},
                           sound.gain,
                           sound.range,
                           cycle_s * 1000});
    }
    return sources;
}

std::array<float, 2> AmbientSounds::nearest(std::array<float, 2> center, std::array<float, 2> size,
                                            std::array<float, 2> at) {
    std::array<float, 2> point{};
    for (int axis = 0; axis < 2; ++axis) {
        const float half = size[axis] / 2;
        point[axis] = std::clamp(at[axis], center[axis] - std::abs(half), center[axis] + std::abs(half));
    }
    return point;
}

float AmbientSounds::loudness(float distance, float range) {
    const float near = std::trunc(range / 6);
    if (distance >= range) return 0;
    if (distance <= near) return 1;
    return near / distance;
}

std::vector<AmbientSounds::Play> AmbientSounds::due(std::array<float, 2> hero, double now_ms) {
    std::vector<Play> plays;
    for (std::size_t i = 0; i < sources_.size(); ++i) {
        auto& source = sources_[i];
        if (source.size[0] == 0) continue;
        const auto at = nearest(source.center, source.size, hero);
        const float distance = std::hypot(hero[0] - at[0], hero[1] - at[1]);
        if (distance > source.range + beyond_range) continue;
        if (source.played && now_ms - source.last_ms <= source.cycle_ms) continue;
        source.played = true;
        source.last_ms = now_ms;
        plays.push_back({i, source.file, distance, loudness(distance, source.range) * source.volume});
    }
    return plays;
}

AmbientSounds::Changes AmbientSounds::update(const ro::Scene& scene, const std::string& name, float half_x,
                                             float half_z, std::array<float, 2> hero, double now_ms) {
    Changes changes;
    if (scene_ != &scene || name_ != name) {
        // A map change drops every source (korangar-audio lib.rs
        // clear_ambient_sound) and stops what the old map was playing.
        changes.reset = true;
        changes.stop = std::move(started_);
        started_.clear();
        scene_ = &scene;
        name_ = name;
        sources_ = place(scene, half_x, half_z);
    }
    changes.plays = due(hero, now_ms);
    for (const auto& play : changes.plays) {
        if (std::ranges::find(started_, play.file) == started_.end()) started_.push_back(play.file);
    }
    return changes;
}
