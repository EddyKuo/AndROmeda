#pragma once

#include "ro_city/city.hpp"

#include <algorithm>
#include <array>
#include <string_view>
#include <vector>

// How the town's lamps light what lies round them. The shaders
// (src/shader_parts.hpp lamp_falloff, lamp_kind) use the same numbers;
// Renderer::light_on() and the tests use these.
namespace ro_city {

// The light of a lamp at a distance: the inverse square of the distance, as
// light spreads, softened within the lamp's own size so that it stays finite
// at the glass, and brought smoothly to nothing at its reach so that each lamp
// lights a bounded part of the town (the window of Karis, "Real Shading in
// Unreal Engine 4", 2013). 1 at the lamp itself.
[[nodiscard]] inline float lamp_falloff(float distance_squared, float reach, float size) {
    const float x = distance_squared / (reach * reach);
    const float window = std::clamp(1 - x * x, 0.f, 1.f);
    return size * size / (distance_squared + size * size) * window * window;
}

// A street lamp's hood and the rim of its glass send most of its light down:
// full straight under it, a tenth sideways. `down`: the cosine of the angle
// between straight down and the way from the lamp to the point. Only lamps
// behind glass; a flame and a window shine all round.
[[nodiscard]] inline float lamp_cone(float down) {
    const float t = std::clamp((down - 0.55f) / (0.95f - 0.55f), 0.f, 1.f);
    return 0.1f + 0.9f * t * t * (3 - 2 * t);
}

// What kind of light the shaders see in a lamp's second texel (w).
enum class LampKind { window = 0, flame = 1, tinted = 2, glass = 3, paper_window = 4, lantern = 5, coals = 6, candle = 7 };
[[nodiscard]] inline LampKind kind_of(const Lamp& lamp) {
    using enum Lamp::Source;
    if (lamp.tint) return LampKind::tinted;
    if (!lamp.fire) return lamp.source == paper ? LampKind::paper_window : LampKind::window;
    switch (lamp.source) {
    case paper: return LampKind::lantern;
    case coals: return LampKind::coals;
    case candle: return LampKind::candle;
    default: return lamp.flame ? LampKind::flame : LampKind::glass;
    }
}
// A window lights only what lies before it; the others shine all round.
[[nodiscard]] inline bool looks_out(LampKind kind) { return kind == LampKind::window || kind == LampKind::paper_window; }

// The colour and strength at the lamp, in linear light: a flame about 1900 K,
// an oil or gas lamp behind glass about 2600 K, a lit room behind glass dimmer still.
// Through paper the light is softer and a little warmer: a room behind a paper
// window or door (about 2300 K), a flame inside a paper or stone lantern (about
// 2100 K). A bed of coals glows deep orange (about 1400 K) and weakly; a candle
// is a small flame. A map's own lights keep their colour.
inline constexpr std::array<float, 3> flame_light{7.2f, 3.5f, 1.25f}, glass_light{7.0f, 4.3f, 2.1f}, window_light{2.6f, 1.45f, 0.62f},
                                      paper_window_light{12.0f, 6.7f, 2.6f}, lantern_light{6.4f, 3.45f, 1.28f},
                                      coals_light{3.4f, 1.15f, 0.2f}, candle_light{8.0f, 4.0f, 1.3f};
inline constexpr float tint_gain = 1.6f;
// The size that softens the inverse square, in world units. With the light at the lamp it sets how
// strong the lamp is: the ground 50 units under a street lamp gets glass_light * 26^2 / (50^2 + 26^2).
inline constexpr float flame_size = 16, glass_size = 26, window_size = 9, paper_window_size = 12, lantern_size = 12,
                       coals_size = 7, candle_size = 6;

[[nodiscard]] inline Vec3 light_of(const Lamp& lamp) {
    switch (kind_of(lamp)) {
    case LampKind::tinted: return {tint_gain * (*lamp.tint)[0], tint_gain * (*lamp.tint)[1], tint_gain * (*lamp.tint)[2]};
    case LampKind::flame: return flame_light;
    case LampKind::glass: return glass_light;
    case LampKind::paper_window: return paper_window_light;
    case LampKind::lantern: return lantern_light;
    case LampKind::coals: return coals_light;
    case LampKind::candle: return candle_light;
    default: return window_light;
    }
}
[[nodiscard]] inline float size_of(const Lamp& lamp) {
    switch (kind_of(lamp)) {
    case LampKind::tinted: return std::max(lamp.radius * 0.22f, 6.f);
    case LampKind::flame: return flame_size;
    case LampKind::glass: return glass_size;
    case LampKind::paper_window: return paper_window_size;
    case LampKind::lantern: return lantern_size;
    case LampKind::coals: return coals_size;
    case LampKind::candle: return candle_size;
    default: return window_size;
    }
}
// How far each kind lights, in world units.
[[nodiscard]] inline float reach_of(LampKind kind) {
    switch (kind) {
    case LampKind::flame: return Lamp::fire_reach;
    case LampKind::glass: return Lamp::glass_reach;
    case LampKind::paper_window: return 60;
    case LampKind::lantern: return 80;
    case LampKind::coals: return 50;
    case LampKind::candle: return 40;
    default: return Lamp::window_reach;
    }
}

// A paper window lights the ground and walls before it; the eaves over it keep
// its light off the roof. `above`: how far the point lies over the window's
// light, in world units. As shader_parts.hpp lamps_on.
[[nodiscard]] inline float window_below(float above) {
    const float t = std::clamp((above - 9) / (3.f - 9), 0.f, 1.f);
    return t * t * (3 - 2 * t);
}

// Lattice over paper: the windows and doors of an old East Asian house, as
// Payon's models draw them (ro_city/blender/walls.py). payon_look.py renames
// them lattice_pay_* when it gives the frames real wood; the paper is the same.
// Other lattice is glass.
[[nodiscard]] inline bool paper_lattice(std::string_view material) {
    if (material == "lattice_pay_gold" || material == "lattice_pay_green") return true; // the palace's; lattice_green is Prontera's glass
    if (material.starts_with("lattice_pay_")) material.remove_prefix(std::string_view("lattice_pay_").size());
    else if (material.starts_with("lattice_")) material.remove_prefix(std::string_view("lattice_").size());
    else return false;
    for (const std::string_view name : {"brown", "brown_steps", "red", "steps"})
        if (material == name) return true;
    return false;
}

// What an open fire found on a model is, from what is drawn burning there
// (survey.cpp): `flame` the faces of a flame, else of glowing embers; `area`
// how much of them in square world units; `facing` how much of that looks one
// way: the length of the sum of the faces' area vectors over their area, 1 for
// one flat bed, near 0 for a fire seen through openings all round it.
[[nodiscard]] inline Lamp::Source fire_source(bool flame, float area, float facing) {
    using enum Lamp::Source;
    if (flame) return area < 1.5f ? candle : usual; // a candle's flame is a finger's breadth
    if (facing < 0.5f) return paper;                // a stone or paper lantern: the fire inside shows through all its sides
    return area < 40 ? coals : usual;               // a small pot or a stove's mouth glows; a big bowl burns with flames
}

// Is the model named by its ro_source an open fire (brazier, torch, campfire,
// candlestick), or a lamp or lantern whose flame burns behind glass or paper?
[[nodiscard]] inline bool burns_open(std::string_view source) {
    for (const std::string_view word : {"\xED\x99\x94\xEB\xA1\x9C" /* 화로 */, "\xED\x9A\x83\xEB\xB6\x88" /* 횃불 */,
                                        "\xEC\xB4\x9B\xEB\x8C\x80" /* 촛대 */, "\xEB\xAA\xA8\xEB\x8B\xA5\xEB\xB6\x88" /* 모닥불 */,
                                        "torch", "campfire", "brazier", "candle", "bonfire"})
        if (source.find(word) != source.npos) return true;
    return false;
}

// Does the lamp get one of the few shadow maps? Lamps and fires that shine all
// round; not windows, nor a candle or a bed of coals: they burn low among the
// things round them, nearer than the maps' near plane (10 units), so the
// maps would only darken the table or hearth they stand on.
[[nodiscard]] inline bool throws_shadows(const Lamp& lamp) {
    const auto kind = kind_of(lamp);
    return (lamp.fire || lamp.tint) && kind != LampKind::candle && kind != LampKind::coals;
}

// Which lamp each layer of the lamps' shadow maps holds. A lamp keeps its layer
// from frame to frame, so that its map is drawn again only when it is new there;
// besides those, one of the others in turn, for what moves in the wind.
class ShadowLayers {
public:
    explicit ShadowLayers(int layers) : lamp_(std::size_t(layers), -1) {}
    // `wanted`: the lamps that should throw shadows now, the most wanted first;
    // those past the number of layers go without. Returns the layers to draw.
    std::vector<int> place(const std::vector<int>& wanted) {
        const auto count = std::min(wanted.size(), lamp_.size());
        const auto wants = [&](int lamp) { return std::find(wanted.begin(), wanted.begin() + std::ptrdiff_t(count), lamp) != wanted.begin() + std::ptrdiff_t(count); };
        for (auto& held : lamp_)
            if (held >= 0 && !wants(held)) held = -1;
        std::vector<int> draw;
        for (std::size_t i = 0; i < count; ++i) {
            if (std::ranges::find(lamp_, wanted[i]) != lamp_.end()) continue;
            const auto free = std::ranges::find(lamp_, -1);
            *free = wanted[i];
            draw.push_back(int(free - lamp_.begin()));
        }
        for (std::size_t tried = 0; tried < lamp_.size(); ++tried) {
            const int layer = next_;
            next_ = (next_ + 1) % int(lamp_.size());
            if (lamp_[std::size_t(layer)] >= 0 && std::ranges::find(draw, layer) == draw.end()) {
                draw.push_back(layer);
                break;
            }
        }
        return draw;
    }
    // The lamp in this layer; -1 for none.
    [[nodiscard]] int lamp(int layer) const { return lamp_[std::size_t(layer)]; }
    [[nodiscard]] int layers() const { return int(lamp_.size()); }
    void clear() { std::ranges::fill(lamp_, -1); }

private:
    std::vector<int> lamp_;
    int next_ = 0;
};

} // namespace ro_city
