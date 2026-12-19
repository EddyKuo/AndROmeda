#pragma once

#include "ro/gat.hpp"
#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <filesystem>
#include <functional>
#include <map>
#include <optional>
#include <set>
#include <span>
#include <string>
#include <utility>
#include <vector>

// The homunculus and mercenary skill lists and commands, pet capture,
// pet / homunculus auto-feed and pet evolution: what the server sends and
// the requests the windows in companion_windows.hpp send back. PACKETVER
// 20260219 (Main); offsets from rathena/src/map/clif.cpp and packets.hpp,
// cited per packet in companion_data.cpp. Behaviour after roBrowserLegacy
// src/Engine/MapEngine/Homun.js, Mercenary.js, Pet.js, Skill.js and
// src/UI/Components/SkillListMH, PetEvolution, SlotMachine.
namespace companion {

inline constexpr std::uint16_t zc_hoskillinfo_list = 0x0235, zc_hoskillinfo_update = 0x0239,
                               zc_mer_skillinfo_list = 0x029d, zc_mer_skillinfo_update = 0x029e,
                               cz_request_movenpc = 0x0232, cz_request_actnpc = 0x0233,
                               cz_request_movetoowner = 0x0234, zc_start_capture = 0x019e,
                               cz_trycapture_monster = 0x019f, zc_trycapture_monster = 0x01a0, cz_config = 0x02d8,
                               zc_config = 0x02d9, zc_config_notify4 = 0x0adc, cz_pet_evolution = 0x09fb,
                               zc_pet_evolution_result = 0x09fc;

// roBrowserLegacy src/DB/Skills/SkillConst.js HOMUN_BEGIN..HOMUN_LAST and
// MERCENARY_BEGIN..MERCENARY_LAST.
[[nodiscard]] inline bool homun_skill(std::uint16_t id) { return id >= 8000 && id <= 8061; }
[[nodiscard]] inline bool merc_skill(std::uint16_t id) { return id >= 8200 && id <= 8242; }

// rathena e_config_type (src/map/clif.hpp).
inline constexpr std::uint32_t config_pet_autofeed = 2, config_homun_autofeed = 3;

} // namespace companion

// Pet tables of the client (tools/datagen/build_pet_db.py -> pet_db.tsv):
// egg item <-> pet monster from petinfo.lub, evolution recipes and the pets
// that can auto-feed from System/PetEvolutionCln.lub (roBrowserLegacy
// src/DB/Pets/PetDatabase.js).
struct PetDb {
    struct Material {
        std::uint32_t item = 0;
        std::uint32_t amount = 0;
    };
    std::map<std::uint32_t, std::uint32_t> job_of_egg, egg_of_job;
    // base egg -> target egg -> materials (PetEvolutionCln.lub order)
    std::map<std::uint32_t, std::map<std::uint32_t, std::vector<Material>>> evolutions;
    std::set<std::uint32_t> autofeed_eggs;
    // Worn accessory -> the animation that replaces the pet's own (petinfo.lub PetAccActNameTable), full path.
    std::map<std::uint32_t, std::string> accessory_acts;

    void load(const std::filesystem::path& file);
    [[nodiscard]] bool empty() const { return job_of_egg.empty(); }
};

struct CompanionSkill {
    std::uint16_t id = 0;
    std::uint32_t inf = 0; // rathena skill_get_inf: ro::protocol::inf_* bits
    std::uint16_t level = 0, sp = 0, range = 0;
    std::string name; // rathena's skill name (HLIF_HEAL ...)
    bool upgradable = false;
};

class CompanionData {
public:
    enum Who { homun = 0, merc = 1 };
    // Follow: walk back to the owner when more than follow_distance cells
    // away. Standby: stay where it is. Neither attacks on its own; an attack
    // order is followed until the target is gone.
    enum class Mode { follow, standby };
    static constexpr int follow_distance = 3;

