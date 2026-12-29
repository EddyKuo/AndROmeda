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

namespace {
// rathena itemdb.hpp CARD0_FORGE, CARD0_CREATE, CARD0_PET: the maker's name or a pet's stands where the cards would.
constexpr std::uint32_t card0_forge = 0x00ff, card0_create = 0x00fe, card0_pet = 0x0100;
bool special(const Item& item) {
    const auto first = item.cards[0];
    return first == card0_forge || first == card0_create || first == card0_pet;
}
// The id of the maker's character stands in the last two (skill_produce_mix).
bool our_own_potion(const Item& item, std::uint32_t char_id) {
    return char_id && item.type == ro::protocol::it_healing && item.cards[0] == card0_create &&
           (item.cards[2] & 0xffff) == (char_id & 0xffff) && (item.cards[3] & 0xffff) == char_id >> 16;
}
} // namespace

std::string sell_refusal(const Item& item, const std::string& name, bool quest_item, std::uint32_t char_id) {
    using namespace ro::protocol;
    if (item.wear_state) return "ProtectedItem: worn";
    if (item.favorite) return "ProtectedItem: a favourite";
    if (item.bind_on_equip) return "ProtectedItem: bound";
    if (item.expire_time) return "ProtectedItem: rented";
    if (item.refine) return "ProtectedItem: refined";
    if (item.grade) return "ProtectedItem: graded";
    const bool carded = std::ranges::any_of(item.cards, [](std::uint32_t card) { return card != 0; });
    if (carded && !our_own_potion(item, char_id)) return "ProtectedItem: cards or a maker's name";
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

bool is_gear(const Item& item) {
    using namespace ro::protocol;
    return (item.type == it_weapon || item.type == it_armor) && item.location != 0 && item.cards[0] != card0_pet;
}

int free_slots(const Item& gear, int slots) {
    if (special(gear)) return 0;
    const auto end = gear.cards.begin() + std::clamp(slots, 0, int(gear.cards.size()));
    return int(std::count(gear.cards.begin(), end, 0u));
}

bool card_fits(const Item& gear, const Item& card) {
    using namespace ro::protocol;
    if (!card.location || !gear.location) return true;
    if (!(gear.location & card.location)) return false;
    const bool weapon = gear.type == it_weapon;
    if (weapon && card.location == equip::hand_l) return false; // a shield's card, on a weapon for the left hand
    constexpr auto both = equip::acc_l | equip::acc_r;
    const auto side = card.location & both; // some go only into one of the two accessories
    return weapon || !side || side == both || (gear.location & both) == side;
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
