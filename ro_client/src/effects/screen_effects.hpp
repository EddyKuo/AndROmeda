#pragma once

#include <SDL3/SDL_opengl.h>

#include <array>
#include <functional>
#include <string>
#include <string_view>

// The hero's full-screen status effects of roBrowserLegacy
// src/Renderer/ScreenEffectManager.js:
// - Poison (src/Renderer/Effects/PoisonEffect.js): a purple veil,
//   colour (0.5, 0, 0.5) at alpha 0.15.
// - Blind (src/Renderer/Effects/Shaders/Blind.js, GLSL/Blind.fs): black
//   outside a circle round the screen's middle, by the camera zoom.
// - Illusion (src/Renderer/Effects/Shaders/VerticalFlip.js): the picture
//   upside down.
// They come from the hero's status icons (StatusIcons.js parseStatus:
// EFST_HEALTHSTATE_POISON 883, EFST_HEALTHSTATE_BLIND 887, EFST_ILLUSION 34)
// and from EffectTable.js FUNC rows 334 (EF_BLIND) and 335 (EF_POISON)
// (tools/datagen/build_appearance.py writes them as {func: "Blind"} / {func:
// "Poison"}). This project also follows the hero's health state of
// ZC_STATE_CHANGE (poison 0x1, blind 0x10), the only signal rathena sends for
// SC_POISON / SC_BLIND.
//
// The passes blend over the finished scene (before the interface): the
// RainOverlay.fs, Blind.fs mixes are the same as alpha blending a coloured
// quad, so no off-screen scene buffer is needed; the flip copies the frame
// into a texture first.
class ScreenEffects {
public:
    ScreenEffects() = default;
    ~ScreenEffects();
    ScreenEffects(const ScreenEffects&) = delete;
    ScreenEffects& operator=(const ScreenEffects&) = delete;

    // The FUNC names handled here.
    [[nodiscard]] static bool handles(std::string_view func) { return func == "Blind" || func == "Poison"; }
    // A FUNC row: Blind.setActive(true) / Poison.setActive(true). It stays
    // until that status ends or the map changes.
    void start(std::string_view func);
    // Every frame: whether the hero has each status now.
    void update(bool poison, bool blind, bool illusion);
    // The map shown; a new one ends what FUNC rows turned on (推論:
    // StatusIcons.clean -> ScreenEffectManager.clean when the map changes).
    void enter_map(std::string_view name);

    [[nodiscard]] bool poison() const { return poison_ || func_poison_; }
    [[nodiscard]] bool blind() const { return blind_ || func_blind_; }
    [[nodiscard]] bool illusion() const { return illusion_; }

    // Over the scene, before the interface: Poison, then the PostProcess
    // passes in MapRenderer.js register order (VerticalFlip, RainOverlay,
    // Blind). overlay: the rain colour (alpha 0: none). zoom: roBrowserLegacy
    // Camera.zoomFinal. after_overlay runs right after the rain overlay (the
    // RainLightning pass is registered between RainOverlay and Blind).
    void draw(int width, int height, float zoom, std::array<float, 4> overlay,
              const std::function<void()>& after_overlay = {});

private:
    void ensure_program();
    void quad(int mode, std::array<float, 4> color, int width, int height, float radius = 0, float falloff = 0);

    bool poison_ = false, blind_ = false, illusion_ = false;
    bool func_poison_ = false, func_blind_ = false;
    std::string map_;

    GLuint program_ = 0, vao_ = 0, vbo_ = 0, frame_ = 0;
    int frame_width_ = 0, frame_height_ = 0;
    GLint u_mode_ = -1, u_color_ = -1, u_size_ = -1, u_focus_ = -1, u_texture_ = -1;
};
