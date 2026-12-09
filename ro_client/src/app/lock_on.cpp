#include "app/lock_on.hpp"

#include "ui/game_cursor.hpp"

#include "ro/grf.hpp"

#include <cmath>
#include <exception>
#include <iostream>

std::size_t LockOnArrow::frame_at(double elapsed_ms, double delay_ms, std::size_t frames) {
    if (frames == 0) return 0;
    // EntityAttachments.js: delay = Math.max(1, ...); animIndex = floor(elapsed / delay);
    // repeat: animations[animIndex % animations.length].
    const double delay = std::max(1.0, delay_ms);
    const auto index = std::floor(std::max(0.0, elapsed_ms) / delay);
    return std::size_t(std::fmod(index, double(frames)));
}

bool LockOnArrow::build(const ro::Sprite& sprite, const ro::Animation& animation) {
    frames_.clear();
    const auto type = std::size_t(game_cursor::LOCK);
    // renderAttachment: frame %= act.actions.length.
    if (animation.actions.empty()) return false;
    const auto& action = animation.actions[type % animation.actions.size()];
    for (const auto& frame : action.frames) {
        std::vector<ro::DrawCommand> commands;
        // EntityRender.js renderLayer: offset = layer.pos + position (0, 0).
        for (const auto& layer : frame.layers) commands.push_back({0, layer, layer.position.x, layer.position.y});
        frames_.push_back(ro::rasterize(commands, [&](std::uint32_t) { return &sprite; }));
    }
    // Action.js: delay = readFloat() * 25; attachment.delay is not set.
    delay_ms_ = double(action.interval) * 25.0;
    if (delay_ms_ <= 0) delay_ms_ = 100;
    return !frames_.empty();
}

void LockOnArrow::load(const ro::Vfs& files) {
    if (tried_) return;
    tried_ = true;
    const auto spr = files.read("data/sprite/cursors.spr");
    const auto act = files.read("data/sprite/cursors.act");
    if (!spr || !act) {
        std::cerr << "lock-on: data/sprite/cursors.spr / .act not found\n";
        return;
    }
    try {
        build(ro::read_spr(*spr), ro::read_act(*act));
    } catch (const std::exception& error) {
        std::cerr << "lock-on: " << error.what() << '\n';
        frames_.clear();
    }
}

const ro::RasterImage* LockOnArrow::image(std::uint32_t target, double now_ms) {
    if (target != target_) {
        target_ = target;
        start_ms_ = now_ms; // attachments.add: startTick
    }
    if (!target || frames_.empty()) return nullptr;
    return &frames_[frame_at(now_ms - start_ms_, delay_ms_, frames_.size())];
}
