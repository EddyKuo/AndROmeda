#pragma once

#include <cstddef>
#include <cstdint>
#include <filesystem>
#include <iosfwd>
#include <map>
#include <string>
#include <unordered_map>
#include <utility>
#include <vector>

// What each monster drops, how often, and where the server lets it appear
// (docs/3-features/33-ui/336-world-map-monsters.md section 7), as
// tools/datagen/build_mob_drops.py writes it from the server's own files
// (mob_drops.tsv beside appearance_db.json): no packet tells the client.
// No GL here, so it is unit tested (ro_client/tests/mob_drops_test.cpp).
class MobDropDb {
public:
    // Rates are of 100000: map_drops.yml counts so, mob_db.yml of 10000.
    static constexpr int rate_max = 100000;

    struct Drop {
        std::uint32_t item = 0;
        int rate = 0;
        bool mvp = false; // MvpDrops: goes to the MVP's bag, no level penalty (level_penalty.yml has no type for it)
        bool here = false; // map_drops.yml: falls on this map only
    };
    struct Mob {
        std::string name;
        int level = 0;
        bool fixed = false; // MD_FIXEDITEMDROP: no level penalty (pc.cpp pc_level_penalty_mod)
        std::vector<Drop> drops; // the most frequent first, MVP rewards after the others
    };
    // One monster of a map: its spawn lines added up.
    struct Spawn {
        std::uint32_t mob = 0;
        int amount = 0;
        int respawn_ms = 0; // of the line that is back first; the server adds a random part to some
        bool mvp = false;
    };
    // One place to get an item.
    struct Source {
        std::string map;
        Spawn spawn;
        int rate = 0; // for this hero level
        bool mvp = false;
    };

    std::size_t load(const std::filesystem::path& file); // how many rows; 0 without the file
    std::size_t read(std::istream& in);
    [[nodiscard]] bool loaded() const { return !mobs_.empty(); }

    [[nodiscard]] const Mob* mob(std::uint32_t id) const;
    [[nodiscard]] const std::map<std::uint32_t, Mob>& mobs() const { return mobs_; }
    // The monsters the server's scripts put on map (normalized name); null: no line names it.
    [[nodiscard]] const std::vector<Spawn>* spawns(const std::string& map) const;
    // The maps a monster appears on, the most of them first.
    [[nodiscard]] std::vector<std::pair<std::string, Spawn>> places(std::uint32_t mob) const;
    // What a monster drops on map, that map's own drops included ("" for none).
    [[nodiscard]] std::vector<Drop> drops(std::uint32_t mob, const std::string& map) const;

    // level_penalty.yml Type Drop: percent for monster level - hero level.
    // hero_level 0: unknown, 100.
    [[nodiscard]] int penalty(const Mob& mob, int hero_level) const;
    // A drop's rate for this hero (mob.cpp mob_getdroprate: at least 1 of the
    // table's own unit). The server's rate settings and the hero's bonuses
    // are not known here.
    [[nodiscard]] int rate(const Mob& mob, const Drop& drop, int hero_level) const;

    // The same, two entries of one item put together (a Poporing has two of Green Herb): the chance of at least one.
    struct Chance {
        std::uint32_t item = 0;
        int rate = 0;
        bool mvp = false;
    };
    [[nodiscard]] std::vector<Chance> chances(std::uint32_t mob, const std::string& map, int hero_level) const;

    // Where item drops. First the monsters that are back within a minute, by
    // rate; then the others, by rate (this project's own order: a 50 % herb
    // that is there twice an hour is no place to gather).
    [[nodiscard]] std::vector<Source> sources(std::uint32_t item, int hero_level) const;
    // Every item some monster drops, in ID order.
    [[nodiscard]] std::vector<std::uint32_t> items() const;

private:
    std::map<std::uint32_t, Mob> mobs_;
    std::unordered_map<std::string, std::vector<Spawn>> spawns_;
    // map -> monster (0: every one) -> its drops there
    std::unordered_map<std::string, std::multimap<std::uint32_t, Drop>> map_drops_;
    std::map<int, int> penalty_; // the steps of the table
};

namespace mob_drops {

inline constexpr int soon_ms = 60000;

// 27500 -> "27.5%", 10 -> "0.01%", 5 -> "0.005%".
[[nodiscard]] std::string percent(int rate);
// 5000 -> "5 秒", 1800000 -> "30 分", 7200000 -> "2 小時", 0 -> "馬上".
[[nodiscard]] std::string respawn(int ms);

} // namespace mob_drops
