#include "ui/window_stack.hpp"
#include "ui/ui_panel.hpp"

#include <algorithm>

namespace ui_stack {

bool WindowStack::raise(std::string_view key) {
    const auto it = std::ranges::find(order_, key);
    // The place on top: below the window that is kept there.
    const auto top = !pinned_.empty() && key != pinned_ && rank(pinned_) >= 0 ? std::prev(order_.end()) : order_.end();
    if (it == order_.end() || std::next(it) == top) return false;
    // GUIComponent.focus(): the others keep their order, this one goes on top.
    std::rotate(it, std::next(it), top);
    return true;
}

void WindowStack::keep_on_top(std::string_view key) {
    pinned_.clear();
    raise(key);
    if (rank(key) >= 0) pinned_ = key;
}

int WindowStack::rank(std::string_view key) const {
    const auto it = std::ranges::find(order_, key);
    return it == order_.end() ? -1 : int(it - order_.begin());
}

std::optional<std::string> WindowStack::top_at(const std::function<bool(std::string_view)>& contains) const {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        if (contains(*it)) return *it;
    }
    return std::nullopt;
}

void LayerRecorder::begin() {
    on_ = true;
    current_ = std::string(under);
    current_clickable_ = false;
    draws_.clear();
}

void LayerRecorder::reset() {
    on_ = false;
    current_ = std::string(under);
    current_clickable_ = false;
    draws_.clear();
    spare_.clear();
    shown_.clear();
    frames_.clear();
}

void LayerRecorder::tag(std::string_view key, bool clickable) {
    current_ = std::string(key);
    current_clickable_ = clickable;
}

bool LayerRecorder::capture(const ro::RasterImage& image, float x, float y, bool panel_clickable) {
    if (!on_) return false;
    // The smallest spare image with room for both pictures; the assignment
    // copies every field and keeps the memory.
    ro::RasterImage kept;
    const auto room = [](const ro::RasterImage& of) { return of.image.pixels.capacity() + of.image.detail.pixels.capacity(); };
    auto best = spare_.end();
    for (auto it = spare_.begin(); it != spare_.end(); ++it) {
        if (it->image.pixels.capacity() < image.image.pixels.size() ||
            it->image.detail.pixels.capacity() < image.image.detail.pixels.size()) continue;
        if (best == spare_.end() || room(*it) < room(*best)) best = it;
    }
    if (best != spare_.end()) {
        std::swap(*best, spare_.back());
        kept = std::move(spare_.back());
        spare_.pop_back();
    }
    kept = image;
    draws_.push_back({current_, std::move(kept), x, y, current_clickable_ || panel_clickable});
    // The panel whose image() this is (ui_panel.hpp last_image): keep its
    // buttons for the control state.
    if (ui::last_image == &image && ui::last_image_panel) {
        auto& d = draws_.back();
        d.panel = true;
        const float left = x - float(image.origin_x), top = y - float(image.origin_y);
        for (const auto& hot : ui::last_image_panel->hots()) {
            d.hots.push_back({left + float(hot.rect.x), top + float(hot.rect.y), float(hot.rect.w), float(hot.rect.h),
                              float(hot.action), float(hot.arg)});
        }
    }
    return true;
}

void LayerRecorder::flush(WindowStack& stack, const std::function<void(const Draw&)>& draw) {
    on_ = false;
    std::set<std::string> now;
    for (const auto& d : draws_) {
        if (d.key == under || d.key == over) continue;
        // append -> focus: a window that was not drawn last frame opened.
        if (now.insert(d.key).second && !shown_.contains(d.key)) stack.raise(d.key);
    }
    shown_ = std::move(now);
    // window-chrome: each window's largest image is its outline.
    frames_.clear();
    panels_.clear();
    for (const auto& d : draws_) {
        if (!d.panel) continue;
        panels_[d.key].push_back({{d.x - float(d.image.origin_x), d.y - float(d.image.origin_y),
                                   float(d.image.image.width), float(d.image.image.height)},
                                  d.hots});
    }
    std::map<std::string, float> area;
    for (const auto& d : draws_) {
        if (d.key == under || d.key == over) continue;
        const float w = float(d.image.image.width), h = float(d.image.image.height);
        if (w * h <= area[d.key]) continue;
        area[d.key] = w * h;
        frames_[d.key] = {d.x - float(d.image.origin_x), d.y - float(d.image.origin_y), w, h};
    }
    const auto draw_key = [&](std::string_view key) {
        const auto frame = frames_.find(std::string(key));
        if (around && frame != frames_.end()) around(frame->first, frame->second, false);
        for (const auto& d : draws_) {
            if (d.key == key) draw(d);
        }
        if (around && frame != frames_.end()) around(frame->first, frame->second, true);
    };
    draw_key(under);
    for (const auto& key : stack.order()) draw_key(key);
    // Keys the stack does not know (none expected): above the windows, as drawn.
    for (const auto& d : draws_) {
        if (d.key != under && d.key != over && stack.rank(d.key) < 0) draw(d);
    }
    draw_key(over);
    spare_.clear();
    for (auto& d : draws_) spare_.push_back(std::move(d.image));
    draws_.clear();
}

WindowStack& stack() {
    static WindowStack instance;
    return instance;
}

LayerRecorder& recorder() {
    static LayerRecorder instance;
    return instance;
}

} // namespace ui_stack
