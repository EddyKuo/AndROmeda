#include "world/companion_follow.hpp"

#include "world/cart_follow.hpp"

#include <algorithm>
#include <array>
#include <cmath>

namespace companion_follow {
namespace {

// actor.rs: TICK, TICK_MS.
constexpr double follow_tick_ms = 1000.0 / 60, dive_tick_ms = 16;
// FALCON_START, WARG_START: two and three cells behind the owner.
constexpr double falcon_start = 10, warg_start = 15;
// FALCON_ARRIVED, FALCON_FAR, FALCON_NEAR.
constexpr double arrived = 25, far_off = 12, near_by = 3;
// WARG_WAIT, WARG_RUN, WARG_CATCH, WARG_STOP.
constexpr double warg_wait = 15, warg_run = 0.7, warg_catch = 15.7, warg_stop = 14.9;
// Farther than this it did not walk there: the owner was warped on the same map (our choice; actor.rs lets it fly in).
constexpr double lost = 150;

struct Spot {
    double x, z;
};

double apart(Spot a, Spot b) { return std::hypot(b.x - a.x, b.z - a.z); }
Spot toward(Spot from, Spot to, double share) {
    return {from.x + (to.x - from.x) * share, from.z + (to.z - from.z) * share};
}
// What a share taken each tick comes to over so many ticks.
double over(double share, double ticks) { return 1 - std::pow(1 - share, ticks); }
Spot advance(Spot from, Spot to, double distance) {
    const double way = apart(from, to);
    return way <= distance || way < 1e-4 ? to : toward(from, to, distance / way);
}

Spot behind(const Owner& owner, double reach) {
    // As cart_follow::behind.
    const double angle = (6 - double(owner.direction % 8)) * (3.14159265358979323846 / 4);
    return {owner.x - std::cos(angle) * reach, owner.z - std::sin(angle) * reach};
}

// actor.rs falcon_step.
Spot falcon_step(Spot at, Spot owner, bool& arriving, double ticks) {
    const double way = apart(at, owner);
    if (arriving && way > arrived) return toward(at, owner, over(1.0 / 25, ticks));
    arriving = false;
    if (way > far_off) return advance(at, owner, ticks);
    if (way > near_by) return toward(at, owner, over(1.0 / 20, ticks));
    return at;
}

// actor.rs warg_step.
Spot warg_step(Spot at, Spot owner, bool& ran, double ticks) {
    ran = apart(at, owner) > warg_wait;
    if (!ran) return at;
    const Spot next = advance(at, owner, warg_run * ticks);
    const double left = apart(next, owner);
    return left < warg_catch && left > 1e-4 ? toward(owner, next, warg_stop / left) : next;
}

template <std::size_t N> bool one_of(const std::array<std::uint32_t, N>& jobs, std::uint32_t job) {
    return std::ranges::find(jobs, job) != jobs.end();
}

// Baby Hunter; Baby Ranger (on foot, riding); Rangers (grown-up, reborn, baby); Windhawk (on foot, riding).
constexpr std::array<std::uint32_t, 1> baby_falcon{4034};
constexpr std::array<std::uint32_t, 2> baby_warg{4098, 4111};
constexpr std::array<std::uint32_t, 3> owl{4056, 4062, 4098};
constexpr std::array<std::uint32_t, 2> windhawk{4257, 4278};

} // namespace

bool out(Kind kind, std::uint32_t option) {
    if (kind == Kind::falcon) return (option & 0x10) != 0;
    return (option & 0x100000) != 0 && (option & 0x200000) == 0;
}

std::vector<Art> pictures(Kind kind, std::uint32_t job) {
    std::vector<Art> tries;
    const auto add = [&](const std::string& spr, const std::string& act) { tries.push_back({spr + ".spr", act + ".act"}); };
    const auto same = [&](const std::string& path) { add(path, path); };
    if (kind == Kind::warg) {
        if (one_of(windhawk, job)) same("data/sprite/이팩트/windhawk_wolf");
        if (one_of(baby_warg, job)) add("data/sprite/몬스터/워그", "data/sprite/몬스터/베이비워그");
        same("data/sprite/몬스터/워그");
        return tries;
    }
    if (one_of(windhawk, job)) same("data/sprite/이팩트/windhawk_hawk");
    if (one_of(baby_falcon, job)) add("data/sprite/이팩트/매", "data/sprite/이팩트/베이비매");
    if (one_of(owl, job)) same("data/sprite/이팩트/owl");
    if (job == 4012) same("data/sprite/이팩트/매2"); // Sniper
    same("data/sprite/이팩트/매");
    same("data/sprite/몬스터/매");
    return tries;
}

float shadow(Kind kind, std::uint32_t job) {
    if (kind == Kind::falcon) return 0;
    return one_of(baby_warg, job) ? 1.0f : 2.0f;
}

double raise_above(double falcon_bottom, double label_top, double pixels_per_unit) {
    constexpr double gap = 2, most = 60; // pixels; units, when the camera looks straight down
    if (pixels_per_unit <= 0) return 0;
    return std::clamp((falcon_bottom - (label_top - gap)) / pixels_per_unit, 0.0, most);
}

void Follower::play(Entry& entry, std::size_t action, double now_ms) {
    if (entry.place.action == action) return;
    entry.place.action = action;
    entry.place.since_ms = now_ms;
}

// actor.rs Companion::tick, 16 ms: down in ten steps, then level. At 25 actor.rs has the climb flip by -1.9 a tick,
// which leaves the falcon a thousand units under the ground; ours turns back there (our choice).
void Follower::tick(Entry& entry) {
    auto& at = entry.place;
    if (!entry.dive) {
        entry.count = entry.count % 6 == 0 ? 1 : entry.count + 1;
        at.lift += (entry.height - at.lift) / 25;
        if (std::abs(at.lift - entry.height) < 0.01) at.lift = entry.height;
        return;
    }
    if (entry.count >= 25) {
        entry.dive.reset();
        entry.count = 0;
        entry.arriving = true;
        return;
    }
    at.x += entry.dive->x, at.z += entry.dive->z;
    if (entry.count < 10) at.lift += entry.dive->y;
    ++entry.count;
}

const Place& Follower::update(std::uint32_t owner_id, Kind kind, const Owner& owner, double now_ms) {
    auto [it, fresh] = entries_.try_emplace({owner_id, kind});
    auto& entry = it->second;
    auto& at = entry.place;
    const bool falcon = kind == Kind::falcon;
    const Spot leader{owner.x, owner.z};
    if (fresh || (!entry.dive && apart({at.x, at.z}, leader) > lost) || now_ms < entry.stepped_ms) {
        const Spot start = behind(owner, falcon ? falcon_start : warg_start);
        entry = {};
        at = {start.x, start.z, falcon ? falcon_height + owner.raise : 0, owner.direction % 8, falcon ? walk : idle, now_ms,
              false};
        entry.stepped_ms = entry.counted_ms = now_ms;
        entry.arriving = falcon;
    }
    entry.seen = true;
    entry.height = falcon_height + owner.raise;
    const double ticks = (now_ms - entry.stepped_ms) / follow_tick_ms;
    entry.stepped_ms = now_ms;
    if (falcon) {
        const int whole = int(std::min((now_ms - entry.counted_ms) / dive_tick_ms, 10000.0));
        for (int i = 0; i < whole; ++i) tick(entry);
        entry.counted_ms += whole * dive_tick_ms;
        at.still = entry.dive.has_value();
        if (entry.dive) { // away from its owner, on the one gliding frame
            at.direction = cart_follow::direction_from(at.x - leader.x, at.z - leader.z);
            play(entry, walk, now_ms);
            return at;
        }
        const Spot next = falcon_step({at.x, at.z}, leader, entry.arriving, ticks);
        at.x = next.x, at.z = next.z;
        play(entry, entry.arriving ? walk : idle, now_ms);
    } else {
        bool ran = false;
        const Spot next = warg_step({at.x, at.z}, leader, ran, ticks);
        at.x = next.x, at.z = next.z;
        play(entry, owner.dead ? dead : ran ? walk : idle, now_ms);
    }
    if (apart({at.x, at.z}, leader) > 1e-3) {
        at.direction = cart_follow::direction_from(leader.x - at.x, leader.z - at.z);
    }
    return at;
}

void Follower::dive(std::uint32_t owner_id, double x, double z, double height) {
    const auto it = entries_.find({owner_id, Kind::falcon});
    if (it == entries_.end()) return;
    auto& entry = it->second;
    const auto& at = entry.place;
    // Another hit turns it to the new target from where it is.
    entry.dive = Dive{(x - at.x) / 10, (height - at.lift) / 10, (z - at.z) / 10};
    entry.count = 0;
}

void Follower::sweep() {
    std::erase_if(entries_, [](const auto& entry) { return !entry.second.seen; });
    for (auto& [id, entry] : entries_) entry.seen = false;
}

} // namespace companion_follow
