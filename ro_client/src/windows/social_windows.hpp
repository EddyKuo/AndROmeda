#pragma once

#include "windows/mail_window.hpp" // TypedText
#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"
#include "windows/world_info_db.hpp"

#include <SDL3/SDL_keycode.h>

#include <array>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <string>
#include <utility>
#include <vector>

// The right-click menus (ContextMenu, roBrowserLegacy src/Controls/EntityControl.js
// onContextMenu and PartyFriendsCommon.js onRightClickInfo), the party setup
// window (PartyFriends/PartyHelper), the small party member frames
// (PartyFriends/PartyMemberExternal), the chat room creation window
// (ChatRoomCreate), the title list (EquipmentCommon.js loadTitles) and a guild
// info window for the menu flags, expulsion list and castles (Guild.js
// setAccess / setExpelList / onGuildCastleInfo). Server state comes from
// SocialData (social_data.hpp, ctx.social). The look is this project's own.
// GameWindows forwards to this class (game_windows.cpp, lines marked "social").
class SocialWindows {
public:
    // The achievement table, for the titles they give (world_info_db.hpp).
    const WorldInfoDb* achievements = nullptr;

    // A right click on a player in sight or on the hero's pet (main.cpp).
    struct Target {
        std::uint32_t id = 0;
        std::string name;
        std::uint32_t guild_id = 0;
        bool pet = false;
        // companion-menu: the hero's own homunculus (0) or mercenary (1), -1
        // for neither; aggressive: its AI attacks nearby monsters (homun_ai 2).
        int companion = -1;
        bool aggressive = false;
    };
    void open_unit_menu(const Target& target, float x, float y, const WindowContext& ctx);
    // A right click on the party window; aid is the member row (0: none).
    void open_party_menu(std::uint32_t aid, float x, float y, const WindowContext& ctx);

    // "/chat" (ProcessCommand.js chat), "/title", "/partysetting",
    // "/guildinfo", "/emblemweb FILE", "/resurrect". True when handled.
    bool command(const std::string& line, const WindowContext* ctx, std::string& reply);
    bool key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx);
    [[nodiscard]] bool typing() const { return focus_ != Field::none; }
    void text_input(const std::string& utf8);
    bool mouse_down(float x, float y, int clicks, const WindowContext& ctx);
    // A right click on one of these windows (the party member frames' menu).
    bool right_down(float x, float y, const WindowContext& ctx);
    void mouse_up();
    void mouse_move(float x, float y, int screen_w, int screen_h);
    [[nodiscard]] bool contains(float x, float y) const;
    void draw(const WindowContext& ctx, const std::function<void(const ro::RasterImage&, float, float)>& put);
    std::vector<std::pair<std::string, ui::Placement*>> placements();

    // What GameWindows does for a menu entry (whisper box, pet window).
    struct Request {
        enum class Kind { none, whisper, pet_window, homun_window, merc_window, homun_feed, homun_ai, merc_ai } kind =
            Kind::none;
        std::string name;
    };
    Request take_request() { return std::exchange(request_, {}); }

    // --ui-test helpers: names "context", "confirm", "partysetup", "mini",
    // "chatroom", "title", "guildinfo"; open takes "partysetup", "chatroom",
    // "title", "guildinfo", "partycreate", "partyinvite", "mini AID".
    [[nodiscard]] bool knows(const std::string& name) const;
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(const std::string& name, int action, int arg) const;
    void open(const std::string& what, const WindowContext* ctx);
    void enter(const WindowContext& ctx);
    void backspace();

private:
    // Context menu entries.
    enum Entry {
        e_view_equip = 1, e_trade, e_guild_invite, e_ally, e_hostile, e_whisper, e_friend, e_party_invite,
        e_pet_info, e_pet_feed, e_pet_perform, e_pet_unequip, e_pet_egg, e_mail, e_leave, e_expel, e_leader,
        e_detach, e_attach, e_party_setup, e_party_create, e_party_invite_name, e_adopt, e_comp_info, e_comp_feed,
        e_comp_ai
    };
    enum Action {
        a_entry = 1, a_yes, a_no, a_exp, a_pickup, a_division, a_ok, a_cancel, a_field, a_limit, a_public, a_title,
        a_refresh_bans, a_refresh_info
    };
    enum class Field { none, party_name, room_title, room_pass };
    enum class Mode { setup, create, invite };

    void close_menu() { menu_.place.visible = false; }
    void menu_add(const std::string& label, Entry entry);
    void run(Entry entry, const WindowContext& ctx);
    void confirm(const std::string& text, Entry entry);
    void open_setup(Mode mode, const WindowContext& ctx);
    void submit_setup(const WindowContext& ctx);
    void submit_room(const WindowContext& ctx);
    void on_hot(ui::Panel& panel, const ui::Hot& hot, const WindowContext& ctx);
    std::vector<ui::Panel*> panels(); // bottom to top
    void refresh_mini(std::uint32_t aid, ui::Panel& panel, const WindowContext& ctx);

    // Context menu and its confirmation.
    ui::Panel menu_, confirm_;
    std::string menu_title_;
    std::vector<std::pair<std::string, Entry>> menu_entries_;
    Target target_;
    std::uint32_t member_ = 0; // party menu: the row's account ID
    std::string member_name_;
    std::string confirm_text_;
    Entry confirm_entry_ = e_mail;
    bool menu_dirty_ = false, confirm_dirty_ = false;

    // PartyHelper.
    ui::Panel setup_;
    Mode mode_ = Mode::setup;
    std::uint32_t exp_ = 0;
    bool pickup_ = false, division_ = false;
    TypedText party_name_{{}, 23};

    // PartyMemberExternal frames by account ID.
    std::map<std::uint32_t, ui::Panel> minis_;
    std::map<std::uint32_t, std::string> mini_drawn_; // review U6: what each frame last showed

    // ChatRoomCreate.
    ui::Panel room_;
    TypedText room_title_{{}, 36}, room_pass_{{}, 8};
    int limit_ = 20;
    bool public_ = true;
    std::string room_error_;

    // Titles and guild info.
    ui::Panel titles_, guild_;

    Field focus_ = Field::none;
    Request request_;
    unsigned state_ = 0, drawn_setup_ = ~0u, drawn_room_ = ~0u, drawn_titles_ = ~0u, drawn_guild_ = ~0u;
    int screen_w_ = 1280, screen_h_ = 720;
};
