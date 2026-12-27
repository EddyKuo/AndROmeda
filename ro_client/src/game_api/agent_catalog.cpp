#include "game_api/agent_catalog.hpp"

#include <algorithm>
#include <array>
#include <charconv>
#include <cmath>
#include <fstream>
#include <istream>

namespace client::game_api {

namespace {

constexpr std::array<const char*, 5> domains{"item", "monster", "skill", "status", "map"};

template <class T> bool number(std::string_view text, T& out) {
    const auto [end, error] = std::from_chars(text.data(), text.data() + text.size(), out);
    return error == std::errc{} && end == text.data() + text.size();
}

std::vector<std::string_view> split(std::string_view line, char by) {
    std::vector<std::string_view> out;
    for (std::size_t at = 0;;) {
        const auto next = line.find(by, at);
        out.push_back(line.substr(at, next == std::string_view::npos ? next : next - at));
        if (next == std::string_view::npos) return out;
        at = next + 1;
    }
}

// "?" and anything that is not a list of numbers: empty, not known.
std::vector<int> levels(std::string_view text) {
    std::vector<int> out;
    for (const auto cell : split(text, ',')) {
        int value = 0;
        if (!number(cell, value)) return {};
        out.push_back(value);
    }
    return out;
}

Json text_or_null(const std::string& text) { return text.empty() ? Json() : Json(text); }

Json level_list(const std::vector<int>& values) {
    if (values.empty()) return {};
    if (values.size() == 1) return Json(values.front());
    Json out{Json::Array{}};
    for (const int value : values) out.push(value);
    return out;
}

// An ID given as a number that is a whole one in range.
std::optional<std::uint32_t> whole(const Json& value) {
    const double n = value.as_number(-1);
    return n >= 0 && n <= 4294967295.0 && n == std::floor(n) ? std::optional(std::uint32_t(n)) : std::nullopt;
}

// "短劍 [3]" -> name and slots.
std::optional<std::pair<std::string, int>> slots_suffix(const std::string& folded) {
    if (folded.size() < 4 || folded.back() != ']' || folded[folded.size() - 3] != '[') return std::nullopt;
    const char digit = folded[folded.size() - 2];
    if (digit < '0' || digit > '9') return std::nullopt;
    return std::pair{folded.substr(0, folded.size() - 3), digit - '0'};
}

template <class Map> auto* pointer(const Map& map, std::uint32_t id) {
    const auto it = map.find(id);
    return it == map.end() ? nullptr : &it->second;
}

} // namespace

std::string fold_name(std::string_view text) {
    std::string out;
    out.reserve(text.size());
    const auto put = [&out](char c) {
        if (c == ' ' || (c >= '\t' && c <= '\r')) return;
        out.push_back(c >= 'A' && c <= 'Z' ? char(c - 'A' + 'a') : c);
    };
    for (std::size_t i = 0; i < text.size();) {
        const auto a = static_cast<unsigned char>(text[i]);
        if ((a & 0xf0) == 0xe0 && i + 2 < text.size()) {
            const unsigned code = (a & 0x0fU) << 12 | (static_cast<unsigned char>(text[i + 1]) & 0x3fU) << 6 |
                                  (static_cast<unsigned char>(text[i + 2]) & 0x3fU);
            if (code >= 0xff01 && code <= 0xff5e) put(char(code - 0xfee0));
            else if (code == 0x3000) {}
            else if ((code >= 0x2010 && code <= 0x2015) || code == 0x2212) put('-');
            else out.append(text.substr(i, 3));
            i += 3;
        } else if (a == 0xc2 && i + 1 < text.size() && static_cast<unsigned char>(text[i + 1]) == 0xa0) {
            i += 2; // no-break space
        } else {
            put(text[i++]);
        }
    }
    return out;
}

std::optional<int> SkillFacts::at(const std::vector<int>& values, int level) {
    if (values.empty() || level < 1) return std::nullopt;
    return values[std::min(values.size(), std::size_t(level)) - 1];
}

bool AgentCatalog::known_domain(const std::string& domain) {
    return std::find(domains.begin(), domains.end(), domain) != domains.end();
}

std::size_t AgentCatalog::load(const std::filesystem::path& file) {
    std::ifstream in(file, std::ios::binary);
    return in ? read(in) : 0;
}

void AgentCatalog::add_name(const std::string& domain, std::string_view name, const Entry& entry) {
    const auto folded = fold_name(name);
    if (folded.empty()) return;
    auto& entries = names_[domain].by_name[folded];
    const bool known = std::any_of(entries.begin(), entries.end(),
                                   [&](const Entry& e) { return e.id == entry.id && e.map == entry.map; });
    if (!known) entries.push_back(entry);
}

std::size_t AgentCatalog::read(std::istream& in) {
    *this = {};
    std::string line;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line.empty() || line.front() == '#') continue;
        const auto cells = split(line, '\t');
        const auto kind = cells[0];
        const auto cell = [&](std::size_t i) { return i < cells.size() ? cells[i] : std::string_view{}; };
        const auto text = [&](std::size_t i) { return std::string(cell(i)); };
        const auto value = [&](std::size_t i) {
            std::int64_t n = 0;
            number(cell(i), n);
            return n;
        };
        if (kind == "version") {
            version_ = text(1);
            continue;
        }
        if (kind == "map") {
            if (cell(1).empty()) continue;
            maps_[text(1)] = text(2);
            add_name("map", cell(1), {0, text(1)});
            add_name("map", cell(2), {0, text(1)});
            ++rows_;
            continue;
        }
        std::uint32_t id = 0;
        if (!number(cell(1), id)) continue;
        if (kind == "item" && cells.size() >= 8) {
            items_[id] = {text(2), text(3), text(4), int(value(5)), int(value(6)), value(7)};
            add_name("item", cell(2), {id, {}});
            add_name("item", cell(3), {id, {}});
        } else if (kind == "mob" && cells.size() >= 10) {
            monsters_[id] = {text(2),       text(3),       int(value(4)), int(value(5)),
                             int(value(6)), int(value(7)), int(value(8)), value(9) != 0};
            add_name("monster", cell(2), {id, {}});
            add_name("monster", cell(3), {id, {}});
        } else if (kind == "skill" && cells.size() >= 10) {
            skills_[id] = {text(2),         text(3),         cell(4) == "?" ? std::string{} : text(4),
                           int(value(5)),   levels(cell(7)), levels(cell(8)),
                           levels(cell(9)), levels(cell(6))};
            add_name("skill", cell(2), {id, {}});
            add_name("skill", cell(3), {id, {}});
        } else if (kind == "status" && cells.size() >= 4) {
            const auto [named, fresh] = statuses_.try_emplace(id, Named{text(2), text(3)});
            if (!fresh && named->second.name.empty()) named->second.name = text(3);
            add_name("status", cell(2), {id, {}});
            add_name("status", cell(3), {id, {}});
        } else if (kind == "petfood") {
            pet_food_[id] = std::uint32_t(value(2));
        } else if (kind == "homfood") {
            homunculus_food_[id] = std::uint32_t(value(2));
        } else if (kind == "unit") {
            unit_skills_[id] = std::uint32_t(value(2));
        } else {
            continue;
        }
        ++rows_;
    }
    return rows_;
}

