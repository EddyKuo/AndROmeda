#pragma once

#include "windows/misc_windows.hpp"
#include "ui/window_context.hpp"

#include "ro/sprite.hpp"

#include <SDL3/SDL_keycode.h>

#include <array>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <string>
#include <utility>
#include <vector>

// The windows of ui-equip-misc (misc_windows.hpp), kept apart from
// GameWindows so that class only forwards to this one (game_windows.cpp,
// lines marked "equip_misc"). They draw above the other GameWindows windows.
class EquipMiscWindows {
public:
    // "/viewequip [name]" (CZ_EQUIPWIN_MICROSCOPE for a player in sight, or
    // the hero), "/switchequip" (the switch window). Both are this client's
    // own: roBrowserLegacy opens them from the player's context menu and the
    // equipment window. ctx.equip_misc may be null (offline).
    bool command(const std::string& line, const WindowContext& ctx);
    // Escape closes the top window of these.
    bool key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx);
    // Escape.onKeyDown: Esc with nothing else to close shows / hides the menu.
    void toggle_escape();
    [[nodiscard]] bool escape_open() const { return escape_.panel.place.visible; }
    bool mouse_down(float x, float y, int clicks, const WindowContext& ctx, double now_ms);
    void mouse_up();
    void mouse_move(float x, float y, int screen_w, int screen_h);
    [[nodiscard]] bool contains(float x, float y) const;
    bool wheel(float x, float y, float dy);
    void draw(const WindowContext& ctx, double now_ms,
              const std::function<void(const ro::RasterImage&, float, float)>& put);

    // A double-click on a bag item while the switch window is open adds it
    // there (SwitchEquip onDrop). Returns true when used.
    bool bag_double_click(std::uint16_t index, const WindowContext& ctx);
    // A right click on a bag item: equipment opens ItemCompare, an item with
    // a book (data/book/<id>.txt) opens MakeReadBook. Returns true when used.
    bool bag_right_click(std::uint16_t index, const WindowContext& ctx, const ui::Panel& info);
    // The same for an item anywhere else (storage, cart, trade, lists);
    // in_bag: item.index is a bag index.
    bool item_right_click(const ro::protocol::InventoryItem& item, bool in_bag, const WindowContext& ctx,
                          const ui::Panel& info);
    // The item of the top window under a point (equipment view, switch, compare, making lists).
    [[nodiscard]] std::optional<item_tooltip::Source> item_at(float x, float y) const;
    // ui-polish: a bag item dropped at (x, y) (SwitchEquip onDrop); true
    // when the point is on one of these windows.
    bool bag_drop(std::uint16_t index, float x, float y, const WindowContext& ctx);
    // ui-polish: ItemInfo's preview button (ItemInfo.js toggleItemPreview:
    // the same item again closes) and its book (MakeReadBook).
    [[nodiscard]] static bool can_preview(const ro::protocol::InventoryItem& item, const WindowContext& ctx);
    void toggle_preview(const ro::protocol::InventoryItem& item, float x, float y);
    void open_book(std::uint32_t item_id, const WindowContext& ctx);
    // A right click on a skill row (SkillListCommon.js contextmenu).
    void skill_right_click(std::uint16_t skill, float x, float y);
    // The chat box's settings button (ChatBox.html .opttab).
    void open_chat_settings();

    // Escape's settings and shortcut buttons open GameWindows windows.
    enum class Request { none, settings, hotkeys };
    Request take_request() { return std::exchange(request_, Request::none); }

    // The emotion menu's pictures: one frame of data/sprite/이팩트/emotion.act
    // for the sprite action (Emoticons.js refreshList), or null.
    const ro::TextureImage* emotion_icon(int action);

    // --ui-test helpers (game_windows.cpp): names "escape", "viewequip",
    // "switchequip", "compare", "preview", "skilldesc", "chatset", "make", "book",
    // "equipbar".
    [[nodiscard]] bool knows(const std::string& name) const;
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(const std::string& name, int action, int arg) const;
    void open(const std::string& name);

private:
    enum Id { escape_id, bar_id, view_id, switch_id, compare_id, preview_id, skill_id, chat_id, make_id, book_id, count };
    ui::Panel& panel(int id);
    [[nodiscard]] const ui::Panel& panel(int id) const { return const_cast<EquipMiscWindows*>(this)->panel(id); }
    void raise(int id);
    void on_hot(int id, const ui::Hot& hot, int clicks, const WindowContext& ctx, double now_ms);

    EscapeMenu escape_;
    EquipBar bar_;
    PlayerViewWindow view_;
    SwitchEquipWindow switch_;
    ItemCompareWindow compare_;
    ItemPreviewWindow preview_;
    SkillDescriptionWindow skill_;
    ChatSettingsWindow chat_;
    MakeSelectionWindow make_;
    BookWindow book_;
    std::vector<int> order_{bar_id, view_id, switch_id, compare_id, preview_id, chat_id, book_id, make_id, skill_id,
                            escape_id};
    Request request_ = Request::none;
    EquipMiscData* data_ = nullptr; // from the last draw
    unsigned viewed_seen_ = 0, make_seen_ = 0;
    int screen_w_ = 1024, screen_h_ = 768;
    bool escape_placed_ = false;
    std::map<int, ro::TextureImage> emotion_icons_;
    std::optional<ro::Sprite> emotion_sprite_;
    std::optional<ro::Animation> emotion_act_;
    bool emotion_loaded_ = false;
};
