// GraphicsOptionWindow and FpsCounter (graphics_option.hpp); the values,
// preferences and /graphics are in graphics_option.cpp.
#include "render/graphics_option.hpp"
#include "render/graphics_option_tables.hpp"

#include <algorithm>
#include <cmath>

using namespace ui;
using namespace graphics_option::detail;

bool GraphicsOptionWindow::command(const std::string& line, std::string& reply) {
    if (line == "/graphics" || line == "/graphic") {
        panel.place.visible = !panel.place.visible;
        return true;
    }
    return graphics_option::apply_command(line, options, reply);
}

void GraphicsOptionWindow::refresh(const TextRenderer& text) {
    if (drawn_ == options.version && drawn_tab_ == tab_ && panel.width()) return;
    drawn_ = options.version;
    drawn_tab_ = tab_;
    const auto& g = options;
    constexpr int w = 340, row = 24;
    const int rows = tab_ == 0 ? 6 : tab_ == 1 ? 26 : 21;
    panel.begin(text, w, title_h + 8 + 28 + rows * row + 8, "畫面設定", "/graphics");
    int y = title_h + 8;
    panel.button(text, pad, y, 80, 22, "基本", tab, 0, true, tab_ == 0);
    panel.button(text, pad + 84, y, 80, 22, "進階", tab, 1, true, tab_ == 1);
    panel.button(text, pad + 168, y, 80, 22, "HD-2D", tab, 2, true, tab_ == 2); // hd2d
    y += 30;
    const auto toggle_row = [&](const std::string& name, bool on, int action) {
        panel.label(text, pad + 4, y + 3, name, white);
        panel.button(text, 190, y, 60, 20, on ? "開" : "關", action, 0, true, on);
        y += row;
    };
    const auto choice_row = [&](const std::string& name, const std::string& value, int action, bool can_back,
                                bool can_next) {
        panel.label(text, pad + 4, y + 3, name, white);
        panel.button(text, 150, y, 24, 20, "<", action, -1, can_back);
        panel.label(text, 180, y + 3, value, gold);
        panel.button(text, w - pad - 28, y, 24, 20, ">", action, 1, can_next);
        y += row;
    };
    const auto slider_row = [&](int action, bool enabled) {
        const auto& s = *std::ranges::find(sliders, action, &Slider::action);
        const float v = g.*s.value;
        panel.label(text, pad + 24, y + 3, s.name, enabled ? dim : slot_edge, 12);
        panel.button(text, 150, y, 24, 20, "-", action, -1, enabled && v > s.min + 1e-4f);
        bar(panel.canvas(), 180, y + 5, 90, 10, (v - s.min) / (s.max - s.min), enabled ? exp_fill : slot_edge);
        panel.label(text, 274, y + 3, number(v), enabled ? white : slot_edge, 12);
        panel.button(text, w - pad - 28, y, 24, 20, "+", action, 1, enabled && v < s.max - 1e-4f);
        y += row;
    };
    if (tab_ == 0) {
        choice_row("畫面細節", std::to_string(g.quality) + "%", quality, g.quality > 25, g.quality < 100);
        choice_row("解析度", graphics_option::screen_sizes[std::size_t(g.screen)].label, screen, g.screen > 0,
                   g.screen + 1 < int(graphics_option::screen_sizes.size()));
        toggle_row("遊戲游標", g.cursor, cursor);
        const auto limit = std::ranges::find(graphics_option::fps_limits, g.fps_limit) - graphics_option::fps_limits.begin();
        choice_row("FPS 上限", g.fps_limit < 0 ? "同螢幕" : std::to_string(g.fps_limit), fps_limit, limit > 0,
                   limit + 1 < std::ptrdiff_t(graphics_option::fps_limits.size()));
        toggle_row("顯示 FPS", g.fps, fps);
        panel.button(text, pad + 4, y, 120, 20, "全部重設", reset);
        return;
    }
    if (tab_ == 2) { // hd2d (docs/9-archive/91-plans/916-hd2d-camera-and-postprocess.md), all off by default
        toggle_row("HD-2D 一鍵模式", g.hd2d, hd2d);
        toggle_row("暗角", g.vignette, vignette);
        slider_row(vignette_strength, g.vignette);
        toggle_row("冷暖色調", g.grading, grading);
        slider_row(warm_cool, g.grading);
        toggle_row("色調映射（柔和高光）", g.tone_map, tone_map);
        toggle_row("多層光暈", g.bloom_mips, bloom_mips);
        slider_row(bloom_intensity, g.any_bloom());
        toggle_row("景深", g.dof, dof); // hd2d phase 2
        slider_row(dof_strength, g.dof);
        slider_row(dof_aperture, g.dof);
        slider_row(dof_tilt, g.dof);
        toggle_row("空氣光塵", g.ambient_dust, ambient_dust);
        toggle_row("斜射陽光束", g.ambient_beams, ambient_beams);
        toggle_row("依地圖自動光塵／光束", g.ambient_auto, ambient_auto);
        toggle_row("平滑鏡頭", g.smooth_camera, smooth_camera);
        toggle_row("NPC 對話特寫", g.dialog_camera, dialog_camera);
        toggle_row("受擊震動", g.camera_shake, camera_shake);
        slider_row(fov, true);
        panel.button(text, pad + 4, y, 120, 20, "全部重設", reset);
        return;
    }
    // smooth58: shown the other way round from the stored pixelPerfectSprites,
    // so 開 means smooth; the button still flips pixel_perfect.
    toggle_row("人物平滑（Alt+F10）", !g.pixel_perfect, pixel_perfect);
    toggle_row("魔物屬性圖示（Alt+F9）", g.mob_elements, mob_elements);
    toggle_row("3D 重製城市", g.remade_city, remade_city);
    toggle_row("  日夜與天氣（/sky）", g.city_sky, city_sky);
    toggle_row("  3D 城市反鋸齒（2x）", g.city_smooth, city_smooth);
    toggle_row("Bloom 光暈", g.bloom, bloom);
    slider_row(bloom_intensity, g.bloom);
    toggle_row("Blur 周邊模糊", g.blur, blur);
    slider_row(blur_intensity, g.blur);
    slider_row(blur_area, g.blur);
    toggle_row("CAS 銳利化", g.cas, cas);
    slider_row(cas_contrast, g.cas);
    slider_row(cas_sharpening, g.cas);
    toggle_row("FXAA 反鋸齒", g.fxaa, fxaa);
    slider_row(fxaa_subpix, g.fxaa);
    slider_row(fxaa_edge, g.fxaa);
    toggle_row("卡通描邊", g.cartoon, cartoon);
    slider_row(cartoon_power, g.cartoon);
    slider_row(cartoon_edge, g.cartoon);
    toggle_row("Vibrance 鮮豔度", g.vibrance, vibrance);
    slider_row(vibrance_amount, g.vibrance);
    toggle_row("效能模式", g.performance, performance);
    choice_row("  可視範圍（格）", std::to_string(g.view_area), view_area, g.performance && g.view_area > 4,
               g.performance && g.view_area < 20);
    choice_row("遮擋物淡化", occluder_names[std::clamp(g.occluder, 0, 2)], occluder, g.occluder > 0, g.occluder < 2);
    slider_row(occluder_opacity, g.occluder > 0);
    slider_row(occluder_radius, g.occluder > 0);
    panel.button(text, pad + 4, y, 120, 20, "全部重設", reset);
}

