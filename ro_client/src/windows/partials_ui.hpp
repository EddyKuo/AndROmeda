#pragma once

#include "windows/partials_db.hpp"
#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include "ro/protocol.hpp"
#include "ro/sprite.hpp"
#include "ro/texture.hpp"

#include <algorithm>
#include <array>
#include <cstdint>
#include <deque>
#include <functional>
#include <map>
#include <memory>
#include <optional>
#include <string>
#include <utility>
#include <vector>

// The windows of ui-partials: item information, whisper boxes, Private
// Airship payment, the yes / no prompt and the forging material step of
// MakeItemSelection. Layouts follow the roBrowserLegacy components named on
// each class; the look is this project's own (ui_panel.hpp).

// UI/Components/ItemInfo/ItemInfo.js: picture (collection/<resource>.bmp),
// name, description with ^RRGGBB colours, card slots, rental time. 280 px
// wide; the description area grows the window from 140 to at most 448 px
// (resize()). A click on a card shows that card (addCard's contextmenu).
class ItemInfoWindow {
public:
    enum Action { card = 1, scroll_up, scroll_down, preview, read };
    // ui-polish: the ItemInfo.html .btn_mounting (ItemPreview, updatePreviewButton)
    // and the book of ETC items (addEvent: MakeReadBook), shown when these
    // say so (GameWindows fills them from equip_misc). A click leaves a
    // request for GameWindows (take_request).
    std::function<bool(const ro::protocol::InventoryItem&)> can_preview, has_book;
    enum class Request { none, preview, read };
    Request take_request() { return std::exchange(request_, Request::none); }
    [[nodiscard]] const ro::protocol::InventoryItem& item() const { return item_; }
    ui::Panel panel;
    ItemInfoWindow() { panel.place = {false, 480, 200}; }
    // Opens on this item; the same item again closes (InventoryCommon.js
    // onItemInfo: ItemInfo.uid === item.ITID; here the bag index counts too). Returns whether it is open.
    // in_bag: item.index is a bag index, so the window follows that item's
    // changes; the storage, the cart and lists number theirs on their own.
    bool toggle(const ro::protocol::InventoryItem& item, bool in_bag = false);
    void show(const ro::protocol::InventoryItem& item, bool in_bag = false);
    // Whether it is open on this very item. List rows have no index: their
    // cards and levels tell them apart.
    [[nodiscard]] bool shows(const ro::protocol::InventoryItem& item, bool in_bag) const {
        return panel.place.visible && item_.item_id == item.item_id && item_.index == item.index && in_bag_ == in_bag &&
               item_.cards == item.cards && item_.refine == item.refine && item_.grade == item.grade;
    }
    [[nodiscard]] std::uint32_t item_id() const { return panel.place.visible ? item_.item_id : 0; }
    void refresh(const WindowContext& ctx, const PartialsDb& db);
    void on_hot(const ui::Hot& hot);
    void scroll(int lines) { first_line_ = std::max(0, first_line_ + lines), dirty_ = true; }

private:
    const ro::TextureImage* picture(const WindowContext& ctx, const std::string& resource);
    ro::protocol::InventoryItem item_;
    bool in_bag_ = false;
    Request request_ = Request::none;
    int first_line_ = 0;
    bool dirty_ = true;
    unsigned names_seen_ = 0; // social: SocialData::names_version (the maker's name)
    std::map<std::string, ro::TextureImage> pictures_;
    // review client#38: the description drawn for desc_text_ (desc_rows_ lines).
    ui::Panel desc_;
    std::string desc_text_;
    int desc_rows_ = 0;
};

// UI/Components/WhisperBox/WhisperBox.js: one 280 x 156 window per name,
// opened 20 px further down-right each time (_spawnCounter % 10), at most
// 100 lines, a one-line input (100 characters) sent with Enter, Up / Down
// history, Escape closes.
class WhisperBox {
public:
    enum Action { input = 1 };
    std::string with;
    ui::Panel panel;
    std::deque<std::pair<std::string, ro::Rgba>> lines;
    std::string typed;
    std::vector<std::string> history;
    int history_at = -1;
    int scroll = 0; // lines up from the bottom
    bool focused = false;
    unsigned version = 0, drawn = ~0u;
    void add(std::string text, ro::Rgba color);
    void refresh(const TextRenderer& text);
};

// UI/Components/PrivateAirship/PrivateAirship.js: 208 x 110, one "use
// <item>" button per payment item the client knows, a red notice line for
// the checks before sending and for the server's answer.
class AirshipWindow {
public:
    enum Action { pay = 1 };
    ui::Panel panel;
    std::string target;   // map without extension
    std::string notice;
    bool enabled = true;  // precheck passed
    unsigned seen_result = 0;
    void refresh(const WindowContext& ctx, const std::vector<std::uint32_t>& items);
    void dirty() { drawn_ = false; }

private:
    bool drawn_ = false;
};

// UIManager.showPromptBox / showMessageBox (WinPrompt / WinPopup): text and
// one or two buttons, at ((width - 280) / 2, (height - 120) / 1.5 - 120).
class PromptWindow {
public:
    enum Action { yes = 1, no };
    ui::Panel panel;
    void ask(std::string text, std::function<void()> on_yes, bool two_buttons = true);
    void refresh(const TextRenderer& text, int screen_w, int screen_h);
    void answer(bool yes);

private:
    std::string text_;
    std::function<void()> on_yes_;
    bool two_ = true, drawn_ = false;
};

// UI/Components/MakeItemSelection/MakeItemSelection.js advance(): the
// second step of forging. Title "<item> 製作" (msg 426), the material
// notes of data/metalprocessitemlist.txt (msg 427), and up to three of star
// crumb 1000 (any number) and one of the elemental stones 994-997
// (addMaterial's validMultipleMaterials / validSingleMaterials), put in by a
// double-click in the bag (roBrowser: drag and drop). OK sends
// CZ_REQMAKINGITEM with them as material_ID; Cancel sends item -1.
class ForgeWindow {
public:
    enum Action { ok = 1, cancel, remove };
    ui::Panel panel;
    std::uint32_t item = 0;
    std::vector<std::uint32_t> materials; // item IDs, at most 3
    void open(std::uint32_t item_id);
    // A bag item: added when it is a valid material and the bag still has
    // one more of it. Returns whether it was taken.
    bool add(const ro::protocol::InventoryItem& bag_item);
    void refresh(const WindowContext& ctx, const PartialsDb& db);
    void dirty() { drawn_ = false; }

private:
    bool drawn_ = false;
};

// UTF-8 helpers for the whisper input (100 characters, WhisperBox.js).
namespace partials_text {
[[nodiscard]] std::size_t count(const std::string& s);
void pop(std::string& s);
} // namespace partials_text
