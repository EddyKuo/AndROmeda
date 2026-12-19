#include "windows/partials_hud.hpp"

#include "ui/ui.hpp"
#include "ui/ui_panel.hpp"

#include <algorithm>
#include <cmath>

namespace {

ro::RasterImage canvas(int w, int h, ro::Rgba color) {
    ro::RasterImage out;
    ui::canvas(out.image, std::max(1, w), std::max(1, h), color); // dpi-scale
    return out;
}

int text_width(const TextRenderer& text, const std::string& s, float size) {
    return s.empty() ? 0 : int(text.render(s, size, ui::white).image.width);
}

} // namespace

// --- Announce -----------------------------------------------------------------------------------

void AnnounceBar::set(const TextRenderer& text, const std::string& message, ro::Rgba color, double now_ms) {
    constexpr float size = 13; // fontSize 12 there; 13 is this client's smallest readable CJK size
    constexpr int line_h = size + 5;
    // maxWidth 500 (no width option); roBrowser breaks at spaces, this
    // client by glyph so that CJK lines without spaces wrap too.
    std::vector<std::string> lines;
    for (auto& line : ui::Panel::wrap(text, message, 500, size)) lines.push_back(std::move(line));
    if (lines.empty()) lines.emplace_back();
    int w = 0;
    for (const auto& line : lines) w = std::max(w, text_width(text, line, size));
    // canvas width = 20 + widest line, height = 10 + (fontSize + 5) * lines; rgba(0,0,0,0.5).
    image_ = canvas(20 + w, 10 + line_h * int(lines.size()), ro::Rgba{0, 0, 0, 128});
    for (std::size_t i = 0; i < lines.size(); ++i) {
        ui::text_left(image_.image, text.render(lines[i], size, color), 10, 5 + int(size) + line_h * int(i) + 2);
    }
    until_ms_ = now_ms + 20 * 1000;
}

// --- ItemObtain ---------------------------------------------------------------------------------

void ObtainBox::set(const TextRenderer& text, const ro::TextureImage* icon, const std::string& name, int amount,
                    double now_ms) {
    // "<name> <msg 696 with %d>"; msg 696 reads "%d ea." in kRO, and twRO's
    // msgstringtable has no usable text (window_data.hpp msg()), so the
    // wording here is this client's own.
    const std::string line = name + "  獲得 " + std::to_string(std::max(1, amount)) + " 個";
    const auto rendered = text.render(line, 13, ui::white);
    // 24 x 24 icon, 10 px padding left, 15 px right, 25 px high content in a 2 px border.
    const int w = 2 + 10 + 24 + 6 + int(rendered.image.width) + 15 + 2, h = 2 + 27 + 2;
    image_ = canvas(w, h, ro::Rgba{24, 28, 40, 225});
    ui::frame(image_.image, 0, 0, w, h, ui::border);
    ui::frame(image_.image, 2, 2, w - 4, h - 4, ui::slot_edge);
    if (icon) ui::blit(image_.image, *icon, 12, 2 + (27 - int(icon->height)) / 2);
    ui::text_left(image_.image, rendered, 12 + 24 + 6, 2 + 27 - 6);
    until_ms_ = now_ms + 5 * 1000;
}

// --- MapName ------------------------------------------------------------------------------------

void MapNameBanner::set_map(const std::string& map, const PartialsDb& db, double now_ms) {
    const auto stem = map_stem_lower(map);
    if (stem.empty() || stem == current_) return;
    current_ = stem; // _newMap = _currMap !== _prevMap
    const auto* sign = db.map(stem);
    if (!sign || !sign->notify) {
        shown_ms_ = -1; // onAppend: without notifyEnter the banner is removed
        return;
    }
    main_ = sign->main_title;
    sub_ = sign->sub_title;
    background_ = sign->background;
    shown_ms_ = now_ms;
    dirty_ = true;
}

const ro::RasterImage* MapNameBanner::image(const TextRenderer& text, double now_ms) {
    if (shown_ms_ < 0) return nullptr;
    const double age = now_ms - shown_ms_;
    if (age >= 6000) {
        shown_ms_ = -1;
        return nullptr;
    }
    if (dirty_) {
        dirty_ = false;
        faded_step_ = -1;
        // The banner picture there is display_mapname/<backgroundBmp>.png
        // (official art); this client draws its own band instead, darker in
        // the middle, with a tint per backgroundBmp kind (village, field,
        // dungeon, ...).
        full_ = canvas(width, height, ro::Rgba{0, 0, 0, 0});
        ro::Rgba tint{40, 60, 90, 0};
        if (background_.starts_with("dungeon")) tint = {70, 40, 40, 0};
        else if (background_.starts_with("field")) tint = {40, 75, 45, 0};
        else if (background_.starts_with("siege") || background_.starts_with("pvp")) tint = {85, 35, 35, 0};
        const int band_top = 60, band_h = 100;
        for (int yy = band_top; yy < band_top + band_h; ++yy) {
            const double vy = 1.0 - std::abs(double(yy - (band_top + band_h / 2)) / (band_h / 2.0));
            for (int xx = 0; xx < width; ++xx) {
                const double vx = 1.0 - std::pow(std::abs(double(xx - width / 2) / (width / 2.0)), 3.0);
                auto& p = full_.image.pixels[std::size_t(yy) * width + std::size_t(xx)];
                p = tint;
                p[3] = std::uint8_t(std::clamp(200.0 * vx * std::min(1.0, vy * 2.2), 0.0, 255.0));
            }
        }
        ui::add_detail(full_.image); // dpi-scale: the band, then lines and text in both copies
        ui::fill(full_.image, 40, band_top + 2, width - 80, 1, ro::Rgba{230, 210, 150, 160});
        ui::fill(full_.image, 40, band_top + band_h - 3, width - 80, 1, ro::Rgba{230, 210, 150, 160});
        // .mapsubtitle top 70 (16 px bold), .maptitle below it (36 px bold).
        if (!sub_.empty()) ui::text_at(full_.image, text.render(sub_, 16, ui::white), width / 2, band_top + 26);
        if (!main_.empty()) ui::text_at(full_.image, text.render(main_, 36, ui::white), width / 2, band_top + 76);
    }
    // Opacity 1 until 5 s, then the 1 s ease-out transition to 0 (16 steps).
    const int step = age < 5000 ? 16 : std::clamp(int((6000 - age) / 1000.0 * 16.0), 0, 16);
    if (step == 16) return &full_;
    if (step != faded_step_) {
        faded_step_ = step;
        faded_ = full_;
        ui::fade(faded_.image, step, 16); // dpi-scale: also the sharper copy
    }
    return &faded_;
}

