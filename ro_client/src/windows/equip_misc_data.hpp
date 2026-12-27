#pragma once

#include "ro/protocol.hpp"
#include "ro/sprite_raster.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

namespace ro {
class AppearanceDb;
class Vfs;
} // namespace ro
class ChatTabs;

// Server state and requests for the windows of ui-equip-misc
// (equip_misc_windows.hpp): the Escape menu (restart / char select / quit),
// viewing a player's equipment and the "show my equipment" setting, the
// equipment switch, and the arrow / item making lists. Packets at
// PACKETVER 20260219 (Main); layouts from rathena src/map/packets_struct.hpp,
// src/map/packets.hpp and the senders in src/map/clif.cpp, client→server
// opcodes and lengths from the compiled packet table (clif_packetdb.hpp +
// clif_shuffle.hpp, last definition wins). roBrowserLegacy counterparts are
// named at each window.
namespace equip_misc {

inline constexpr std::uint16_t
    cz_restart = 0x00b2,                 // <type>.B: 0 save point, 1 char select (clif_parse_Restart)
    zc_restart_ack = 0x00b3,             // <type>.B: 1 go to the char server (clif_charselectok)
    cz_req_disconnect = 0x018a,          // <type>.W 0 (clif_parse_QuitGame)
    zc_ack_req_disconnect = 0x018b,      // <result>.W: 0 quit, 1 wait 10 s (clif_disconnect_ack)
    cz_equipwin_microscope = 0x02d6,     // <AID>.L (clif_parse_ViewPlayerEquip)
    zc_equipwin_microscope = 0x0b37,     // clif_viewequip_ack (PACKETVER_MAIN_NUM >= 20200916)
    cz_config = 0x02d8,                  // <type>.L <value>.L (clif_parse_configuration)
    zc_config = 0x02d9,                  // <type>.L <value>.L (clif_configuration)
    zc_config_notify = 0x02da,           // <show equip>.B (clif_equipcheckbox, at login)
    cz_switchequip_add = 0x0a97,         // <index>.W <position>.L (clif_parse_equipswitch_add)
    zc_switchequip_add_result = 0x0a98,  // <index>.W <position>.L <flag>.W (clif_equipswitch_add)
    cz_switchequip_remove = 0x0a99,      // <index>.W (4 bytes at this PACKETVER)
    zc_switchequip_remove_result = 0x0a9a, // <index>.W <position>.L <failed>.W
    zc_send_swap_equipitem_info = 0x0a9b,  // <len>.W {<index>.W <position>.L}* (clif_equipswitch_list)
    cz_req_fullswitch = 0x0a9c,          // (clif_parse_equipswitch_request: skill ALL_EQSWITCH)
    zc_ack_fullswitch = 0x0a9d,          // <failed>.W (clif_equipswitch_reply)
    zc_makingarrow_list = 0x01ad,        // <len>.W {<item>.L}* (clif_arrow_create_list, ...)
    cz_req_makingarrow = 0x01ae,         // <item>.L (clif_parse_SelectArrow)
    zc_makableitemlist = 0x018d,         // <len>.W {<item>.L <material>.3L}* (clif_skill_produce_mix_list)
    cz_reqmakingitem = 0x018e,           // <item>.L <material>.3L (clif_parse_ProduceMix)
    zc_ack_reqmakingitem = 0x018f,       // <result>.W <item>.L (clif_produceeffect)
    zc_makingitem_list = 0x025a,         // <len>.W <type>.W {<item>.L}* (clif_cooking_list)
    cz_req_makingitem = 0x025b;          // <type>.W <item>.L (clif_parse_Cooking)

// rathena e_config_type (clif.hpp): CONFIG_OPEN_EQUIPMENT_WINDOW,
// CONFIG_CALL, CONFIG_DISABLE_SHOWCOSTUMES (2 / 3 are companions').
inline constexpr std::uint32_t config_open_equipment = 0, config_call = 1, config_hide_costumes = 5;

// rathena equip_pos (pc.hpp) bits used by the windows.
enum : std::uint32_t {
    eqp_head_low = 0x0001, eqp_hand_r = 0x0002, eqp_garment = 0x0004, eqp_acc_l = 0x0008, eqp_armor = 0x0010,
    eqp_hand_l = 0x0020, eqp_shoes = 0x0040, eqp_acc_r = 0x0080, eqp_head_top = 0x0100, eqp_head_mid = 0x0200,
    eqp_costume_head_top = 0x0400, eqp_costume_head_mid = 0x0800, eqp_costume_head_low = 0x1000,
    eqp_costume_garment = 0x2000, eqp_ammo = 0x8000, eqp_shadow_armor = 0x10000, eqp_shadow_weapon = 0x20000,
    eqp_shadow_shield = 0x40000, eqp_shadow_shoes = 0x80000, eqp_shadow_acc_r = 0x100000,
    eqp_shadow_acc_l = 0x200000,
};

} // namespace equip_misc

// One worn item of ZC_EQUIPWIN_MICROSCOPE (EQUIPITEM_INFO, 68 bytes).
struct ViewedItem {
    std::uint16_t index = 0;
    std::uint32_t item_id = 0;
    std::uint8_t type = 0;
    std::uint32_t location = 0, wear = 0;
    std::array<std::uint32_t, 4> cards{};
    std::uint16_t sprite = 0; // wItemSpriteNumber
    std::uint8_t refine = 0, grade = 0;
    bool identified = true, damaged = false;
};