const ItemFacts* AgentCatalog::item(std::uint32_t id) const { return pointer(items_, id); }
const MonsterFacts* AgentCatalog::monster(std::uint32_t id) const { return pointer(monsters_, id); }
const SkillFacts* AgentCatalog::skill(std::uint32_t id) const { return pointer(skills_, id); }

std::string AgentCatalog::status_name(std::uint32_t efst) const {
    const auto* status = pointer(statuses_, efst);
    return !status ? std::string{} : status->name.empty() ? status->aegis : status->name;
}

std::optional<std::uint32_t> AgentCatalog::pet_food(std::uint32_t monster) const {
    const auto* food = pointer(pet_food_, monster);
    return food ? std::optional(*food) : std::nullopt;
}

std::optional<std::uint32_t> AgentCatalog::homunculus_food(std::uint32_t job) const {
    const auto* food = pointer(homunculus_food_, job);
    return food ? std::optional(*food) : std::nullopt;
}

std::optional<std::uint32_t> AgentCatalog::unit_skill(std::uint32_t type) const {
    const auto* skill = pointer(unit_skills_, type);
    return skill ? std::optional(*skill) : std::nullopt;
}

bool AgentCatalog::exists(const std::string& domain, std::uint32_t id) const {
    if (domain == "item") return items_.contains(id);
    if (domain == "monster") return monsters_.contains(id);
    if (domain == "skill") return skills_.contains(id);
    return domain == "status" && statuses_.contains(id);
}

std::string AgentCatalog::label(const std::string& domain, const Entry& entry) const {
    std::string aegis, name;
    int slots = 0;
    if (domain == "map") {
        aegis = entry.map;
        name = maps_.at(entry.map);
    } else if (const auto* item = domain == "item" ? this->item(entry.id) : nullptr) {
        aegis = item->aegis, name = item->name, slots = item->slots;
    } else if (const auto* monster = domain == "monster" ? this->monster(entry.id) : nullptr) {
        aegis = monster->aegis, name = monster->name;
    } else if (const auto* skill = domain == "skill" ? this->skill(entry.id) : nullptr) {
        aegis = skill->aegis, name = skill->name;
    } else if (const auto* status = domain == "status" ? pointer(statuses_, entry.id) : nullptr) {
        aegis = status->aegis, name = status->name;
    }
    // As ro_agent writes them (config/catalog.py Row.candidate): the quoted part can go into a file as it is.
    auto shown = name.empty() ? aegis : name;
    if (slots) shown += " [" + std::to_string(slots) + "]";
    return "\"" + shown + (domain == "map" ? "" : " #" + std::to_string(entry.id)) + "\"" +
           (name.empty() || aegis.empty() ? "" : "（" + aegis + "）");
}

