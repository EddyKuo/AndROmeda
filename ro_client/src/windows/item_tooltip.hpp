#pragma once

#include <cstddef>
#include <string>
#include <vector>

// The hover box of an item in the bag or the equipment window: the name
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

// The name line and notes. The description follows them (render code wraps
// it to the box width).
[[nodiscard]] std::vector<std::string> head_lines(const Item& item);

// The note shown when a description was cut.
inline constexpr const char* more_note = "……（右鍵看完整說明）";

} // namespace item_tooltip
