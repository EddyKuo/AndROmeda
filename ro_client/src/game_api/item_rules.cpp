#include "game_api/item_rules.hpp"

#include <algorithm>
#include <array>
#include <cctype>

namespace client::game_api {

namespace {

// Albums, card boxes, card packs and sealed cards: the item_db_usable entries that open an item group
// (getgroupitem / getrandgroupitem) and have "card" or "album" in their name or their group's
// (rathena db/re/item_db_usable.yml). Sorted.
constexpr std::array card_boxes{
    616, 9581, 12246, 12690, 12691, 12692, 12693, 12694, 12695, 12698, 12817, 13558, 13559, 13560, 13561, 13562,
    13563, 13564, 13565, 13566, 13567, 13568, 13630, 13631, 13632, 13633, 13871, 13872, 13873, 13874, 13875, 13876,
    13877, 13878, 13879, 13880, 13881, 13926, 13927, 13928, 13929, 13930, 13931, 16467, 16468, 16469, 16470, 17013,
    17156, 17159, 17160, 22653, 22654, 22828, 22829, 22844, 22874, 23554, 23684, 23719, 100462, 101074, 102226,
    102767, 102813, 103512, 103657, 104386, 105616, 105617, 200463,
};

std::string lower(std::string s) {
    for (auto& c : s) c = char(std::tolower(static_cast<unsigned char>(c)));
    return s;
}

} // namespace

bool opens_cards(std::uint32_t item_id, const std::string& name) {
    if (std::ranges::binary_search(card_boxes, int(item_id))) return true;
    // Items a server adds later: by the shown name.
    const auto plain = lower(name);
    for (const char* word : {"card", "album", "\u5361\u7247", "\u5361\u518a"}) { // \u5361\u7247: card, \u5361\u518a: album
        if (plain.find(word) != std::string::npos) return true;
    }
    return false;
}

std::string use_refusal(const Item& item, const std::string& name) {
    using namespace ro::protocol;
    if (item.type == it_card) return "ProtectedItem: a card";
    if (item.type != it_healing && item.type != it_usable && item.type != it_delayconsume && item.type != it_cash) {
        return "InvalidParams: not a usable item";
    }
    if (opens_cards(item.item_id, name)) return "ProtectedItem: opens cards";
    if (!item.identified) return "ProtectedItem: not identified";
    return {};
}

std::string sell_refusal(const Item& item, const std::string& name, bool quest_item) {
    using namespace ro::protocol;
    if (item.wear_state) return "ProtectedItem: worn";
    if (item.favorite) return "ProtectedItem: a favourite";
    if (item.bind_on_equip) return "ProtectedItem: bound";
    if (item.expire_time) return "ProtectedItem: rented";
    if (item.refine) return "ProtectedItem: refined";
    if (item.grade) return "ProtectedItem: graded";
    if (std::ranges::any_of(item.cards, [](std::uint32_t card) { return card != 0; })) return "ProtectedItem: cards or a maker's name";
    if (item.option_count || std::ranges::any_of(item.options, [](const Item::Option& o) { return o.index != 0; })) {
        return "ProtectedItem: random options";
    }
    if (item.type == it_card || item.type == it_petegg || item.type == it_petarmor) return "ProtectedItem: a card or a pet's";
    if (quest_item) return "ProtectedItem: a quest needs it";
    // Gear drops unidentified, and a shop pays the same for it. Refine, cards and options were looked at above.
    if (!item.identified && !item.equipment) return "ProtectedItem: not identified";
    if (name.empty()) return "ProtectedItem: nothing is known about it";
    if (opens_cards(item.item_id, name)) return "ProtectedItem: opens cards";
    return {};
}

bool quest_text_names(const std::string& text, std::uint32_t item_id, const std::string& name) {
    // <ITEM>[name]<INFO>909</INFO></ITEM>
    if (text.find("<INFO>" + std::to_string(item_id) + "</INFO>") != std::string::npos) return true;
    if (name.empty()) return false;
    std::string plain; // without ^rrggbb: a name may be coloured in parts
    for (std::size_t i = 0; i < text.size(); ++i) {
        const auto colour = [&] {
            if (text[i] != '^' || i + 6 >= text.size()) return false;
            return std::all_of(text.begin() + std::ptrdiff_t(i) + 1, text.begin() + std::ptrdiff_t(i) + 7,
                               [](unsigned char c) { return std::isxdigit(c) != 0; });
        };
        if (colour()) i += 6;
        else plain += text[i];
    }
    return lower(plain).find(lower(name)) != std::string::npos;
}

} // namespace client::game_api
