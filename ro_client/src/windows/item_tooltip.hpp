#pragma once

#include "ro/protocol.hpp"

#include <array>
#include <cstddef>
#include <cstdint>
#include <functional>
#include <optional>
#include <string>
#include <vector>

// The hover box of an item in the bag, the equipment window and (shoptip56)
// every shop list: NPC buy / sell, vending, buying store, market, barter,
// point and cash shops (Source / Spots below): the name
// line, short notes, then the item's description from iteminfo
// (PartialsDb, System/iteminfo_new.lub identifiedDescriptionName /
// unidentifiedDescriptionName). roBrowserLegacy shows the name on hover
// (UI/Components/Inventory/InventoryCommon.js onItemOver) and the
// description only in ItemInfo; showing it on hover is this project's own
// choice (2026-12-10 user request). Pure text, no drawing, so it can be tested.
namespace item_tooltip {

struct Item {
    std::string name;
    int refine = 0;
    int amount = 1;
    bool identified = true;
    bool worn = false;
    bool usable = false;   // healing, usable, cash: "double-click to use"
    bool card = false;
    bool in_equip_window = false; // the equipment window: "double-click to take off"
    bool stored = false;   // the storage or the cart: "double-click to take out"
    // shoptip56: the names of the cards in it, its random options
    // (option_lines) and its enchant grade (1..4 = D..A); a line each when set.
    std::vector<std::string> cards, options;
    int grade = 0;
};

// shoptip56: an item in a shop list as its packet tells it, for the same
// tooltip as the bag (NPC shop, vending, buying store, market, barter,
// point and cash shops). amount 0 or 1 shows no count.
struct Source {
    std::uint32_t item_id = 0;
    int refine = 0, amount = 0, grade = 0;
    bool identified = true;
    std::array<std::uint32_t, 4> cards{};
    ro::protocol::ItemOptions options{};
    int type = -1;              // rathena item type (ItemType); -1: the packet does not tell
    std::uint32_t location = 0; // where it is worn; 0: not worn or not told
};

// The card IDs in an item's four card slots, empty slots left out. None when
// card1 marks a forged or made item or a pet egg (rathena itemdb.hpp
// itemdb_isspecial: CARD0_FORGE 0x00FF, CARD0_CREATE 0x00FE, CARD0_PET
// 0x0100); the slots then hold the maker's data, not cards.
[[nodiscard]] std::vector<std::uint32_t> card_ids(const std::array<std::uint32_t, 4>& cards);

// The character whose name an item carries: who forged or brewed it, or the partner on an engraved wedding ring (rathena
// skill_produce_mix and getnameditem: card 3 and 4 hold the low and the high word of the character's id). 0: nobody's.
[[nodiscard]] std::uint32_t named_after(const std::array<std::uint32_t, 4>& cards);

// The item's name with that character's in it, as roBrowserLegacy src/DB/Items/ItemDatabase.js getItemName builds it for
// a forged weapon ("<very strong> <maker><'s Fire> <name>": card 2 holds 1280 for each Star Crumb plus the element) and
// open-midgard src/item/Item.cpp GetItemName for what else is made ("<maker><'s> <name>"). A wedding ring says whose it
// is without the "'s" and without a space ("SpouseNameWedding Ring", https://irowiki.org/wiki/Marriage_System). name:
// the plain name, message: a row of msgstringtable or the text given for it. The plain name for all other items.
using MessageText = std::function<std::string(std::size_t, const char*)>;
[[nodiscard]] std::string named(std::uint32_t item_id, const std::array<std::uint32_t, 4>& cards, const std::string& name,
                                const std::string& owner, const MessageText& message);

// What each random option does, in twRO's words: text gives the pattern of an
// option ("HIT + %d", "ATK + %d%%"; PartialsDb::option), empty when it has none.
using OptionText = std::function<std::string(int)>;
[[nodiscard]] std::vector<std::string> option_lines(const ro::protocol::ItemOptions& options, const OptionText& text);
// The heading above them.
inline constexpr const char* options_title = "隨機屬性：";

// The tooltip's Item for a shop row; name gives an item's (and a card's) name.
[[nodiscard]] Item item_of(const Source& source, const std::function<std::string(std::uint32_t)>& name,
                           const OptionText& option_text = {});

// The parts of a window that show an item tooltip, in window coordinates.
// Where two overlap the one added last wins (a material inside its row).
class Spots {
public:
    void clear() { spots_.clear(); }
    void add(int x, int y, int w, int h, const Source& source) { spots_.push_back({x, y, w, h, source}); }
    [[nodiscard]] std::optional<Source> at(float x, float y) const;

private:
    struct Spot {
        int x = 0, y = 0, w = 0, h = 0;
        Source source;
    };
    std::vector<Spot> spots_;
};

// The link markup of iteminfo descriptions taken out, the label kept:
// <NAVI>[name]<INFO>map,x,y,...</INFO></NAVI> -> "[name]", and the same for
// URL, ITEM, ITEMLINK and TIPBOX (the forms npc_markup.hpp reads in NPC
// text); also <b>, <i>, <font ...>. ^RRGGBB codes stay. Any other text in
// angle brackets is kept ("<Alt + S>").
[[nodiscard]] std::string strip_links(const std::string& line);

// Description lines with links (strip_links) and the ^RRGGBB colour codes removed, trailing blank
// lines dropped; at most max_lines lines (the last one then says the rest
// is in the item information window).
[[nodiscard]] std::vector<std::string> description_lines(const std::string& description, std::size_t max_lines);

// One card or enchant of an item with what it does.
struct Socket {
    bool enchant = false; // in a slot past the item's card slots
    std::string name;
    std::vector<std::string> effects;
};

// What sits in the card slots, for showing the effects with the item.
// Enchants lie in the slots the item has no card hole for (item_enchant.yml
// slots 3, 2, 1 of an item with fewer holes), so card_slots tells them from
// cards. name and description give an item's iteminfo texts. An effect line
// that only repeats the name ("INT+5") is left out, and so are a card's
// "series / worn on / weight" rows.
[[nodiscard]] std::vector<Socket> sockets(const std::array<std::uint32_t, 4>& cards, int card_slots,
                                          const std::function<std::string(std::uint32_t)>& name,
                                          const std::function<std::string(std::uint32_t)>& description);

// "附魔：name" or "卡片：name".
[[nodiscard]] std::string socket_title(const Socket& socket);

// The name line and notes. The description follows them (render code wraps
// it to the box width).
[[nodiscard]] std::vector<std::string> head_lines(const Item& item);

// The note shown when a description was cut.
inline constexpr const char* more_note = "……（右鍵看完整說明）";

} // namespace item_tooltip
