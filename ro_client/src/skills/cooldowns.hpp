#pragma once

// Skill and item cooldowns, for the dark fan over a cooling icon that clears
// clockwise from 12 o'clock (hotkey bar, skill window, inventory).
//
// Skills: ZC_SKILL_POSTDELAY 0x043d gives one skill's cooldown (rathena
// clif.cpp clif_skill_cooldown, 0 ms lifts it); the after-cast delay comes
// as status EFST_POSTDELAY 46 with its time and blocks every skill
// (roBrowserLegacy Entity.js POSTDELAY -> ShortCut.setGlobalSkillDelay,
// Skill.js onSetSkillDelay -> ShortCut.setSkillDelay). The fan follows
// rustnarok-client src/main.rs cooldown_fan (MIT): black at alpha 170 where
// the time is still left, clearing clockwise from 12.
//
// Items: rathena has no item cooldown packet (pc.cpp pc_itemcd_check). An
// item whose item_db Delay names a Status starts that status with val1 =
// the item ID and the delay as its time, and every item with the same
// Status is blocked while it lasts; an item without a Status is tracked by
// the server per item ID and the client is told nothing. So an accepted use
// (ZC_USE_ITEM_ACK) starts the item_db Delay.Duration, and a status icon with
// val1 = such an item then sets the server's own time for its Status.
// The delays come from build/item_delay_db.tsv (tools/datagen/build_item_delays.py
// from rathena db/re/item_db_*.yml). Neither reference client draws item
// cooldowns: this part is the project's own (inference from the server).

#include <cstdint>
#include <filesystem>
#include <map>
#include <optional>
#include <string>
#include <vector>

namespace client {

class Cooldowns {
public:
    // rathena EFST_POSTDELAY (StatusConst.js POSTDELAY: 46).
    static constexpr std::uint32_t efst_postdelay = 46;
    // Fan pictures per turn: a cached window redraws at most this often per cooldown.
    static constexpr int steps = 48;

    struct ItemDelay {
        double ms = 0;
        std::string status; // rathena Delay.Status, "" for none
    };

    // item_delay_db.tsv lines: item ID, Delay.Duration in ms, Delay.Status or "".
    std::size_t load_item_delays(const std::filesystem::path& path);
    void set_item_delay(std::uint32_t item, double ms, std::string status);
    [[nodiscard]] const ItemDelay* item_delay(std::uint32_t item) const;

    // ZC_SKILL_POSTDELAY: one skill, ms 0 lifts it.
    void skill(std::uint16_t id, double ms, double now);
    // EFST_POSTDELAY: every skill for ms.
    void global(double ms, double now);
    // ZC_USE_ITEM_ACK accepted: the item (or every item sharing its
    // Delay.Status) starts its item_db Delay.Duration.
    void item_used(std::uint32_t item, double now);
    // A status of the hero started with val1 = an item ID that has a
    // Delay.Status: that item and every item sharing the status cool for ms.
    // Returns whether val1 was such an item.
    bool item_status(std::uint32_t val1, double ms, double now);
    void clear();

    // How much of the cooldown has passed (0..1), nullopt when not cooling.
    [[nodiscard]] std::optional<float> skill_share(std::uint16_t id, double now) const;
    [[nodiscard]] std::optional<float> item_share(std::uint32_t item, double now) const;
    // What is cooling now, for the control socket (rustnarok-client control.rs
    // "cooldowns"): kind "skill" (id), "global", "item" (id) or "status" (name).
    struct Active {
        std::string kind, status;
        std::uint32_t id = 0;
        float passed = 0;
        double left_ms = 0;
    };
    [[nodiscard]] std::vector<Active> active(double now) const;
    // Changes whenever any fan moves to its next picture (or one starts or ends).
    [[nodiscard]] std::uint64_t key(double now) const;

private:
    struct Span {
        double start = 0, length = 0;
        [[nodiscard]] double end() const { return start + length; }
    };
    static std::optional<float> share(const Span* span, double now);
    std::map<std::uint16_t, Span> skills_;
    std::optional<Span> global_;
    std::map<std::uint32_t, Span> items_;           // items without a status
    std::map<std::string, Span> statuses_;          // by Delay.Status
    std::map<std::uint32_t, ItemDelay> delays_;
};

} // namespace client