void GraphicsOptionWindow::on_hot(const Hot& hot) {
    auto& g = options;
    if (hot.action == Panel::close) {
        panel.place.visible = false;
        return;
    }
    if (hot.action == tab) {
        tab_ = hot.arg;
        return;
    }
    if (const auto* t = std::ranges::find(toggles, hot.action, &Toggle::action); t != std::end(toggles)) {
        g.*t->value = !(g.*t->value);
    } else if (const auto* s = std::ranges::find(sliders, hot.action, &Slider::action); s != std::end(sliders)) {
        g.*s->value = snap(g.*s->value + float(hot.arg) * s->step, *s);
    } else {
        switch (hot.action) {
        case quality: g.quality = std::clamp(g.quality + hot.arg * 5, 25, 100); break;
        case screen: g.screen = std::clamp(g.screen + hot.arg, 0, int(graphics_option::screen_sizes.size()) - 1); break;
        case fps_limit: {
            auto i = std::ranges::find(graphics_option::fps_limits, g.fps_limit) - graphics_option::fps_limits.begin();
            i = std::clamp<std::ptrdiff_t>(i + hot.arg, 0, std::ptrdiff_t(graphics_option::fps_limits.size()) - 1);
            g.fps_limit = graphics_option::fps_limits[std::size_t(i)];
            break;
        }
        case view_area: g.view_area = std::clamp(g.view_area + hot.arg, 4, 20); break;
        case occluder: g.occluder = std::clamp(g.occluder + hot.arg, 0, 2); break;
        case hd2d: graphics_option::set_hd2d(g, !g.hd2d); break;
        case reset: { // GraphicsOption.js onReset: Graphics.js defaults
            const auto version = g.version;
            g = GraphicsOptions{};
            g.version = version;
            break;
        }
        default: return;
        }
    }
    ++g.version;
}

bool GraphicsOptionWindow::mouse_down(float x, float y, const TextRenderer&) {
    if (!panel.contains(x, y)) return false;
    if (const auto hot = panel.hot_at(x, y)) on_hot(*hot);
    else panel.place.start_drag(x, y, panel.width());
    return true;
}

void GraphicsOptionWindow::draw(const TextRenderer& text,
                                const std::function<void(const ro::RasterImage&, float, float)>& put) {
    if (!panel.place.visible) return;
    refresh(text);
    put(panel.image(), std::round(panel.place.x), std::round(panel.place.y));
}

std::optional<std::array<float, 2>> GraphicsOptionWindow::centre_of(const std::string& name, int action, int arg) const {
    if (!knows(name) || !panel.place.visible) return std::nullopt;
    return panel.centre_of(action, arg);
}

void FpsCounter::frame(double now_ms) {
    if (since_ < 0) since_ = now_ms;
    ++frames_;
    if (now_ms - since_ >= 1000) {
        fps_ = int(std::lround(frames_ * 1000.0 / (now_ms - since_)));
        frames_ = 0;
        since_ = now_ms;
    }
}
