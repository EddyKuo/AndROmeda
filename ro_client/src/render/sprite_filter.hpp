#pragma once

// smooth58: how unit sprites (players, NPCs, monsters, their heads,
// headgear, weapons, shields, garments, mounts, shadows, carts) are filtered
// on the GPU. The switch is GraphicsOptions::pixel_perfect (Preferences key
// pixelPerfectSprites, roBrowserLegacy src/Preferences/Graphics.js:52); this
// file is the pure part, sprite_filter_gl.hpp the upload.
//
// roBrowserLegacy picks the filter when a texture is made
// (src/Core/Client.js:340-344 for SPR frames, src/Renderer/Entity/
// EntityComposer.js:230 for the composed body, src/Renderer/SpriteAtlas.js:109
// updateFilter): LINEAR unless pixelPerfectSprites, no mipmaps, and nothing
// done about the colour of transparent texels. Here every draw uploads its
// frame and picks the filter then, so a switch shows on the next frame.

#include <algorithm>
#include <cmath>

namespace sprite_filter {

// The switch for this frame: render_world.cpp sets it from the graphics
// options before anything is drawn; the billboard, body effect and body glow
// draws read it.
inline bool& smooth_state() {
    static bool smooth = false;
    return smooth;
}
inline void set_smooth(bool smooth) { smooth_state() = smooth; }
[[nodiscard]] inline bool smooth() { return smooth_state(); }

struct Choice {
    bool linear = false;  // GL_LINEAR, else GL_NEAREST
    int mip_levels = 0;   // > 0: glGenerateMipmap, GL_LINEAR_MIPMAP_LINEAR, GL_TEXTURE_MAX_LEVEL
    int bleed_rings = 0;  // ro::bleed_transparent rings before the upload
    bool operator==(const Choice&) const = default;
};

// The mipmap levels are capped: a sprite smaller than an eighth of its size
// is a few pixels tall anyway (推論, this project's choice).
inline constexpr int max_mip_levels = 3;

// Screen pixels one sprite texel covers: the billboard's world size per
// texel, the projection's vertical scale (projection[5], 1 / tan(fov / 2)),
// the eye-space depth (negative in front) and the viewport height in pixels.
[[nodiscard]] inline float pixels_per_texel(float world_per_texel, float projection_y, float eye_z, int viewport_h) {
    const float depth = std::max(-eye_z, 1e-3f);
    return world_per_texel * projection_y * float(viewport_h) / 2 / depth;
}

// Off: NEAREST, nothing else (the classic pixel look). On: LINEAR with one
// ring of colour bled into the transparent texels; when the sprite is drawn
// smaller than its texels (zoomed out) also mipmaps, with enough rings for
// each level's 2^n x 2^n blocks.
[[nodiscard]] inline Choice choose(bool smooth, float pixels_per_texel) {
    Choice choice;
    if (!smooth) return choice;
    choice.linear = true;
    choice.bleed_rings = 1;
    if (std::isfinite(pixels_per_texel) && pixels_per_texel > 0 && pixels_per_texel < 1) {
        const int levels = int(std::ceil(std::log2(1 / pixels_per_texel)));
        choice.mip_levels = std::clamp(levels, 1, max_mip_levels);
        choice.bleed_rings = 1 << choice.mip_levels;
    }
    return choice;
}

} // namespace sprite_filter
