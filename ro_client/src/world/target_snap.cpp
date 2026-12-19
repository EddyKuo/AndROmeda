#include "world/target_snap.hpp"

#include <algorithm>
#include <cmath>
#include <cstdlib>

namespace target_snap {

float distance(const Box& box, float x, float y) {
    const float dx = std::max({box.left - x, 0.0f, x - box.right});
    const float dy = std::max({box.top - y, 0.0f, y - box.bottom});
    return std::sqrt(dx * dx + dy * dy);
}

std::array<float, 2> centre(const Box& box) {
    return {(box.left + box.right) / 2, (box.top + box.bottom) / 2};
}

Box widen(Box box) {
    const auto [cx, cy] = centre(box);
    const float half = min_box_px / 2;
    box.left = std::min(box.left, cx - half);
    box.right = std::max(box.right, cx + half);
    box.top = std::min(box.top, cy - half);
    box.bottom = std::max(box.bottom, cy + half);
    return box;
}

namespace {

bool inside(const Box& box, float x, float y) {
    return x >= box.left && x <= box.right && y >= box.top && y <= box.bottom;
}

// Under the mouse: the filters client_events.cpp had before the magnet.
bool clickable(const Box& box, const Options& options) {
    if (options.aim != Aim::none) return !box.item && !box.npc;
    return !box.player || box.attackable;
}

// Taken by the magnet.
bool magnetic(const Box& box, const Options& options) {
    const bool monster = !box.item && !box.player && !box.npc;
    switch (options.aim) {
    case Aim::none:
        if (box.item) return options.item_snap;
        return monster && options.snap;
    case Aim::enemy: return options.snap && (monster || (box.player && !box.self && box.attackable));
    case Aim::support: return options.snap && box.player;
    }
    return false;
}

} // namespace

std::optional<Choice> choose(std::span<const Box> boxes, float x, float y, std::optional<Cell> mouse_cell,
                             const Options& options) {
    std::optional<Choice> best;
    for (std::size_t i = 0; i < boxes.size(); ++i) {
        const auto& box = boxes[i];
        if (!clickable(box, options) || !inside(box, x, y)) continue;
        if (!best || box.depth > boxes[best->index].depth) best = Choice{i, false};
    }
    if (best) return best;
    float best_distance = 0;
    for (std::size_t i = 0; i < boxes.size(); ++i) {
        const auto& box = boxes[i];
        if (!magnetic(box, options)) continue;
        const float d = distance(box, x, y);
        const bool near_cell = mouse_cell && std::abs(box.cell_x - mouse_cell->x) <= magnet_cells &&
                               std::abs(box.cell_y - mouse_cell->y) <= magnet_cells;
        if (d > magnet_px && !near_cell) continue;
        if (!best || d < best_distance || (d == best_distance && box.depth > boxes[best->index].depth)) {
            best = Choice{i, true};
            best_distance = d;
        }
    }
    return best;
}

void IdleFrames::sweep() {
    for (auto it = units_.begin(); it != units_.end();) {
        if (!it->second.seen) {
            it = units_.erase(it);
        } else {
            it->second.seen = false;
            ++it;
        }
    }
}

std::optional<std::string> command(std::string_view line, bool& snap, bool& item_snap,
                                   const std::vector<std::string>* messages) {
    const auto text = [&](std::size_t id, const char* fallback) {
        if (messages && id < messages->size() && !(*messages)[id].empty()) return (*messages)[id];
        return std::string(fallback);
    };
    // ProcessCommand.js: the message is picked from the value before the
    // toggle (271 + false = 271, "on").
    if (line == "/snap") {
        const auto reply = snap ? text(msg_snap_on + 1, "攻擊時自動鎖定游標功能關閉")
                                : text(msg_snap_on, "攻擊時自動鎖定游標功能開啟");
        snap = !snap;
        return reply;
    }
    if (line == "/itemsnap") {
        const auto reply = item_snap ? text(msg_item_snap_on + 1, "/itemsnap:撿拾道具時自動鎖定游標功能關閉")
                                     : text(msg_item_snap_on, "/itemsnap:撿拾道具時自動鎖定游標功能開啟");
        item_snap = !item_snap;
        return reply;
    }
    return std::nullopt;
}

} // namespace target_snap
