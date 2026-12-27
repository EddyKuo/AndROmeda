#pragma once

#include "windows/equip_misc_data.hpp"
#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <cstdint>
#include <map>
#include <optional>
#include <string>
#include <vector>

namespace ro {
struct SkillInfo;
}

// The windows of ui-equip-misc, drawn with ui::Panel (this project's own
// look, not the official interface images). Each names the roBrowserLegacy
// component it follows; EquipMiscWindows (equip_misc_windows.hpp) owns them.

// Names for rathena equip_pos bits (equip_misc_data.hpp).
struct EquipSlotName {
    std::uint32_t bit;
    const char* name;
};
// The general slots, then costume + shadow ones (the "costume" tab of
// PlayerViewEquip / SwitchEquip, roBrowserLegacy SwitchEquip.html #swapcostume).
[[nodiscard]] const std::vector<EquipSlotName>& general_slots();
[[nodiscard]] const std::vector<EquipSlotName>& costume_slots();
// "上段頭飾" etc. for a location mask (the first bit found), or "".
[[nodiscard]] std::string slot_names(std::uint32_t location);

// Escape.js: the Esc menu. Alive: char select, settings, shortcut settings,
// exit, cancel; dead (Escape.showDeathMenu): save point, char select, exit,
// cancel, plus 原地復活 when siegfried is true.
class EscapeMenu {
public:
    enum Action { savepoint = 1, charselect, settings, hotkeys, exit, cancel, resurrect };
    ui::Panel panel;
    EscapeMenu() { panel.place = {false, 400, 300}; }
    // siegfried: standing_resurrection::offered (a Token of Siegfried or
    // SC_LIGHT_OF_REGENE, outside PK / siege / event PvP zones) adds the
    // .resurection button (Escape.showDeathMenu).
    void refresh(const TextRenderer& text, bool dead, bool siegfried = false);

private:
    int drawn_ = -1;
};

// Under the equipment window (EquipmentCommon.js footer): the "show my
// equipment" check (Equipment.onConfigUpdate(0, value)) and the switch
// button that opens SwitchEquip.
class EquipBar {
public:
    enum Action { show_equip = 1, open_switch, hide_costumes };
    ui::Panel panel;
    void refresh(const WindowContext& ctx);

private:
    std::string drawn_; // review client#32: what the last drawing showed
};

// PlayerViewEquip (PlayerViewEquipCommon.js): the name, the character
// standing (headgear and garment from the worn items' sprites on the shown
// tab, checkEquipLoc), and the worn items by slot with refine and cards.
class PlayerViewWindow {
public:
    enum Action { tab = 1 };
    ui::Panel panel;
    PlayerViewWindow() { panel.place = {false, 240, 120}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot);
    void opened() { drawn_ = ~0u; }

private:
    int tab_ = 0;
    unsigned drawn_ = ~0u;
    int drawn_tab_ = -1;
};

// SwitchEquip.js: the items waiting in the equipment switch by slot; a
// double-click on a row takes it out (onSwitchEquipUnEquip), the button
// sends CZ_REQ_FULLSWITCH and is disabled for 10 s (RequestSwitch). Items
// come in by a double-click in the bag while the window is open (roBrowser:
// dragging onto the window, onDrop: weapons, armour, ammo, identified, not
// damaged).
class SwitchEquipWindow {
public:
    enum Action { row = 1, do_switch, tab };
    ui::Panel panel;
    SwitchEquipWindow() { panel.place = {false, 560, 300}; }
    void refresh(const WindowContext& ctx, double now_ms);
    void on_hot(const ui::Hot& hot, int clicks, const WindowContext& ctx, double now_ms);

private:
    int tab_ = 0;
    std::string drawn_; // review client#32: what the last drawing showed
};

// ItemCompare.js (with ItemInfo.js, which this client has no window for):
// opened by a right click on equipment in the bag; the item and what is worn
// where it goes, side by side. A "preview" button for headgear and garments
// (ItemInfo.js canPreviewItem) opens ItemPreview.
class ItemCompareWindow {
public:
    enum Action { preview = 1 };
    static constexpr int width = 2 * ui::pad + 2 * 230 + 8;
    ui::Panel panel;
    ItemCompareWindow() { panel.place = {false, 300, 160}; }
    // in_bag: item.index is a bag index (the storage and the cart have their own).
    void show(const ro::protocol::InventoryItem& item, bool in_bag = true) {
        item_ = item;
        in_bag_ = in_bag;
        dirty_ = true;
        panel.place.visible = true;
    }
    void refresh(const WindowContext& ctx);
    [[nodiscard]] const std::optional<ro::protocol::InventoryItem>& item() const { return item_; }

private:
    std::optional<ro::protocol::InventoryItem> item_;
    bool in_bag_ = true;
    bool dirty_ = true;
    std::string drawn_; // review client#32: the item and what is worn there, last drawn
};