Json AgentCatalog::resolve(const std::string& domain, const Json& query) const {
    Json out{Json::Object{{"status", "not_found"}}};
    if (!loaded() || !known_domain(domain)) return out.set("status", "unsupported");
    if (query.is_number()) {
        const auto id = whole(query);
        if (id && exists(domain, *id)) {
            out.set("status", "resolved").set("id", *id);
            // Who has only the number wants to read what it is.
            if (const auto name = row(domain, Json(*id))["name"]; name.is_string()) out.set("name", name);
        }
        return out;
    }
    const auto names = names_.find(domain);
    if (names == names_.end()) return out;
    const auto folded = fold_name(query.as_string());
    std::vector<Entry> found;
    if (const auto it = names->second.by_name.find(folded); it != names->second.by_name.end()) {
        found = it->second;
    } else if (const auto part = domain == "item" ? slots_suffix(folded) : std::nullopt) {
        if (const auto bare = names->second.by_name.find(part->first); bare != names->second.by_name.end()) {
            for (const auto& entry : bare->second) {
                if (items_.at(entry.id).slots == part->second) found.push_back(entry);
            }
        }
    }
    const auto id_of = [](const Entry& entry) { return entry.map.empty() ? Json(entry.id) : Json(entry.map); };
    if (found.size() == 1) return out.set("status", "resolved").set("id", id_of(found.front()));
    if (found.empty()) return out;
    std::sort(found.begin(), found.end(),
              [](const Entry& a, const Entry& b) { return a.id != b.id ? a.id < b.id : a.map < b.map; });
    Json candidates{Json::Array{}}, ids{Json::Array{}};
    for (const auto& entry : found) {
        candidates.push(label(domain, entry));
        ids.push(id_of(entry));
    }
    return out.set("status", "ambiguous").set("candidates", candidates).set("ids", ids);
}

Json AgentCatalog::row(const std::string& domain, const Json& id) const {
    const auto named = [&](const std::string& aegis, const std::string& name) {
        return Json(Json::Object{{"id", id}, {"aegis", text_or_null(aegis)}, {"name", text_or_null(name)}});
    };
    if (domain == "map") {
        const auto it = maps_.find(id.as_string());
        return it == maps_.end() ? Json() : named(it->first, it->second);
    }
    const auto number = whole(id);
    if (!number || !exists(domain, *number)) return {};
    if (domain == "item") {
        const auto& item = items_.at(*number);
        return named(item.aegis, item.name)
            .set("category", item.category)
            .set("unitWeight", item.weight)
            .set("slots", item.slots)
            .set("price", (long long)item.price);
    }
    if (domain == "monster") {
        const auto& monster = monsters_.at(*number);
        return named(monster.aegis, monster.name)
            .set("element", element_name(monster.element))
            .set("race", race_name(monster.race))
            .set("size", size_name(monster.size))
            .set("level", monster.level)
            .set("boss", monster.boss);
    }
    if (domain == "skill") {
        const auto& skill = skills_.at(*number);
        return named(skill.aegis, skill.name)
            .set("target", text_or_null(skill.target))
            .set("rangeCells", level_list(skill.range))
            .set("maxLevel", skill.max_level);
    }
    const auto& status = statuses_.at(*number);
    return named(status.aegis, status.name);
}

Json element_name(int element) {
    static constexpr std::array<const char*, 10> names{"neutral", "water", "earth", "fire",  "wind",
                                                       "poison",  "holy",  "dark",  "ghost", "undead"};
    return element >= 0 && element < int(names.size()) ? Json(names[std::size_t(element)]) : Json();
}

Json race_name(int race) {
    static constexpr std::array<const char*, 10> names{"formless", "undead", "brute",     "plant", "insect",
                                                       "fish",     "demon",  "demihuman", "angel", "dragon"};
    return race >= 0 && race < int(names.size()) ? Json(names[std::size_t(race)]) : Json();
}

Json size_name(int size) {
    static constexpr std::array<const char*, 3> names{"small", "medium", "large"};
    return size >= 0 && size < int(names.size()) ? Json(names[std::size_t(size)]) : Json();
}

} // namespace client::game_api
