#include "windows/companion_data.hpp"

#include <algorithm>
#include <cstdlib>
#include <cstring>
#include <charconv>
#include <fstream>
#include <sstream>

using namespace companion;
using ro::protocol::Bytes;

namespace {

struct In {
    std::span<const std::uint8_t> p;
    [[nodiscard]] bool has(std::size_t at, std::size_t n) const { return at + n <= p.size(); }
    [[nodiscard]] std::uint8_t u8(std::size_t at) const { return has(at, 1) ? p[at] : 0; }
    [[nodiscard]] std::uint16_t u16(std::size_t at) const {
        return has(at, 2) ? std::uint16_t(p[at] | (p[at + 1] << 8)) : 0;
    }
    [[nodiscard]] std::uint32_t u32(std::size_t at) const {
        return has(at, 4) ? std::uint32_t(p[at] | (p[at + 1] << 8) | (p[at + 2] << 16) | (std::uint32_t(p[at + 3]) << 24))
                          : 0;
    }
    [[nodiscard]] std::string str(std::size_t at, std::size_t n) const {
        if (at >= p.size()) return {};
        n = std::min(n, p.size() - at);
        std::string out(reinterpret_cast<const char*>(p.data() + at), n);
        out.resize(std::strlen(out.c_str()));
        return ro::protocol::display_name(out);
    }
};

struct Out {
    Bytes b;
    explicit Out(std::size_t n, std::uint16_t id) : b(n, 0) { u16(0, id); }
    Out& u8(std::size_t at, std::uint8_t v) {
        b[at] = v;
        return *this;
    }
    Out& u16(std::size_t at, std::uint16_t v) {
        b[at] = std::uint8_t(v), b[at + 1] = std::uint8_t(v >> 8);
        return *this;
    }
    Out& u32(std::size_t at, std::uint32_t v) {
        for (int i = 0; i < 4; ++i) b[at + i] = std::uint8_t(v >> (8 * i));
        return *this;
    }
};

// rathena check_distance without circular areas: the larger of |dx|, |dy|.
int distance(ro::GridPoint a, ro::GridPoint b) {
    return std::max(std::abs(int(a.x) - int(b.x)), std::abs(int(a.y) - int(b.y)));
}

// The 37-byte entries of ZC_HOSKILLINFO_LIST (rathena packets.hpp
// PACKET_ZC_HOSKILLINFO_LIST_sub: id.W inf.W unknown.W level.W sp.W range.W
// name.24B upgradable.B) and ZC_MER_SKILLINFO_LIST (clif_mercenary_skillblock:
// id.W inf.L level.W sp.W range.W name.24B upgradable.B). inf.W + unknown.W
// (always 0) reads the same as inf.L.
std::vector<CompanionSkill> skill_list(const In& in) {
    std::vector<CompanionSkill> out;
    const std::size_t end = std::min<std::size_t>(in.u16(2), in.p.size());
    for (std::size_t at = 4; at + 37 <= end; at += 37) {
        CompanionSkill s;
        s.id = in.u16(at);
        s.inf = in.u32(at + 2);
        s.level = in.u16(at + 6), s.sp = in.u16(at + 8), s.range = in.u16(at + 10);
        s.name = in.str(at + 12, 24);
        s.upgradable = in.u8(at + 36) != 0;
        out.push_back(std::move(s));
    }
    return out;
}

} // namespace

