#pragma once

#include "ro/protocol.hpp"

#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <span>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

struct PetState; // window_data.hpp

// final-polish: the pet's talk (docs/9-archive/94-client-features/final-polish.md §3).
// roBrowserLegacy sends CZ_PET_ACT from seven places: feeding (Pet.js
// onFeedResult, two packets; social_data.cpp keeps doing those), hunting on
// an attack (Entity.js onEntityAction) or a damaging skill (Entity.js
// onEntityUseSkillToAttack), danger and death on an HP change and a base
// level up (Main.js onParameterChange). The server echoes the number as
// ZC_PET_ACT; from 5000 up it is a talk number that Pet.js onPetAction turns
// into a line of data/pettalktable.xml (PetDatabase.js getPetTalk).
namespace pet_talk {

// DB/Pets/PetMessageConst.js
enum Act : int {
    feeding = 0, hunting = 1, danger = 2, dead = 3, normal = 4, performance_s = 5, levelup = 6,
    performance1 = 7, performance2 = 8, performance3 = 9, connect = 10,
};

// PetDatabase.js getPetTalkNumber: job, two hunger digits, then the act
// ("" + job + ("0" + hungry).slice(-2) + act).
[[nodiscard]] std::uint32_t talk_number(std::uint32_t job, int act, int hunger_state);

// PetDatabase.js getPetTalk: the decimal digits are split as mob ID (first
// 4), hunger state (next 2) and act (next 1); 0 when a part is missing.
struct TalkKey {
    int mob = 0, hunger = 0, act = 0;
};
[[nodiscard]] TalkKey split(std::uint32_t data);
// getPetHungryText / getPetActText (tag names of pettalktable.xml).
[[nodiscard]] const char* hunger_text(int state);
[[nodiscard]] const char* act_text(int act);

// data/pettalktable.xml: <monster_talk_table><MOB><HUNGER><ACT>line</ACT>...
// Text is converted to UTF-8 (the twRO file is Big5) with &#N; references
// decoded. A monster listed twice has its lines merged (推論: roBrowser's
// xml2json turns a repeated element into an array, which getPetTalk then
// cannot index).
class TalkTable {
public:
    // xml: the file as read from the GRF; big5: convert from code page 950.
    void load(std::string_view xml, bool big5 = true);
    [[nodiscard]] const std::vector<std::string>* lines(const std::string& mob, const std::string& hunger,
                                                        const std::string& act) const;
    [[nodiscard]] std::size_t monsters() const { return table_.size(); }

private:
    std::map<std::string, std::map<std::string, std::map<std::string, std::vector<std::string>>>> table_;
};

} // namespace pet_talk

class PetTalk {
public:
    // Set by main.cpp every frame.
    const PetState* pet = nullptr;
    std::uint32_t self_aid = 0;
    // MonsterTable.js: the monster's sprite name (lower case) by job ID.
    std::function<std::string(std::uint32_t)> mob_name;
    // The hero is dead or sitting (Entity.js onEntityUseSkillToAttack skips those).
    bool hero_down = false;
    // A whole number in [0, n) (Math.random()); replaced by the unit test.
    std::function<int(int)> pick;

    pet_talk::TalkTable table;
    bool loaded = false;

    // Every map packet, before main.cpp handles it (nothing is consumed).
    void observe(std::span<const std::uint8_t> packet, double now_ms);

    // PetDatabase.js getPetTalk: the line for a talk number, or nothing.
    [[nodiscard]] std::optional<std::string> line_for(std::uint32_t data);

    struct Talk {
        std::uint32_t gid = 0;
        std::string text;
    };
    // Pet.js petTalk: "NAME : text" in the chat box and over the pet.
    std::vector<Talk> take_talks() { return std::exchange(talks_, {}); }
    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    std::vector<std::string> take_traces() { return std::exchange(traces_, {}); }

private:
    void observe_packet(std::span<const std::uint8_t> packet, double now_ms);
    [[nodiscard]] bool loyal() const;
    [[nodiscard]] int hunger_state() const;
    void send(int act, double now_ms, bool remember);
    bool may_talk(double now_ms) const { return last_talk_ms_ < 0 || last_talk_ms_ + 10000 < now_ms; }

    std::vector<Talk> talks_;
    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<std::string> traces_;
    double last_talk_ms_ = -1;
    // Session.pet.oldHungry / hungry (Pet.js onPetInformation, onPetInformationUpdate).
    std::optional<int> old_hunger_, hunger_;
    std::int64_t hp_ = -1, max_hp_ = -1;
};
