#include "world/cart_follow.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

namespace cart_follow {

int cart_from_option(std::uint32_t option) {
    constexpr std::uint32_t bits[5]{0x8, 0x80, 0x100, 0x200, 0x400}; // CART1..CART5
    for (int i = 0; i < 5; ++i) {
        if (option & bits[i]) return i + 1;
    }
    return 0;
}

bool super_novice(std::uint32_t job) {
    switch (job) {
    case 23:   // SUPERNOVICE
    case 4190: // SUPERNOVICE2
    case 4307: // HYPER_NOVICE
    case 4045: // SUPERNOVICE_B
    case 4191: // SUPERNOVICE2_B
    case 4128: // PORING_SNOVICE
    case 4192: // PORING_SNOVICE2
    case 4172: // PORING_SNOVICE_B
    case 4193: // PORING_SNOVICE2_B
        return true;
    default: return false;
    }
}

int picture(std::uint32_t job, int cart_type) {
    if (super_novice(job)) return 0;
    return std::clamp(cart_type > 0 ? cart_type : 1, 0, 13);
}

std::string sprite_path(int picture) {
    static const char* const names[14]{
        "슈노손수레", "손수레",  "손수레1",      "손수레2",       "손수레3",   "손수레4",  "손수레5",
        "손수레6",    "손수레7", "손수레8",      "선물상자카트", "포링싣은카트", "포링카트", "마도카트"};
    return std::string("data/sprite/이팩트/") + names[std::clamp(picture, 0, 13)];
}

bool mounted(std::uint32_t option, std::uint32_t costume) {
    constexpr std::uint32_t riding = 0x20 | 0x80000 | 0x200000 | 0x400000 | 0x800000 | 0x1000000 | 0x2000000 | 0x4000000;
    return costume != 0 || (option & riding) != 0;
}

unsigned direction_from(double dx, double dy) {
    if (dx == 0 && dy == 0) return 0;
    double dir = std::fmod(-std::atan2(dy, dx) / (std::numbers::pi / 4) + 6, 8.0);
    if (dir < 0) dir += 8;
    return unsigned(std::lround(dir)) % 8;
}

Cart behind(const Owner& owner) {
    const double ret = owner.mounted ? 1.6 : 1.0;
    const double angle = (6 - double(owner.direction % 8)) * (std::numbers::pi / 4);
    return {owner.x - std::cos(angle) * ret, owner.y - std::sin(angle) * ret, owner.direction % 8, false};
}

Cart follow(Cart cart, const Owner& owner) {
    const double ret = owner.mounted ? 1.6 : 1.0;
    const double dx = cart.x - owner.x, dy = cart.y - owner.y;
    const double dist = std::hypot(dx, dy);
    if (dist > 5.0) return behind(owner); // teleport / snap, idle frame 0
    if (dist > ret) {
        const double factor = ret / dist;
        cart.x = owner.x + dx * factor;
        cart.y = owner.y + dy * factor;
        cart.direction = direction_from(owner.x - cart.x, owner.y - cart.y);
    }
    cart.walking = owner.walking && dist > ret;
    return cart;
}

const Cart& Follower::update(std::uint32_t owner_id, const Owner& owner) {
    auto [it, fresh] = carts_.try_emplace(owner_id);
    it->second.cart = fresh ? behind(owner) : follow(it->second.cart, owner);
    it->second.seen = true;
    return it->second.cart;
}

void Follower::sweep() {
    std::erase_if(carts_, [](const auto& entry) { return !entry.second.seen; });
    for (auto& [id, entry] : carts_) entry.seen = false;
}

} // namespace cart_follow
