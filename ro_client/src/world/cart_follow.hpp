#pragma once

// The pushcart drawn behind its owner (render-gaps, docs/9-archive/94-client-features/render-gaps.md §2).
//
// roBrowserLegacy keeps the cart as an entity of its own (Entity.TYPE_CART)
// that follows the owner:
//  - src/Renderer/Entity/Entity.js setCart: the cart's job is 'CART_' + n,
//    n = 0 for a Super Novice, else CartNum || 1; it is put retDist cells
//    behind the owner's facing (angle = (6 - direction) * PI / 4, behind =
//    -cos, -sin), retDist 1.6 when mounted (costume or a riding option bit),
//    else 1.0, facing the owner's way, idle.
//  - src/Renderer/Entity/EntityWalk.js entitiesWalkProcess, every frame:
//    farther than 5 cells -> snap behind as above (idle, frame 0); farther
//    than retDist -> pulled along the line to the owner until retDist away,
//    facing the owner (quantizeDir(offsetToFloatDir(owner - cart)));
//    WALK while the owner walks and the cart is pulled, else IDLE frame 0.
//  - src/Engine/MapEngine/Entity.js: CartNum from the effect state bits
//    CART1-5 (0x8, 0x80, 0x100, 0x200, 0x400) or EFST_ON_PUSH_CART val[0].
//  - src/DB/Items/EquipmentRules.js getCartPath: the picture by number, 0-13.

#include <cstdint>
#include <map>
#include <string>

namespace cart_follow {

// StatusState.EffectState CART1-CART5 -> 1-5; 0 when none is set (first wins,
// as Entity.js checks CART1 first).
[[nodiscard]] int cart_from_option(std::uint32_t option);

// DB.isSuperNovice (src/DB/Jobs/JobGroups.js S_JOBS_SN).
[[nodiscard]] bool super_novice(std::uint32_t job);

// The picture number setCart uses: 0 for a Super Novice, else the type (1
// when 0), capped to 0-13 as getCartPath does.
[[nodiscard]] int picture(std::uint32_t job, int cart_type);

// getCartPath: the sprite under data/sprite/이팩트/ (without .spr / .act).
[[nodiscard]] std::string sprite_path(int picture);

// Mounted (retDist 1.6): a costume, or RIDING 0x20, DRAGON1 0x80000,
// WUGRIDER 0x200000, MADOGEAR 0x400000, DRAGON2-5 0x800000-0x4000000.
[[nodiscard]] bool mounted(std::uint32_t option, std::uint32_t costume = 0);

// RO direction (0 south, 2 west, 4 north, 6 east) from a cell offset:
// EntityWalk.js quantizeDir(offsetToFloatDir(dx, dy)).
[[nodiscard]] unsigned direction_from(double dx, double dy);

struct Owner {
    double x = 0, y = 0; // position in cells (world x, world z) / cell size
    unsigned direction = 0;
    bool walking = false;
    bool mounted = false;
};

struct Cart {
    double x = 0, y = 0; // in cells
    unsigned direction = 0;
    bool walking = false; // WALK action (frames play) or IDLE frame 0
};

// Carts by owner ID: start (setCart) and follow (entitiesWalkProcess).
class Follower {
public:
    // The cart's place this frame; a new owner's cart starts behind it.
    const Cart& update(std::uint32_t owner_id, const Owner& owner);
    // Forget carts whose owner was not updated since the last sweep.
    void sweep();
    [[nodiscard]] std::size_t size() const { return carts_.size(); }

private:
    struct Entry {
        Cart cart;
        bool seen = false;
    };
    std::map<std::uint32_t, Entry> carts_;
};

// The step alone (for tests): the cart after one frame.
[[nodiscard]] Cart follow(Cart cart, const Owner& owner);
[[nodiscard]] Cart behind(const Owner& owner);

} // namespace cart_follow