// --- SlotMachine --------------------------------------------------------------------------------

bool SlotMachine::load(const std::function<std::optional<std::vector<std::byte>>(const std::string&)>& read_file) {
    if (sprite_ && act_) return true;
    if (tried_ || !read_file) return false;
    tried_ = true;
    const auto spr = read_file("data/sprite/slotmachine.spr");
    const auto act = read_file("data/sprite/slotmachine.act");
    if (!spr || !act) return false;
    try {
        sprite_ = ro::read_spr(*spr);
        act_ = ro::read_act(*act);
    } catch (const std::exception&) {
        sprite_.reset();
        act_.reset();
        return false;
    }
    if (act_->actions.size() < 4) {
        sprite_.reset();
        act_.reset();
        return false;
    }
    return true;
}

void SlotMachine::show(double now_ms) {
    stage_ = Stage::waiting;
    start_ms_ = now_ms;
}

void SlotMachine::set_result(bool success, double now_ms) {
    if (stage_ != Stage::waiting) return;
    stage_ = Stage::spinning;
    success_ = success;
    start_ms_ = now_ms;
}

double SlotMachine::delay(std::size_t action) const {
    const double d = act_ ? act_->actions[action].interval * 25.0 : 150.0;
    return d > 0 ? d : 150.0;
}

bool SlotMachine::update(double now_ms) {
    if (!act_) return false;
    switch (stage_) {
    case Stage::spinning: {
        const auto frames = act_->actions[1].frames.size();
        const auto max = double(frames + (success_ ? 7 : 3));
        if (std::floor((now_ms - start_ms_) / delay(1)) >= max) {
            stage_ = Stage::result;
            start_ms_ = now_ms;
        }
        break;
    }
    case Stage::result: {
        const std::size_t action = success_ ? 2 : 3;
        if (std::floor((now_ms - start_ms_) / delay(action)) >= double(act_->actions[action].frames.size())) {
            // Renderer.stop(rendering), remove after 500 ms.
            stage_ = Stage::closing;
            close_ms_ = now_ms + 500;
        }
        break;
    }
    case Stage::closing:
        if (now_ms >= close_ms_) {
            stage_ = Stage::hidden;
            return true;
        }
        break;
    default: break;
    }
    return false;
}

std::size_t SlotMachine::frame_index(double now_ms) const {
    const double t = std::max(0.0, now_ms - start_ms_);
    switch (stage_) {
    case Stage::waiting: return std::size_t(std::floor(t / delay(0) * 2));
    case Stage::spinning: {
        const auto max = act_->actions[1].frames.size() + (success_ ? 7 : 3);
        return std::min(std::size_t(std::floor(t / delay(1))), max);
    }
    case Stage::result: return std::size_t(std::floor(t / delay(success_ ? 2 : 3)));
    default: return 0;
    }
}

const ro::RasterImage* SlotMachine::frame(double now_ms) {
    if (!sprite_ || !act_ || stage_ == Stage::hidden) return nullptr;
    std::size_t action = 0;
    if (stage_ == Stage::spinning) action = 1;
    if (stage_ == Stage::result || stage_ == Stage::closing) action = success_ ? 2 : 3;
    const auto& frames = act_->actions[action].frames;
    if (frames.empty()) return nullptr;
    // Closing keeps the last drawn frame (animations[max % length]).
    const std::size_t index = (stage_ == Stage::closing ? frames.size() : frame_index(now_ms)) % frames.size();
    const auto key = std::make_pair(action, index);
    auto found = cache_.find(key);
    if (found == cache_.end()) {
        std::vector<ro::DrawCommand> commands;
        // review U4: each layer at its ACT position (SlotMachine.js renderLayer:
        // offset = layer.pos + position), not all at (0, 0).
        for (const auto& layer : frames[index].layers) commands.push_back({0, layer, layer.position.x, layer.position.y});
        const auto drawn = ro::rasterize(commands, [&](std::uint32_t) { return &*sprite_; });
        // SpriteRenderer.bind2DContext(ctx, 140, 165) on the 270 x 260 canvas.
        auto out = canvas(270, 260, ro::Rgba{0, 0, 0, 0});
        ui::blit(out.image, drawn.image, 140 - drawn.origin_x, 165 - drawn.origin_y);
        found = cache_.emplace(key, std::move(out)).first;
    }
    return &found->second;
}

bool SlotMachine::contains(float mx, float my, int screen_w, int screen_h) const {
    if (stage_ == Stage::hidden || !sprite_) return false;
    const float x = left(screen_w), y = top(screen_h);
    return mx >= x && my >= y && mx < x + 270 && my < y + 260;
}