void PetDb::load(const std::filesystem::path& file) {
    std::ifstream input(file);
    std::string line;
    while (std::getline(input, line)) {
        // review client#38: CRLF files, and a field that is not a number
        // (empty, too large) skips its line instead of throwing to the caller.
        if (!line.empty() && line.back() == '\r') line.pop_back();
        std::stringstream fields(line);
        std::string kind;
        std::getline(fields, kind, '\t');
        if (kind == "accessory") { // item <TAB> act file name
            std::string item, act;
            std::getline(fields, item, '\t');
            std::getline(fields, act, '\t');
            std::uint32_t id = 0;
            const auto parsed = std::from_chars(item.data(), item.data() + item.size(), id);
            if (parsed.ec == std::errc{} && parsed.ptr == item.data() + item.size() && !act.empty()) {
                accessory_acts[id] = "data/sprite/\xeb\xaa\xac\xec\x8a\xa4\xed\x84\xb0/" + act; // 몬스터
            }
            continue;
        }
        std::vector<std::uint32_t> values;
        bool bad = false;
        for (std::string field; !bad && std::getline(fields, field, '\t');) {
            try {
                values.push_back(std::uint32_t(std::stoul(field)));
            } catch (const std::exception&) {
                bad = true;
            }
        }
        if (bad) continue;
        if (kind == "egg" && values.size() >= 2) {
            job_of_egg[values[0]] = values[1];
            egg_of_job[values[1]] = values[0];
        } else if (kind == "evolution" && values.size() >= 4) {
            evolutions[values[0]][values[1]].push_back({values[2], values[3]});
        } else if (kind == "autofeed" && !values.empty()) {
            autofeed_eggs.insert(values[0]);
        }
    }
}