// ItemPreview.js: the hero standing with the item drawn (applyPreviewItem:
// head bottom / mid / top and garment, costume ones too), turned with the
// arrows (rotatePreview), or without it (resetPreview).
class ItemPreviewWindow {
public:
    enum Action { left = 1, right, toggle };
    ui::Panel panel;
    ItemPreviewWindow() { panel.place = {false, 620, 160}; }
    void show(std::uint32_t item_id, std::uint32_t location) {
        item_id_ = item_id;
        location_ = location;
        direction_ = 0;
        removed_ = false;
        panel.place.visible = true;
    }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot);
    [[nodiscard]] std::uint32_t item_id() const { return item_id_; }

private:
    std::uint32_t item_id_ = 0, location_ = 0;
    unsigned direction_ = 0;
    bool removed_ = false;
    std::string drawn_;
};

// SkillDescription.js: the skill's skilldescript.lub text with its ^RRGGBB
// colours, job lines kept for the hero's lineage (_resolveJobLines), placed
// at the mouse. Opened by a right click on a skill (SkillListCommon.js
// contextmenu); the same skill again closes it.
class SkillDescriptionWindow {
public:
    ui::Panel panel;
    void show(std::uint16_t skill, float x, float y) {
        skill_ = skill;
        at_x_ = x;
        at_y_ = y;
        dirty_ = true;
        panel.place.visible = true;
    }
    [[nodiscard]] std::uint16_t skill() const { return panel.place.visible ? skill_ : 0; }
    void refresh(const WindowContext& ctx, int screen_w, int screen_h);

private:
    std::uint16_t skill_ = 0;
    float at_x_ = 0, at_y_ = 0;
    bool dirty_ = true;
};

// ChatBoxSettings.js: the filters of the active chat tab as on / off
// buttons, "all on", and (this client's own) removing the tab.
class ChatSettingsWindow {
public:
    enum Action { filter = 1, all_on, remove_tab };
    ui::Panel panel;
    ChatSettingsWindow() { panel.place = {false, 480, 200}; }
    void refresh(const TextRenderer& text, const ChatTabs& tabs);
    void on_hot(const ui::Hot& hot, ChatTabs& tabs);

private:
    unsigned drawn_ = ~0u;
};

// MakeArrowSelection.js / MakeItemSelection.js: the list the server sent
// with icons and names; a click selects, OK or a double-click sends, Cancel
// sends -1 (both components' cancel). The material step of
// MakeItemSelection (forging with star crumbs / elemental stones) is
// ForgeWindow in partials_ui.hpp (EquipMiscData::produce_step).
class MakeSelectionWindow {
public:
    enum Action { row = 1, ok, cancel, page };
    ui::Panel panel;
    MakeSelectionWindow() { panel.place = {false, 400, 200}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, int clicks, const WindowContext& ctx);
    void reset() { selected_ = 0, first_ = 0, drawn_.clear(); }

private:
    void pick(EquipMiscData& data);
    std::uint32_t selected_ = 0;
    int first_ = 0;
    std::string drawn_; // review client#32: make_version, selection and page last drawn
};

// MakeReadBook.js: data/book/<item id>.txt (first line "%RRGGBB" the page
// colour, then the text with ^RRGGBB colours), page by page; a right click
// on the book in the bag opens it (roBrowserLegacy: ItemInfo's book button).
class BookWindow {
public:
    enum Action { prev = 1, next, bookmark };
    ui::Panel panel;
    BookWindow() { panel.place = {false, 300, 100}; }
    // Reads the book; false when the item has none.
    bool open(const ro::Vfs& files, std::uint32_t item_id, const std::string& title);
    void refresh(const TextRenderer& text);
    void on_hot(const ui::Hot& hot);
    [[nodiscard]] static bool has_book(const ro::Vfs& files, std::uint32_t item_id);

private:
    std::uint32_t item_ = 0;
    std::string title_;
    ro::Rgba paper_{250, 240, 230, 255};
    std::vector<std::string> raw_lines_;
    std::vector<std::vector<std::string>> pages_; // filled on the first draw (needs the font)
    int page_ = 0;
    std::map<std::uint32_t, int> bookmarks_;      // _BOOK_INFORMATION bookmark, per book
    bool dirty_ = true;
};

// Text with ^RRGGBB colour codes: pieces of one colour.
struct DescPiece {
    std::string text;
    ro::Rgba color;
};
[[nodiscard]] std::vector<DescPiece> desc_pieces(const std::string& line, ro::Rgba base);
// Draws pieces from (x, y top) wrapping at width; returns the lines used.
// With draw false only counts.
int draw_coloured(ui::Panel& panel, const TextRenderer& text, int x, int y, int width, const std::string& line,
                  ro::Rgba base, bool draw = true, float size = 13, int line_h = 17);
