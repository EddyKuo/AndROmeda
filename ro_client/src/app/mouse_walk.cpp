#include "app/mouse_walk.hpp"

#include <algorithm>
#include <cmath>
#include <iomanip>
#include <sstream>

namespace mouse_walk {

// MapEngine.js walkIntervalProcess: the 200 ms guard returns before the timer
// is set again, so a press that close to the last tick sends nothing and
// does not repeat.
bool HoldWalk::fire(double now_ms) {
    if (last_ms_ + guard_ms > now_ms) {
        next_ms_ = -1;
        return false;
    }
    last_ms_ = now_ms;
    next_ms_ = now_ms + interval_ms;
    ++ticks_;
    return true;
}

bool HoldWalk::press(double now_ms) {
    next_ms_ = -1; // onRequestWalk: Events.clearTimeout(_walkTimer)
    return fire(now_ms);
}

void HoldWalk::hasten(double now_ms) {
    if (held()) next_ms_ = std::min(next_ms_, std::max(now_ms, last_ms_ + guard_ms));
}

bool HoldWalk::due(double now_ms) {
    if (next_ms_ < 0 || now_ms < next_ms_) return false;
    return fire(now_ms);
}

std::optional<ro::GridPoint> free_cell(const ro::GatMap& map, ro::GridPoint hero, ro::GridPoint at, int range,
                                       const std::function<bool(ro::GridPoint)>& occupied) {
    // MapEngine.js checkFreeCell / isFreeCell.
    const int x = int(at.x), y = int(at.y);
    const int d_x = int(hero.x) < x ? -1 : 1, d_y = int(hero.y) < y ? -1 : 1;
    for (int r = 0; r <= range; ++r) {
        for (int i = -r; i <= r; ++i) {
            for (int j = -r; j <= r; ++j) {
                const int cx = x + i * d_x, cy = y + j * d_y;
                if (cx < 0 || cy < 0 || cx >= int(map.width()) || cy >= int(map.height())) continue;
                const ro::GridPoint cell{std::uint32_t(cx), std::uint32_t(cy)};
                if (!map.tile(cell).walkable()) continue;
                if (occupied && occupied(cell)) continue;
                return cell;
            }
        }
    }
    return std::nullopt;
}

std::optional<ro::GridPoint> walk_goal(const ro::GatMap& map, ro::GridPoint hero, std::optional<ro::GridPoint> cursor,
                                       const std::function<bool(ro::GridPoint)>& occupied, std::size_t max_steps) {
    if (!cursor || *cursor == hero) return std::nullopt;
    const auto dest = free_cell(map, hero, *cursor, 9, occupied).value_or(*cursor);
    const auto path = map.find_path(hero, dest);
    if (path.size() < 2) return std::nullopt;
    return path[std::min(path.size() - 1, max_steps)];
}

ro::GridPoint cell_at(double x, double z, float cell_size) {
    return {std::uint32_t(std::max(0.0, std::floor(x / cell_size))), std::uint32_t(std::max(0.0, std::floor(z / cell_size)))};
}

Lead lead(double x, double z, ro::GridPoint next, double speed_ms, float cell_size) {
    const double dx = (next.x + 0.5) * cell_size - x, dz = (next.y + 0.5) * cell_size - z;
    return {x, z, std::max(1.0, std::hypot(dx, dz) / cell_size * speed_ms)};
}



Vec3 CameraFollow::update(Vec3 target, double dt_ms, float cell_size) {
    const float dx = target[0] - at_[0], dz = target[2] - at_[2];
    if (!has_ || !smooth_ || std::sqrt(dx * dx + dz * dz) > snap_cells * cell_size) {
        at_ = target;
        has_ = true;
        return at_;
    }
    const float lerp = float(std::min(std::max(dt_ms, 0.0) * 0.006, 1.0)); // Camera.js update
    for (int i = 0; i < 3; ++i) at_[i] += (target[i] - at_[i]) * lerp;
    return at_;
}

bool WalkTrace::open(const std::string& path) {
    out_.open(path, std::ios::trunc);
    if (out_) out_ << "# frame t_ms dt_ms hero_x hero_z cell_x cell_y walking cam_x cam_z | event t_ms text\n";
    return bool(out_);
}

void WalkTrace::frame(double now_ms, double dt_ms, double hero_x, double hero_z, int cell_x, int cell_y, bool walking,
                      Vec3 camera) {
    if (!out_) return;
    out_ << std::fixed << std::setprecision(3) << "frame " << now_ms << ' ' << dt_ms << ' ' << hero_x << ' ' << hero_z
         << ' ' << cell_x << ' ' << cell_y << ' ' << (walking ? 1 : 0) << ' ' << camera[0] << ' ' << camera[2] << '\n';
}

void WalkTrace::note(double now_ms, const std::string& text) {
    if (!out_) return;
    out_ << std::fixed << std::setprecision(3) << "event " << now_ms << ' ' << text << '\n';
}

WalkTrace& trace() {
    static WalkTrace instance;
    return instance;
}

void WalkTest::set_script(const std::string& script) {
    std::stringstream in(script);
    for (std::string step; std::getline(in, step, ';');) {
        step.erase(0, step.find_first_not_of(' '));
        if (!step.empty()) steps_.push_back(step);
    }
}

WalkTest::Step WalkTest::next(double now_ms) {
    Step out;
    if (steps_.empty()) return out;
    if (at_ms_ < 0) at_ms_ = now_ms;
    if (now_ms < at_ms_) return out;
    std::stringstream in(steps_.front());
    steps_.pop_front();
    std::string verb, rest;
    in >> verb;
    std::getline(in, rest);
    const auto xy = [&] {
        const auto comma = rest.find(',');
        if (comma == std::string::npos) return;
        out.x = std::stof(rest.substr(0, comma));
        out.y = std::stof(rest.substr(comma + 1));
    };
    if (verb == "wait") {
        at_ms_ = now_ms + std::stod(rest);
        return out;
    }
    if (verb == "down") out.kind = Step::Kind::down, xy();
    else if (verb == "move") out.kind = Step::Kind::move, xy();
    else if (verb == "up") out.kind = Step::Kind::up;
    else if (verb == "click") out.kind = Step::Kind::click, xy();
    else if (verb == "quit") out.kind = Step::Kind::quit;
    return out;
}

} // namespace mouse_walk
