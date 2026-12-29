#include "login/login_ui.hpp"

#include "ro/paperdoll.hpp"
#include "ui/line_break.hpp"
#include "world/doll_look.hpp"
#include "world/weapon_look.hpp"

#include <algorithm>
#include <iostream>

namespace login_ui {

namespace {

// Bytes of the UTF-8 character starting at s[at].
std::size_t utf8_length(std::string_view s, std::size_t at) {
    const auto c = static_cast<unsigned char>(s[at]);
    const std::size_t n = c < 0x80 ? 1 : (c >> 5) == 6 ? 2 : (c >> 4) == 14 ? 3 : (c >> 3) == 30 ? 4 : 1;
    return std::min(n, s.size() - at);
}

} // namespace

void Field::type(std::string_view text) {
    for (std::size_t at = 0; at < text.size();) {
        const auto n = utf8_length(text, at);
        const auto piece = text.substr(at, n);
        at += n;
        if (digits_only && (piece.size() != 1 || piece[0] < '0' || piece[0] > '9')) continue;
        if (piece.size() == 1 && static_cast<unsigned char>(piece[0]) < 0x20) continue;
        if (value.size() + piece.size() > max_bytes) break;
        value += piece;
    }
}

void Field::erase() {
    if (value.empty()) return;
    std::size_t at = value.size() - 1;
    while (at > 0 && (static_cast<unsigned char>(value[at]) & 0xc0) == 0x80) --at;
    value.erase(at);
}

void centred(ro::TextureImage& out, const TextRenderer& text, const std::string& s, float size, ro::Rgba color,
             const ui::Rect& r) {
    const auto img = text.render(s, size, color);
    ui::blit(out, img.image, r.x + (r.w - int(img.image.width)) / 2, r.y + (r.h - int(img.image.height)) / 2);
}

void button(ro::TextureImage& out, const TextRenderer& text, const ui::Rect& r, const std::string& label, bool hover,
            bool enabled, ro::Rgba face) {
    const ro::Rgba fill = !enabled ? disabled_face : hover ? hover_face : face;
    ui::fill(out, r.x, r.y, r.w, r.h, fill);
    ui::frame(out, r.x, r.y, r.w, r.h, enabled ? ui::border : ui::slot_edge);
    centred(out, text, label, 14, enabled ? ui::white : ui::dim, r);
}

void field(ro::TextureImage& out, const TextRenderer& text, const ui::Rect& r, const Field& value, bool focused,
           bool caret) {
    ui::fill(out, r.x, r.y, r.w, r.h, field_bg);
    ui::frame(out, r.x, r.y, r.w, r.h, focused ? focus_edge : field_edge);
    std::string shown;
    if (value.secret) {
        for (std::size_t at = 0; at < value.value.size(); at += utf8_length(value.value, at)) shown += '*';
    } else {
        shown = value.value;
    }
    int x = r.x + 8;
    if (!shown.empty()) {
        const auto img = text.render(shown, 15, ui::white);
        // Keep the end of a long value in view.
        const int room = r.w - 18;
        const int w = int(img.image.width);
        if (w > room) {
            // dpi-scale: blit_part also cuts the sharper copy.
            ui::blit_part(out, img.image, x, r.y + (r.h - int(img.image.height)) / 2, w - room, 0, room,
                          int(img.image.height));
            x += room;
        } else {
            ui::blit(out, img.image, x, r.y + (r.h - int(img.image.height)) / 2);
            x += w;
        }
    }
    if (focused && caret) ui::fill(out, x + 1, r.y + 6, 2, r.h - 12, focus_edge);
}

std::vector<std::string> wrap(const TextRenderer& text, const std::string& s, float size, int width) {
    std::vector<std::string> lines;
    std::string line;
    for (std::size_t at = 0; at < s.size();) {
        const auto n = utf8_length(s, at);
        const auto piece = s.substr(at, n);
        at += n;
        if (piece == "\n") {
            lines.push_back(line);
            line.clear();
            continue;
        }
        const auto candidate = line + piece;
        if (!line.empty() && int(text.render(candidate, size, ui::white).image.width) > width) {
            const auto rest = piece == " " ? std::string{} : line.substr(line_break::cut(line, piece));
            lines.push_back(line.substr(0, line.size() - rest.size()));
            line = piece == " " ? std::string{} : rest + piece;
        } else {
            line = candidate;
        }
    }
    if (!line.empty() || lines.empty()) lines.push_back(line);
    return lines;
}

Panel::Panel(const TextRenderer& text, int px, int py, int w, int h, const std::string& title, const std::string& hint)
    : image(ui::window(text, w, h, title, hint)), x(px), y(py) {}

const ui::Rect& Panel::control(const std::string& id, ui::Rect local, bool enabled) {
    controls.push_back({id, {local.x + x, local.y + y, local.w, local.h}, enabled});
    local_ = local;
    return local_;
}

const Panel::Control* Panel::find(const std::string& id) const {
    for (const auto& c : controls) {
        if (c.id == id) return &c;
    }
    return nullptr;
}

bool Panel::hovered(const std::string& id, std::optional<ui::Rect> mouse) const {
    const auto* c = find(id);
    return c && mouse && c->rect.contains(mouse->x, mouse->y);
}

const Panel::Control* Panel::at(int sx, int sy) const {
    for (auto it = controls.rbegin(); it != controls.rend(); ++it) {
        if (it->rect.contains(sx, sy)) return &*it;
    }
    return nullptr;
}

bool Dolls::Key::operator<(const Key& other) const {
    const auto tie = [](const ro::protocol::Look& l) {
        return std::tie(l.job, l.hair, l.weapon, l.shield, l.head_top, l.head_mid, l.head_bottom, l.robe,
                        l.hair_palette, l.body_palette, l.sex);
    };
    return tie(look) < tie(other.look);
}

const ro::RasterImage* Dolls::image(const ro::protocol::Look& look, std::size_t action, unsigned direction,
                                    double elapsed_ms) {
    if (!db_ || !files_) return nullptr;
    const Key key{look};
    auto found = resolved_.find(key);
    if (found == resolved_.end()) {
        std::shared_ptr<const ro::ResolvedAppearance> doll;
        const auto& jobs = db_->jobs();
        if (std::ranges::find(jobs, std::uint32_t(look.job), &ro::JobInfo::id) != jobs.end()) {
            // Same mapping as main.cpp resolve_look (rathena SEX_FEMALE 0, SEX_MALE 1).
            ro::Appearance appearance{look.sex == 0 ? ro::BodyVariant::female : ro::BodyVariant::male, {}, {}, {}};
            const auto set = [&](ro::DollSlot slot, std::uint32_t id, bool always = false) {
                if (always || id > 0) appearance.ids[std::size_t(slot)] = id;
            };
            set(ro::DollSlot::body, look.job, true);
            set(ro::DollSlot::head, look.hair, true);
            set(ro::DollSlot::hat_top, look.head_top);
            set(ro::DollSlot::hat_middle, look.head_mid);
            set(ro::DollSlot::hat_bottom, look.head_bottom);
            set(ro::DollSlot::weapon, weapon_look::doll_id(*db_, look.weapon, appearance.variant, look.job));
            set(ro::DollSlot::shield, doll_look::shield_id(*db_, look.shield, appearance.variant, look.job));
            set(ro::DollSlot::robe, look.robe);
            if (look.body_palette) appearance.body_palette = look.body_palette;
            if (look.hair_palette) appearance.hair_palette = look.hair_palette;
            try {
                doll = std::make_shared<const ro::ResolvedAppearance>(db_->resolve(*files_, appearance));
            } catch (const std::exception& error) {
                std::cerr << "login screen: doll for job " << look.job << ": " << error.what() << '\n';
            }
        }
        found = resolved_.emplace(key, std::move(doll)).first;
    }
    if (!found->second) return nullptr;
    const auto& art = *found->second;
    ro::DollPose pose;
    pose.base_action = action;
    pose.character_direction = direction;
    pose.elapsed_ms = elapsed_ms;
    pose.idle_head_pose = ro::is_head_pose_action(action);
    const auto frame = art.body_frame(pose);
    const auto cache_key = std::tuple{key, action, direction, frame ? frame->frame.frame : std::size_t(0)};
    if (const auto cached = frames_.find(cache_key); cached != frames_.end()) return &cached->second;
    const auto commands = art.compose(pose);
    auto image = ro::rasterize(commands, [&](std::uint32_t asset) -> const ro::Sprite* {
        return asset < art.assets.size() ? &art.assets[asset].sprite : nullptr;
    });
    return &frames_.emplace(cache_key, std::move(image)).first->second;
}

} // namespace login_ui