    static void add_lengths(ro::protocol::PacketLengths& lengths);
    // Returns false when the packet is not one of the above.
    bool handle(std::span<const std::uint8_t> packet);

    // Where things are, read once a frame by update().
    struct View {
        ro::GridPoint owner{};
        bool owner_walking = false;
        std::uint32_t gid[2]{}; // the homunculus (0 when none or resting) and the mercenary
        int range[2]{1, 1};     // their attack ranges (ZC_PROPERTY_HOMUN ATKRange, ZC_MER_INIT)
        std::function<std::optional<ro::GridPoint>(std::uint32_t)> cell_of;
        std::function<bool(std::uint32_t)> walking;
    };
    // Follow mode and skills waiting for the companion to come in range.
    void update(double now_ms, const View& view);

    // --- requests (queued; Online sends them) ---
    void upgrade_skill(std::uint16_t skill);
    // A skill of the companion on a unit (self skills: on the companion).
    // Out of range it walks there first (roBrowserLegacy Skill.js
    // onUseSkill: REQUEST_MOVENPC, then the saved packet).
    void use_skill(Who who, std::uint16_t skill, std::uint32_t target);
    void use_skill_ground(Who who, std::uint16_t skill, ro::GridPoint cell);
    void attack(Who who, std::uint32_t target);
    void move(Who who, ro::GridPoint cell);
    void to_owner(Who who);
    // homun_ai.hpp: the current attack order's target (0: none), and going
    // back to the owner dropping it.
    [[nodiscard]] std::uint32_t attack_target(Who who) const { return attacking_[who]; }
    void retreat(Who who) {
        attacking_[who] = 0;
        if (pending_ && pending_->who == who) pending_.reset();
        to_owner(who);
    }
    void set_mode(Who who, Mode mode);
    void try_capture();                    // CZ_TRYCAPTURE_MONSTER with the picked target
    void cancel_capture();                 // target 0: rathena drops the capture
    void pick_capture_target(std::uint32_t gid);
    void set_autofeed(std::uint32_t config, bool on);
    void evolve(std::uint32_t target_egg);

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    void say(std::string text, ro::Rgba color) { notice(std::move(text), color); }

    [[nodiscard]] const CompanionSkill* skill(Who who, std::uint16_t id) const;
    std::vector<CompanionSkill> skills[2];
    unsigned skills_version = 0;
    Mode mode[2]{Mode::follow, Mode::follow};
    unsigned mode_version = 0;

    // Pet capture (Pet.js onStartCapture / onCaptureResult, SlotMachine).
    enum class Capture { none, picking, ready, waiting, success, failure } capture = Capture::none;
    std::uint32_t capture_target = 0;
    unsigned capture_version = 0;

    std::optional<bool> pet_autofeed, homun_autofeed; // ZC_CONFIG / ZC_CONFIG_NOTIFY4
    unsigned config_version = 0;
    std::optional<std::uint32_t> evolution_result; // ZC_PET_EVOLUTION_RESULT
    unsigned evolution_version = 0;

    PetDb pets;
    // The client's skill names (set by the caller; may be empty).
    std::function<std::string(std::uint16_t)> skill_name;

private:
    void notice(std::string text, ro::Rgba color = {255, 220, 120, 255}) {
        notices_.push_back({std::move(text), color});
    }
    void send_move(std::uint32_t gid, ro::GridPoint cell);
    void send_attack(std::uint32_t gid, std::uint32_t target);

    // A skill packet waiting for its companion to reach the target.
    struct Pending {
        Who who = homun;
        ro::protocol::Bytes packet;
        std::uint32_t target = 0; // 0: a cell
        ro::GridPoint cell{};
        int range = 1;
        double started = -1;
    };
    std::optional<Pending> pending_;
    View view_;
    double next_follow_[2]{0, 0};
    std::uint32_t attacking_[2]{}; // the target of the last attack command, while in sight
    double next_attack_[2]{0, 0};
    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
};
