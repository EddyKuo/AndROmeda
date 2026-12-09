#include "windows/friend_window.hpp"

#include <algorithm>
#include <vector>

using namespace ui;

namespace {
constexpr int window_w = 220, row_h = 22, footer_h = 22;
} // namespace

int FriendWindow::width() const { return window_w; }

int FriendWindow::height(const FriendsState& state) const {
    const int rows = std::max<int>(1, int(state.friends.size()));
    return title_h + 6 + rows * row_h + footer_h;
}

bool FriendWindow::contains(float mx, float my, const FriendsState& state) const {
    return place.visible && mx >= place.x && my >= place.y && mx < place.x + float(width()) &&
           my < place.y + float(height(state));
}

const ro::RasterImage& FriendWindow::image(const TextRenderer& text, const FriendsState& state) {
    if (drawn_ == state.version && image_.image.width && !ui::stale(image_.image)) return image_;
    drawn_ = state.version;
    const int h = height(state);
    std::size_t online = 0;
    for (const auto& [id, entry] : state.friends) online += entry.online ? 1 : 0;
    image_ = window(text, window_w, h,
                    "好友 " + std::to_string(online) + "/" + std::to_string(state.friends.size()), "Alt+H");
    auto& out = image_.image;
    int y = title_h + 6;
    if (state.friends.empty()) text_left(out, text.render("還沒有好友", 12, dim), pad, y + 16);
    std::vector<const FriendsState::Friend*> rows;
    for (const auto& [id, entry] : state.friends) rows.push_back(&entry);
    std::ranges::stable_sort(rows, [](const auto* a, const auto* b) {
        if (a->online != b->online) return a->online;
        return a->name < b->name;
    });
    for (const auto* entry : rows) {
        fill(out, pad - 2, y + 1, window_w - 2 * pad + 4, row_h - 3, slot_bg);
        fill(out, pad + 2, y + 8, 6, 6, entry->online ? ro::Rgba{90, 210, 100, 255} : ro::Rgba{110, 110, 110, 255});
        text_left(out, text.render(entry->name, 13, entry->online ? white : dim), pad + 14, y + 15);
        text_right(out, text.render(entry->online ? "線上" : "離線", 11, dim), window_w - pad - 2, y + 15);
        y += row_h;
    }
    text_left(out, text.render("/friend 名字　/unfriend 名字", 11, dim), pad, h - 6);
    return image_;
}
