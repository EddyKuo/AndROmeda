#pragma once

#include "windows/partials_db.hpp"
#include "windows/partials_hud.hpp"
#include "windows/partials_ui.hpp"
#include "ui/window_context.hpp"

#include <SDL3/SDL_keycode.h>

#include <array>
#include <cstdint>
#include <filesystem>
#include <functional>
#include <memory>
#include <optional>
#include <string>
#include <vector>

// ui-partials: the announce bar, item obtain box, map name banner, item
// information window, whisper boxes, Private Airship window, yes / no
// prompts, the forging material step and the capture slot machine. Kept
// apart from GameWindows so that class only forwards (game_windows.cpp,
// lines marked "partials").
class PartialsWindows {
public:
    PartialsDb db;

    // Reads ui_partials.tsv (tools/datagen/build_ui_partials.py); missing is fine.
    void load(const std::filesystem::path& file);
    // The hero's map, every frame (main.cpp): the map name banner and the
    // airship's start map.
    void set_map(const std::string& map, double now_ms);

    // Right click on a bag item: the item information window
    // (InventoryCommon.js onItemInfo). Returns true when it opened.
    bool bag_right_click(std::uint16_t index, const WindowContext& ctx);
    // The same for an item anywhere else (storage, cart, trade, lists):
    // StorageCommon.js, CartItems.js and Trade.js onItemInfo. in_bag: item.index is a
    // bag index. Returns whether the window is open afterwards.
    bool item_right_click(const ro::protocol::InventoryItem& item, bool in_bag);
    // The item of the top window under a point (the card icons, forging materials).
    [[nodiscard]] std::optional<item_tooltip::Source> item_at(float x, float y) const;
    // Double-click on a bag item while the forging step is open: a material.
    bool bag_double_click(std::uint16_t index, const WindowContext& ctx);
    // npc-links: an <ITEM> / <ITEMLINK> link in the NPC window (NpcBox.js:
    // ItemInfo for that ITID, identified; the same ID again closes it).
    // Returns whether the window is open afterwards.
    bool toggle_item_info(std::uint32_t item_id);

    // "/w NAME" (open a whisper box), "/wbox" (whisper boxes on / off),
    // "/airship [MAP]" (navi_map: the navigation target when MAP is left
    // out), "/iteminfo ITEM_ID", and the confirmations of "/leave" and
    // "/unfriend NAME". Returns true when handled.
    bool command(const std::string& line, const std::string& navi_map, std::string& reply);
    // A command confirmed in a prompt, to run again (main.cpp send_typed).
    std::optional<std::string> take_replay() { return std::exchange(replay_, std::nullopt); }

    bool key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx);
    [[nodiscard]] bool typing() const;
    void text_input(const std::string& utf8);
    bool mouse_down(float x, float y, int clicks, const WindowContext& ctx);
    void mouse_up();
    void mouse_move(float x, float y, int screen_w, int screen_h);
    bool wheel(float x, float y, float dy);
    [[nodiscard]] bool contains(float x, float y) const;

    // Windows, then (top) the announce bar, item obtain box and the slot
    // machine (the map name banner is in draw_under).
    void draw(const WindowContext& ctx, double now_ms, const std::function<void(const ro::RasterImage&, float, float)>& put);
    // The map name banner, under every window (final-polish; game_windows.cpp draw_under).
    void draw_under(const WindowContext& ctx, double now_ms,
                    const std::function<void(const ro::RasterImage&, float, float)>& put);
    // True while the slot machine stands in for the capture window.
    [[nodiscard]] bool slot_machine_shown() const { return slot_.stage() != SlotMachine::Stage::hidden; }

    // ui-polish: the item information window (its preview / read requests)
    // and the whisper alarm sound (버튼소리.wav, WhisperBox.show).
    ItemInfoWindow& item_info() { return info_; }
    [[nodiscard]] const ItemInfoWindow& item_info() const { return info_; }
    std::function<void(const std::string&)> play_sound;
    // A bag item dropped at (x, y): a forging material when the forging step is
    // there. True when the point is on one of these windows.
    bool bag_drop(std::uint16_t index, float x, float y, const WindowContext& ctx);

    // --ui-test helpers: names "iteminfo", "whisper", "airship", "prompt",
    // "forge", "slot"; open takes "iteminfo ITEM_ID", "whisper NAME",
    // "airship MAP".
    [[nodiscard]] bool knows(const std::string& name) const;
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(const std::string& name, int action, int arg) const;
    void open(const std::string& what);
    void bag_item(std::uint32_t item_id) { bag_test_ = item_id; }
    void enter();
    void backspace();

private:
    enum Id { info_id, airship_id, forge_id, prompt_id, count };
    static constexpr int box_base = 1000;
    ui::Panel* panel(int id);
    [[nodiscard]] const ui::Panel* panel(int id) const { return const_cast<PartialsWindows*>(this)->panel(id); }
    WhisperBox* box(int id);
    WhisperBox& open_box(const std::string& name);
    void close_box(int id);
    void raise(int id);
    void focus(WhisperBox* target);
    void send_typed(WhisperBox& b);
    void open_airship(const std::string& map, const WindowContext* ctx);
    void airship_pay(std::uint32_t item, const WindowContext& ctx);
    void forge_answer(bool ok, const WindowContext& ctx);
    void on_hot(int id, const ui::Hot& hot, int clicks, const WindowContext& ctx);
    void follow_server(const WindowContext& ctx, double now_ms);

    ItemInfoWindow info_;
    AirshipWindow airship_;
    ForgeWindow forge_;
    PromptWindow prompt_;
    std::vector<std::unique_ptr<WhisperBox>> boxes_;
    std::vector<int> serials_; // boxes_[i] has id box_base + serials_[i]
    int next_serial_ = 0, spawn_ = 0;
    std::vector<int> order_{info_id, forge_id, airship_id};

    AnnounceBar announce_;
    ObtainBox obtain_;
    MapNameBanner map_name_;
    SlotMachine slot_;

    std::string map_;
    std::optional<std::string> replay_;
    std::string confirmed_;
    std::optional<WindowContext> last_ctx_;
    std::uint32_t bag_test_ = 0;
    int screen_w_ = 1024, screen_h_ = 768;
    unsigned seen_announce_ = 0, seen_obtained_ = 0, seen_airship_ = 0;
    unsigned obtained_names_ = 0; // SocialData::names_version when obtain_ was drawn
    bool hook_installed_ = false; // set after the first session's hook (review U5)
};
