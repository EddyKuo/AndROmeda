// game_api: the static facts the client's own tables do not have (monster race, size and level, item
// weight, slots and price, skill HP / AP cost and splash, pet and homunculus food) and the names of
// everything, for query.catalog and query.resolve_name (266 §8). Read from agent_catalog.tsv, which
// tools/datagen/build_agent_catalog.py makes from the server's tables. Pure logic; loaded only for a
// plugin host. Without the file the facts are unknown and every name is "unsupported".
#pragma once

#include "game_api/game_port.hpp"

#include <cstdint>
#include <filesystem>
#include <iosfwd>
#include <optional>
#include <string>
#include <string_view>
#include <unordered_map>
#include <vector>

namespace client::game_api {

struct ItemFacts {
    std::string aegis, name, category; // name: as the client shows it, or empty
    int weight = 0;                    // tenths, as the server counts the character's weight
    int slots = 0;
    std::int64_t price = 0; // what an NPC asks before discounts
};
struct MonsterFacts {
    std::string aegis, name;
    int level = 0, race = 0, size = 0, element = 0, element_level = 1; // rathena e_race, e_size, e_element
    bool boss = false;
};
struct SkillFacts {
    std::string aegis, name, target; // target: 266 §13 skills.target
    int max_level = 0;
    // Per level, one entry for all levels, or empty: not known.
    std::vector<int> hp_cost, ap_cost, splash, range;
    [[nodiscard]] static std::optional<int> at(const std::vector<int>& values, int level);
};

class AgentCatalog {
public:
    std::size_t load(const std::filesystem::path& file); // rows read; 0 when missing
    std::size_t read(std::istream& in);
    [[nodiscard]] bool loaded() const { return rows_ > 0; }
    [[nodiscard]] const std::string& version() const { return version_; } // "none" when not loaded

    [[nodiscard]] const ItemFacts* item(std::uint32_t id) const;
    [[nodiscard]] const MonsterFacts* monster(std::uint32_t id) const;
    [[nodiscard]] const SkillFacts* skill(std::uint32_t id) const;
    [[nodiscard]] std::optional<std::uint32_t> pet_food(std::uint32_t monster) const;
    [[nodiscard]] std::optional<std::uint32_t> homunculus_food(std::uint32_t job) const;
    // The skill behind a ground unit type (rathena e_skill_unit_id), when only one skill makes that type.
    [[nodiscard]] std::optional<std::uint32_t> unit_skill(std::uint32_t type) const;
    [[nodiscard]] std::string status_name(std::uint32_t efst) const; // or empty

    // One request of query.resolve_name: {key, status, id | candidates + ids}.
    [[nodiscard]] Json resolve(const std::string& domain, const Json& query) const;
    // One row of query.catalog, or null.
    [[nodiscard]] Json row(const std::string& domain, const Json& id) const;
    [[nodiscard]] static bool known_domain(const std::string& domain);

private:
    struct Entry { // a name's owner; maps have a key instead of a number
        std::uint32_t id = 0;
        std::string map;
    };
    struct Domain {
        std::unordered_map<std::string, std::vector<Entry>> by_name; // folded
    };
    void add_name(const std::string& domain, std::string_view name, const Entry& entry);
    [[nodiscard]] std::string label(const std::string& domain, const Entry& entry) const;
    [[nodiscard]] bool exists(const std::string& domain, std::uint32_t id) const;

    std::size_t rows_ = 0;
    std::string version_ = "none";
    std::unordered_map<std::uint32_t, ItemFacts> items_;
    std::unordered_map<std::uint32_t, MonsterFacts> monsters_;
    std::unordered_map<std::uint32_t, SkillFacts> skills_;
    struct Named {
        std::string aegis, name;
    };
    std::unordered_map<std::uint32_t, Named> statuses_;
    std::unordered_map<std::string, std::string> maps_; // key -> shown name
    std::unordered_map<std::uint32_t, std::uint32_t> pet_food_, homunculus_food_, unit_skills_;
    std::unordered_map<std::string, Domain> names_;
};

// Full and half width, letter case, spaces and kinds of dashes make no difference to a name
// (ro_agent config/catalog.py fold()).
[[nodiscard]] std::string fold_name(std::string_view text);

// The words of ro_agent's values.py for rathena's e_element, e_race and e_size; null outside them.
[[nodiscard]] Json element_name(int element);
[[nodiscard]] Json race_name(int race);
[[nodiscard]] Json size_name(int size);

} // namespace client::game_api
