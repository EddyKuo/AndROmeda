#pragma once

// Shared by graphics_option.cpp and graphics_option_window.cpp.
#include "render/graphics_option.hpp"

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <string>

namespace graphics_option::detail {

using A = GraphicsOptionWindow::Action;

// A slider of GraphicsOption.html: min, max, step.
struct Slider {
    int action;
    float GraphicsOptions::*value;
    float min, max, step;
    const char* name;
    const char* key; // Graphics.js name, for preferences and /graphics
};
inline constexpr Slider sliders[]{
    {A::bloom_intensity, &GraphicsOptions::bloom_intensity, 0.1f, 3.0f, 0.05f, "強度", "bloomIntensity"},
    {A::blur_intensity, &GraphicsOptions::blur_intensity, 2.0f, 10.0f, 0.1f, "強度", "blurIntensity"},
    {A::blur_area, &GraphicsOptions::blur_area, 3.0f, 20.0f, 1.0f, "清晰範圍", "blurArea"},
    {A::cas_contrast, &GraphicsOptions::cas_contrast, 0.0f, 1.0f, 0.05f, "對比", "casContrast"},
    {A::cas_sharpening, &GraphicsOptions::cas_sharpening, 0.0f, 1.0f, 0.05f, "銳利度", "casSharpening"},
    {A::fxaa_subpix, &GraphicsOptions::fxaa_subpix, 0.0f, 1.0f, 0.05f, "子像素", "fxaaSubpix"},
    {A::fxaa_edge, &GraphicsOptions::fxaa_edge, 0.063f, 0.333f, 0.03f, "邊緣門檻", "fxaaEdgeThreshold"},
    {A::cartoon_power, &GraphicsOptions::cartoon_power, 0.1f, 9.9f, 0.1f, "線條強度", "cartoonPower"},
    {A::cartoon_edge, &GraphicsOptions::cartoon_edge, 1.5f, 5.9f, 0.1f, "邊緣斜率", "cartoonEdgeSlope"},
    {A::vibrance_amount, &GraphicsOptions::vibrance_amount, -0.9f, 0.9f, 0.1f, "強度", "vibrance"},
    {A::occluder_opacity, &GraphicsOptions::occluder_opacity, 0.0f, 0.8f, 0.05f, "不透明度", "occluderFadeOpacity"},
    {A::occluder_radius, &GraphicsOptions::occluder_radius, 1.5f, 12.5f, 0.5f, "範圍（格）", "occluderFadeRadius"},
    // hd2d: this client's own keys (not in Graphics.js).
    {A::vignette_strength, &GraphicsOptions::vignette_strength, 0.0f, 1.0f, 0.05f, "強度", "vignetteStrength"},
    {A::warm_cool, &GraphicsOptions::warm_cool, 0.0f, 1.0f, 0.05f, "強度", "warmCool"},
    {A::fov, &GraphicsOptions::fov, 15.0f, 30.0f, 1.0f, "視角（度）", "fov"},
    // hd2d phase 2: depth of field (dof_math.hpp params).
    {A::dof_strength, &GraphicsOptions::dof_strength, 0.0f, 1.0f, 0.05f, "模糊強度", "dofStrength"},
    {A::dof_aperture, &GraphicsOptions::dof_aperture, 0.0f, 1.0f, 0.05f, "光圈（景深淺）", "dofAperture"},
    {A::dof_tilt, &GraphicsOptions::dof_tilt, 0.0f, 1.0f, 0.05f, "移軸（上下）", "dofTilt"},
};

struct Toggle {
    int action;
    bool GraphicsOptions::*value;
    const char* key;
};
inline constexpr Toggle toggles[]{
    {A::cursor, &GraphicsOptions::cursor, "cursor"},
    {A::fps, &GraphicsOptions::fps, "fps"},
    {A::pixel_perfect, &GraphicsOptions::pixel_perfect, "pixelPerfectSprites"},
    {A::bloom, &GraphicsOptions::bloom, "bloom"},
    {A::blur, &GraphicsOptions::blur, "blur"},
    {A::cas, &GraphicsOptions::cas, "casEnabled"},
    {A::fxaa, &GraphicsOptions::fxaa, "fxaaEnabled"},
    {A::cartoon, &GraphicsOptions::cartoon, "cartoonEnabled"},
    {A::vibrance, &GraphicsOptions::vibrance, "vibranceEnabled"},
    {A::performance, &GraphicsOptions::performance, "performanceMode"},
    // hd2d: this client's own keys (not in Graphics.js). The preset switch
    // "hd2d" is not here: it sets the others (graphics_option::set_hd2d).
    {A::vignette, &GraphicsOptions::vignette, "vignette"},
    {A::grading, &GraphicsOptions::grading, "colorGrading"},
    {A::tone_map, &GraphicsOptions::tone_map, "toneMapping"},
    {A::bloom_mips, &GraphicsOptions::bloom_mips, "bloomMips"},
    {A::smooth_camera, &GraphicsOptions::smooth_camera, "smoothCamera"},
    {A::dialog_camera, &GraphicsOptions::dialog_camera, "dialogCamera"},
    {A::camera_shake, &GraphicsOptions::camera_shake, "cameraShake"},
    {A::dof, &GraphicsOptions::dof, "dof"}, // hd2d phase 2
    {A::ambient_dust, &GraphicsOptions::ambient_dust, "ambientDust"},
    {A::ambient_beams, &GraphicsOptions::ambient_beams, "ambientSunbeams"},
    {A::ambient_auto, &GraphicsOptions::ambient_auto, "ambientByMap"},
    {A::mob_elements, &GraphicsOptions::mob_elements, "monsterElements"},
    {A::remade_city, &GraphicsOptions::remade_city, "remadeCity"},
    {A::city_sky, &GraphicsOptions::city_sky, "citySky"},
    {A::city_smooth, &GraphicsOptions::city_smooth, "citySmooth"},
};

inline std::string number(float v) {
    char buffer[32];
    std::snprintf(buffer, sizeof buffer, "%.3g", double(v));
    return buffer;
}

inline float snap(float v, const Slider& s) {
    if (std::isnan(v)) return s.min; // review full R2: std::clamp passes NaN through
    v = std::clamp(v, s.min, s.max);
    return std::round((v - s.min) / s.step) * s.step + s.min;
}

inline const char* occluder_names[]{"關閉", "Dither（快）", "Alpha（平滑）"};
inline const char* occluder_keys[]{"off", "dither", "alpha"};

} // namespace graphics_option::detail