struct ViewedPlayer {
    std::string name;
    ro::protocol::Look look; // job, hair, headgear, robe, palettes, sex (no weapon / shield)
    std::uint16_t body2 = 0;
    std::vector<ViewedItem> items;
};

// The selection lists the server opens for making items.
struct MakeList {
    enum class Kind { none, arrow, produce, cooking } kind = Kind::none;
    std::uint16_t make_type = 0;     // ZC_MAKINGITEM_LIST makeItem (CZ_REQ_MAKINGITEM type)
    std::vector<std::uint32_t> items;
};
// For the plugin interface: arrow, produce, cooking; empty for none.
[[nodiscard]] const char* make_kind(MakeList::Kind kind);

class EquipMiscData {
public:
    static void add_lengths(ro::protocol::PacketLengths& lengths);
    // Returns true when the packet was one of the above.
    bool handle(std::span<const std::uint8_t> packet, double now_ms);

    // --- requests ---
    void restart(std::uint8_t type);           // CZ_RESTART (Escape: save point 0, char select 1)
    void quit(double now_ms);                  // CZ_REQ_DISCONNECT 0
    void view_equip(std::uint32_t aid);        // CZ_EQUIPWIN_MICROSCOPE
    void set_show_equip(bool show);            // CZ_CONFIG 0
    void set_call(bool value);                 // CZ_CONFIG 1 (/call)
    void set_hide_costumes(bool hide);         // CZ_CONFIG 5
    void switch_add(std::uint16_t index, std::uint32_t position);
    void switch_remove(std::uint16_t index);
    void full_switch(double now_ms);           // CZ_REQ_FULLSWITCH, 10 s apart
    // The answer to the open MakeList: item (or 0xffffffff = cancel, as
    // roBrowserLegacy sends index -1); closes the list. materials: the
    // forging step's star crumbs / elemental stones (CZ_REQMAKINGITEM
    // material_ID, ui-partials).
    void answer_make(std::uint32_t item, std::array<std::uint32_t, 3> materials = {});
    // The server has forgotten the list (rathena unit_remove_map, pc_dead): closes it without an answer.
    void drop_make();
    // ui-partials (partials_windows.hpp): MakeItemSelection's material step.
    // Called with the item picked from a produce list; true: that window
    // takes over and answers with answer_make(item, materials).
    std::function<bool(std::uint32_t)> produce_step;

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
        int filter = 0; // chat_filter::*
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    void notice(std::string text, ro::Rgba color = {200, 220, 255, 255}, int filter = 0) {
        notices_.push_back({std::move(text), color, filter});
    }

    // --- state from the server ---
    std::optional<ViewedPlayer> viewed;
    unsigned viewed_version = 0;
    std::optional<bool> show_equip;            // ZC_CONFIG_NOTIFY / ZC_CONFIG type 0
    std::optional<bool> call_flag;             // ZC_CONFIG type 1 (Session.Entity.call_flag)
    std::optional<bool> hide_costumes;         // ZC_CONFIG type 5 (Equipment _hideCostume)
    std::map<std::uint16_t, std::uint32_t> switch_items; // bag index -> position
    unsigned switch_version = 0;
    double switch_ready_ms = 0;                // when the switch button works again
    MakeList make;
    unsigned make_version = 0;
    bool to_char_select = false;               // ZC_RESTART_ACK 1 arrived
    bool quit_now = false;                     // ZC_ACK_REQ_DISCONNECT 0 (or no answer in 1 s)
    double quit_asked_ms = -1;
    bool char_select_asked = false; // CZ_RESTART 1 sent: rathena refuses it with ZC_ACK_REQ_DISCONNECT 1 (live-verify2)

    // --- set by the caller (ro_client main.cpp window_context) ---
    const ro::AppearanceDb* db = nullptr;
    const ro::Vfs* files = nullptr;
    ChatTabs* chat_tabs = nullptr;
    std::uint32_t self_aid = 0;
    std::uint16_t job = 0;
    bool dead = false;
    // standing_resurrection.hpp: the hero's EFST_LIGHT_OF_REGENE / EFST_HELLPOWER.
    bool light_of_regene = false;
    bool hell_power = false;
    ro::protocol::Look hero_look;
    // A character drawn standing, facing direction (0-7), for the equipment
    // and preview windows; an empty image when it cannot be drawn.
    std::function<ro::RasterImage(const ro::protocol::Look&, unsigned direction)> render_doll;
    // The same character in a looping action (4: ready to fight, as the
    // character select screen, login_screen.cpp), elapsed_ms into it. The
    // frame index tells the caller when the picture changed (nullptr: none).
    struct DollFrame {
        std::size_t frame = 0;
        const ro::RasterImage* image = nullptr;
    };
    std::function<DollFrame(const ro::protocol::Look&, std::size_t action, unsigned direction, double elapsed_ms)>
        animate_doll;
    std::function<std::string(std::uint32_t)> item_name;
    // The account ID of a player in sight with this name (for /viewequip).
    std::function<std::optional<std::uint32_t>(const std::string&)> find_player;
    int screen_w = 1024, screen_h = 768;
    // The equipment window (Alt+Q), for the bar under it.
    bool equip_visible = false;
    float equip_x = 0, equip_y = 0;
    int equip_w = 0, equip_h = 0;

    // Called every frame (quit timeout).
    void tick(double now_ms);

private:
    [[nodiscard]] std::string name_of(std::uint32_t item) const;
    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
};