void CompanionData::add_lengths(ro::protocol::PacketLengths& lengths) {
    // rathena packet sizes at PACKETVER 20260219 (clif_packetdb.hpp for the
    // client's requests, packets.hpp / clif.cpp for the answers).
    constexpr std::pair<std::uint16_t, int> known[]{
        {zc_hoskillinfo_list, -1},     {zc_hoskillinfo_update, 11},  {zc_mer_skillinfo_list, -1},
        {zc_mer_skillinfo_update, 11}, {cz_request_movenpc, 9},      {cz_request_actnpc, 11},
        {cz_request_movetoowner, 6},   {zc_start_capture, 2},        {cz_trycapture_monster, 6},
        {zc_trycapture_monster, 3},    {cz_config, 10},              {zc_config, 10},
        {zc_config_notify4, 6},        {cz_pet_evolution, -1},       {zc_pet_evolution_result, 6},
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

bool CompanionData::handle(std::span<const std::uint8_t> packet) {
    if (packet.size() < 2) return false;
    const In in{packet};
    switch (in.u16(0)) {
    // Homun.js onSkillList / Mercenary.js: SkillListMH.setSkills.
    case zc_hoskillinfo_list:
        skills[homun] = skill_list(in);
        ++skills_version;
        return true;
    case zc_mer_skillinfo_list:
        skills[merc] = skill_list(in);
        ++skills_version;
        return true;
    // 0239 / 029e skill_id.W level.W sp.W range.W upgradable.B
    // (rathena clif_homskillup PACKET_ZC_HOSKILLINFO_UPDATE; roBrowserLegacy
    // PacketStructure.js MER_SKILLINFO_UPDATE has the same fields).
    case zc_hoskillinfo_update:
    case zc_mer_skillinfo_update: {
        auto& list = skills[in.u16(0) == zc_hoskillinfo_update ? homun : merc];
        const auto id = in.u16(2);
        auto found = std::find_if(list.begin(), list.end(), [&](const CompanionSkill& s) { return s.id == id; });
        if (found == list.end()) {
            list.push_back({});
            found = std::prev(list.end());
            found->id = id;
        }
        found->level = in.u16(4), found->sp = in.u16(6), found->range = in.u16(8);
        found->upgradable = in.u8(10) != 0;
        ++skills_version;
        return true;
    }
    // 019e (rathena clif_catch_process): pick the monster to tame.
    case zc_start_capture:
        capture = Capture::picking;
        capture_target = 0;
        ++capture_version;
        return true;
    // 01a0 result.B (clif_pet_roulette): 0 failure, 1 success.
    case zc_trycapture_monster:
        capture = in.u8(2) ? Capture::success : Capture::failure;
        ++capture_version;
        // msgstringtable lines of the slot machine are not used; this
        // client's own words (window_data.hpp msg()).
        notice(in.u8(2) ? "捕捉成功！寵物蛋已放進背包" : "捕捉失敗", in.u8(2) ? ro::Rgba{140, 220, 140, 255}
                                                                                 : ro::Rgba{255, 120, 120, 255});
        return true;
    // 02d9 type.L value.L (clif_configuration). MapEngine.js onConfig: type 2
    // pet auto-feed (msg 2579 on / 2580 off), 3 homunculus (msg 3282 / 3283).
    case zc_config: {
        const auto type = in.u32(2);
        const bool on = in.u32(6) != 0;
        if (type == config_pet_autofeed) {
            pet_autofeed = on;
            notice(on ? "開放自動餵食 On" : "開放自動餵食 Off"); // msgstringtable 2579 / 2580
        } else if (type == config_homun_autofeed) {
            homun_autofeed = on;
            notice(on ? "生命體主動吃飼料 On" : "生命體主動吃飼料 Off"); // msgstringtable 3282 / 3283
        } else {
            return false; // equipment window, call, costumes: not handled here
        }
        ++config_version;
        return true;
    }
    // 0adc show_eq.B call.B pet_autofeed.B homun_autofeed.B
    // (MapEngine.js onConfigNotify, PacketStructure.js CONFIG_NOTIFY4).
    case zc_config_notify4:
        pet_autofeed = in.u8(4) != 0;
        homun_autofeed = in.u8(5) != 0;
        ++config_version;
        return true;
    // 09fc result.L (clif_pet_evolution_result; PetEvolution.js
    // onPetEvolveResult: 0 unknown, 1 no pet, 2 not that egg, 3 / 4 materials,
    // 5 not loyal, 6 success; msgstringtable 2571..2576).
    case zc_pet_evolution_result: {
        const auto result = in.u32(2);
        evolution_result = result;
        ++evolution_version;
        static const char* const texts[]{"進化失敗（未知錯誤）", "沒有召喚中的寵物", "不是可以進化的寵物蛋",
                                          "進化材料不足",         "進化材料不足",     "親密度要「忠誠」才能進化",
                                          "寵物進化成功！"};
        notice(result < std::size(texts) ? texts[result] : "進化結果 " + std::to_string(result),
               result == 6 ? ro::Rgba{140, 220, 140, 255} : ro::Rgba{255, 120, 120, 255});
        return true;
    }
    default: return false;
    }
}

const CompanionSkill* CompanionData::skill(Who who, std::uint16_t id) const {
    for (const auto& s : skills[who]) {
        if (s.id == id) return &s;
    }
    return nullptr;
}

void CompanionData::upgrade_skill(std::uint16_t skill) {
    // CZ_UPGRADE_SKLVL: rathena pc_skillup sends homunculus skills to
    // hom_skillup (SKILL_CHK_HOMUN); Skill.js uses the same request for
    // SkillListMH.onIncreaseSkill.
    outbox_.push_back(ro::protocol::encode_upgrade_skill(skill));
}

// 0232 GID.L dest.3B (CZ_REQUEST_MOVENPC; position packed like CZ_REQUEST_MOVE,
// rathena RBUFPOS).
void CompanionData::send_move(std::uint32_t gid, ro::GridPoint cell) {
    Out out(9, cz_request_movenpc);
    out.u32(2, gid)
        .u8(6, std::uint8_t(cell.x >> 2))
        .u8(7, std::uint8_t((cell.x << 6) | ((cell.y >> 4) & 0x3f)))
        .u8(8, std::uint8_t(cell.y << 4));
    outbox_.push_back(std::move(out.b));
}

void CompanionData::use_skill(Who who, std::uint16_t id, std::uint32_t target) {
    const auto* s = skill(who, id);
    const auto gid = view_.gid[who];
    if (!s || !s->level || !gid) return;
    using namespace ro::protocol;
    // Self skills go on the companion (rathena clif_parse_UseSkillToId_homun
    // does the same when the target is someone else).
    if (s->inf & inf_self) target = gid;
    auto packet = encode_use_skill(s->level, id, target);
    // Skill.js onUseSkill: range = attackRange + 1 cells of path; out of range
    // the companion walks (REQUEST_MOVENPC) and the packet is sent afterwards.
    const int range = std::max<int>(1, s->range);
    const auto from = view_.cell_of ? view_.cell_of(gid) : std::nullopt;
    const auto there = target != gid && view_.cell_of ? view_.cell_of(target) : std::nullopt;
    if (!from || !there || distance(*from, *there) <= range) {
        outbox_.push_back(std::move(packet));
        return;
    }
    send_move(gid, *there);
    pending_ = Pending{who, std::move(packet), target, {}, range, -1};
}

void CompanionData::use_skill_ground(Who who, std::uint16_t id, ro::GridPoint cell) {
    const auto* s = skill(who, id);
    const auto gid = view_.gid[who];
    if (!s || !s->level || !gid) return;
    auto packet = ro::protocol::encode_use_skill_ground(s->level, id, {std::uint16_t(cell.x), std::uint16_t(cell.y)});
    const int range = std::max<int>(1, s->range);
    const auto from = view_.cell_of ? view_.cell_of(gid) : std::nullopt;
    if (!from || distance(*from, cell) <= range) {
        outbox_.push_back(std::move(packet));
        return;
    }
    send_move(gid, cell);
    pending_ = Pending{who, std::move(packet), 0, cell, range, -1};
}

// An attack order (MapControl.js: the AI gets "3,<GID>", ATTACK_OBJECT_CMD).
// rathena attacks once per CZ_REQUEST_ACTNPC with action 0 and only when in
// range (src/map/unit.cpp unit_attack / unit_attack_timer_sub: no chase
// unless continuous), so the client's AI walks the companion into range and
// repeats the request, as the default AI and openkore src/AI/SlaveAttack.pm
// do; update() does that.
void CompanionData::attack(Who who, std::uint32_t target) {
    if (!view_.gid[who] || !target) return;
    // review U1: the same target again (HomunAi's aggressive mode picks the
    // nearest monster every 200 ms) keeps the running order: no new request
    // before next_attack_, and a skill waiting for range is not dropped.
    if (attacking_[who] == target) return;
    attacking_[who] = target;
    next_attack_[who] = 0;
    pending_.reset();
}

// 0233 GID.L targetGID.L action.B (CZ_REQUEST_ACTNPC; Homun.js reqAttack
// sends action 0; rathena clif_parse_HomAttack).
void CompanionData::send_attack(std::uint32_t gid, std::uint32_t target) {
    Out out(11, cz_request_actnpc);
    out.u32(2, gid).u32(6, target).u8(10, 0);
    outbox_.push_back(std::move(out.b));
}

void CompanionData::move(Who who, ro::GridPoint cell) {
    if (const auto gid = view_.gid[who]) send_move(gid, cell);
    attacking_[who] = 0;
    // In follow mode update() walks it back once it stopped (see there).
    pending_.reset();
}

// 0234 GID.L (CZ_REQUEST_MOVETOOWNER; Homun.js reqMoveToOwner; rathena
// clif_parse_HomMoveToMaster walks to a cell beside the owner).
void CompanionData::to_owner(Who who) {
    const auto gid = view_.gid[who];
    if (!gid) return;
    Out out(6, cz_request_movetoowner);
    out.u32(2, gid);
    outbox_.push_back(std::move(out.b));
}

void CompanionData::set_mode(Who who, Mode m) {
    mode[who] = m;
    ++mode_version;
    if (m == Mode::follow) to_owner(who);
}

void CompanionData::pick_capture_target(std::uint32_t gid) {
    if (capture != Capture::picking) return;
    capture_target = gid;
    capture = Capture::ready;
    ++capture_version;
}

// 019f targetAID.L (CZ_TRYCAPTURE_MONSTER; Pet.js SlotMachine.onTry).
void CompanionData::try_capture() {
    if (capture != Capture::ready) return;
    Out out(6, cz_trycapture_monster);
    out.u32(2, capture_target);
    outbox_.push_back(std::move(out.b));
    capture = Capture::waiting;
    ++capture_version;
}

// rathena pet_catch_process_end with an ID that is no monster answers
// "failure" and forgets the capture (src/map/pet.cpp). roBrowserLegacy sends
// nothing when the target selection is cancelled, which leaves the capture
// open on the server; sending 0 is this client's choice.
void CompanionData::cancel_capture() {
    if (capture != Capture::picking && capture != Capture::ready) return;
    Out out(6, cz_trycapture_monster);
    out.u32(2, 0);
    outbox_.push_back(std::move(out.b));
    capture = Capture::waiting;
    ++capture_version;
}

// 02d8 type.L value.L (CZ_CONFIG; MapEngine.js onConfigUpdate, called by
// PetInformations.js with type 2 and HomunInformations.js with type 3).
void CompanionData::set_autofeed(std::uint32_t config, bool on) {
    Out out(10, cz_config);
    out.u32(2, config).u32(6, on ? 1 : 0);
    outbox_.push_back(std::move(out.b));
}

// 09fb len.W egg.L (CZ_PET_EVOLUTION; PetEvolution.js onRequestEvolve,
// item IDs are 4 bytes from PACKETVER 20181121).
void CompanionData::evolve(std::uint32_t target_egg) {
    Out out(8, cz_pet_evolution);
    out.u16(2, 8).u32(4, target_egg);
    outbox_.push_back(std::move(out.b));
}

void CompanionData::update(double now_ms, const View& view) {
    view_ = view;
    if (!view.cell_of) return;
    // A skill waiting for its companion: send once in range or when the walk
    // ended (roBrowserLegacy MapEngine.js onWalkEnd sends Session.moveAction);
    // give up after 5 s (this client's limit).
    if (pending_) {
        auto& p = *pending_;
        if (p.started < 0) p.started = now_ms;
        const auto gid = view.gid[p.who];
        const auto from = gid ? view.cell_of(gid) : std::nullopt;
        const auto there = p.target ? view.cell_of(p.target) : std::optional<ro::GridPoint>(p.cell);
        const bool walking = gid && view.walking && view.walking(gid);
        if (!from || !there || now_ms - p.started > 5000) {
            pending_.reset();
        } else if (distance(*from, *there) <= p.range || (!walking && now_ms - p.started > 300)) {
            outbox_.push_back(std::move(p.packet));
            pending_.reset();
        }
    }
    // Attack orders: walk into range, then ask for a hit every 500 ms
    // (推論: the default AI repeats Attack() each cycle while in range).
    for (const Who who : {homun, merc}) {
        const auto gid = view.gid[who];
        const auto target = attacking_[who];
        if (!gid || !target || now_ms < next_attack_[who]) continue;
        const auto at = view.cell_of(gid);
        const auto there = view.cell_of(target);
        if (!at || !there) {
            attacking_[who] = 0;
            continue;
        }
        if (distance(*at, *there) > std::max(1, view.range[who])) {
            if (!(view.walking && view.walking(gid))) send_move(gid, *there);
        } else {
            send_attack(gid, target);
        }
        next_attack_[who] = now_ms + 500;
    }
    // Follow mode: the client's AI walks the companion back to its owner
    // when it is more than 3 cells away (openkore control/config.txt
    // homunculus_followDistanceMin 3 and src/AI/Slave.pm processIdleWalk:
    // sendSlaveStandBy = CZ_REQUEST_MOVETOOWNER). One request a second while
    // needed (推論: openkore waits ai_homunculus_standby 2 s between them).
    for (const Who who : {homun, merc}) {
        const auto gid = view.gid[who];
        if (!gid || mode[who] != Mode::follow || now_ms < next_follow_[who]) continue;
        if (pending_ && pending_->who == who) continue;
        // While the attack target is in sight the companion keeps fighting.
        if (attacking_[who] && view.cell_of(attacking_[who])) continue;
        attacking_[who] = 0;
        const auto at = view.cell_of(gid);
        if (!at || distance(*at, view.owner) <= follow_distance) continue;
        if (view.walking && view.walking(gid) && !view.owner_walking) continue;
        to_owner(who);
        next_follow_[who] = now_ms + 1000;
    }
}
