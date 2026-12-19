#include "effects/entity_fx.hpp"

#include <algorithm>
#include <fstream>
#include <sstream>

namespace {

using ro::protocol::Bytes;
using namespace entity_fx;

std::uint16_t u16(std::span<const std::uint8_t> p, std::size_t at) {
    return at + 2 <= p.size() ? std::uint16_t(p[at] | p[at + 1] << 8) : 0;
}
std::uint32_t u32(std::span<const std::uint8_t> p, std::size_t at) {
    return at + 4 <= p.size() ? std::uint32_t(p[at] | p[at + 1] << 8 | p[at + 2] << 16 | std::uint32_t(p[at + 3]) << 24) : 0;
}
std::string text(std::span<const std::uint8_t> p, std::size_t at, std::size_t size) {
    std::string out;
    for (std::size_t i = at; i < at + size && i < p.size() && p[i]; ++i) out += char(p[i]);
    return out;
}
void put16(Bytes& b, std::size_t at, std::uint16_t v) {
    b[at] = std::uint8_t(v);
    b[at + 1] = std::uint8_t(v >> 8);
}
void put32(Bytes& b, std::size_t at, std::uint32_t v) {
    put16(b, at, std::uint16_t(v));
    put16(b, at + 2, std::uint16_t(v >> 16));
}

// rathena e_questinfo_types QTYPE_NONE (src/map/clif.hpp): no icon.
constexpr std::uint16_t qtype_none = 9999;

} // namespace

void EntityFx::add_lengths(ro::protocol::PacketLengths& lengths) {
    static constexpr std::pair<std::uint16_t, int> known[] = {
        {zc_showscript, -1},           // clif_showscript: 08b3 <len>.W <id>.L <msg>.?B
        {zc_npcsprite_change, 11},     // PACKET_ZC_NPCSPRITE_CHANGE
        {zc_highjump, 10},             // PACKET_ZC_HIGHJUMP
        {zc_fastmove, 10},             // clif_snap: 08d2 <id>.L <x>.W <y>.W
        {zc_bladestop, 14},            // PACKET_ZC_BLADESTOP
        {zc_skill_entry2, 97},         // packet_graffiti_entry (clif_graffiti)
        {zc_skill_scale, 18},          // PACKET_ZC_SKILL_SCALE
        {zc_quest_notify_effect, 14},  // clif_quest_show_event
        {zc_hat_effect, -1},           // PACKET_ZC_EQUIPMENT_EFFECT
        {zc_mvp, 6},                   // PACKET_ZC_MVP
        {zc_millenniumshield, 10},     // PACKET_ZC_MILLENNIUMSHIELD
        {zc_devotionlist, 28},         // clif_devotion: 01cf <id>.L <targets>.5L <range>.W
        {zc_autorun_skill, 39},        // PACKET_ZC_AUTORUN_SKILL
        {zc_ack_reqnameall_npc, 58},   // PACKET_ZC_ACK_REQNAMEALL_NPC (PACKETVER >= 20180207)
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

bool EntityFx::load_hats(const std::filesystem::path& path) {
    std::ifstream in(path, std::ios::binary);
    if (!in) return false;
    std::stringstream all;
    all << in.rdbuf();
    return load_hats_text(all.str());
}

bool EntityFx::load_hats_text(const std::string& body) {
    std::istringstream in(body);
    std::string line;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        std::vector<std::string> f;
        std::size_t start = 0;
        for (;;) {
            const auto tab = line.find('\t', start);
            f.push_back(line.substr(start, tab == std::string::npos ? std::string::npos : tab - start));
            if (tab == std::string::npos) break;
            start = tab + 1;
        }
        if (f.size() < 8 || f[0] != "hat") continue;
        HatInfo info;
        info.resource = f[2];
        info.x = std::strtof(f[3].c_str(), nullptr);
        info.y = std::strtof(f[4].c_str(), nullptr);
        info.head = f[5] == "1";
        info.before = f[6] == "1";
        info.effect_id = std::atoi(f[7].c_str());
        hats_[std::atoi(f[1].c_str())] = std::move(info);
    }
    return !hats_.empty();
}

const std::vector<ro::EffectRow>* EntityFx::effect_rows(const std::string& id) const {
    if (!id.starts_with("hat:")) return nullptr;
    if (const auto found = hat_rows_.find(id); found != hat_rows_.end()) return &found->second;
    const auto hat = hats_.find(std::atoi(id.c_str() + 4));
    if (hat == hats_.end() || hat->second.resource.empty()) return nullptr;
    // EffectManager.spamHatEffect "STR attachment": the STR under
    // data/texture/effect/, textures from its folder, following the unit,
    // repeating, shifted by hatEffectPosX / hatEffectPos the way StrEffect.js
    // shifts EZ2 effects (xOffset / yOffset).
    ro::EffectRow row;
    auto file = hat->second.resource;
    if (file.size() > 4) {
        auto tail = file.substr(file.size() - 4);
        std::ranges::transform(tail, tail.begin(), [](unsigned char c) { return char(std::tolower(c)); });
        if (tail == ".str") file.resize(file.size() - 4);
    }
    const auto slash = hat->second.resource.rfind('/');
    row.file = file;
    row.texture_path = slash == std::string::npos ? std::string{} : hat->second.resource.substr(0, slash + 1);
    row.attached = true;
    row.repeat = true;
    row.head = hat->second.head;
    row.x_offset = hat->second.x;
    row.y_offset = hat->second.y;
    return &hat_rows_.emplace(id, std::vector<ro::EffectRow>{std::move(row)}).first->second;
}

bool EntityFx::holds(std::uint32_t unit, std::uint32_t token) const {
    if (token >= hat_base) {
        const auto worn = worn_.find(unit);
        const auto offset = token - hat_base;
        return worn != worn_.end() && (offset >> 16) == worn->second.generation &&
               worn->second.ids.contains(int(offset & 0xffff));
    }
    const auto links = links_.find(unit);
    if (links == links_.end()) return false;
    const auto offset = token - token_base;
    const auto slot = offset % 8;
    return offset / 8 == links->second.generation && slot < links->second.targets.size() &&
           links->second.targets[slot] != 0;
}

void EntityFx::hats_changed(std::uint32_t unit) {
    auto& worn = worn_[unit];
    ++worn.generation;
    for (const int id : worn.ids) {
        const auto hat = hats_.find(id);
        if (hat == hats_.end()) continue;
        const auto token = hat_base + (std::uint32_t(worn.generation) << 16) + std::uint32_t(id);
        // A resource file plays as a STR row; otherwise hatEffectID is an
        // EffectTable entry (spamHatEffect "EffectTable fallback", persistent).
        const auto effect = hat->second.resource.empty() ? std::to_string(hat->second.effect_id) : "hat:" + std::to_string(id);
        if (hat->second.resource.empty() && hat->second.effect_id <= 0) continue;
        effects_.push_back({effect, unit, 0, true, token});
    }
}

void EntityFx::clear_map() {
    quests_.clear();
    boss_.reset();
    boss_name_.clear();
    worn_.clear();
    links_.clear();
}

ro::protocol::Bytes EntityFx::encode_cartoff() { return Bytes{std::uint8_t(cz_req_cartoff), std::uint8_t(cz_req_cartoff >> 8)}; }

void EntityFx::observe(std::span<const std::uint8_t> p) {
    switch (u16(p, 0)) {
    case zc_boss_info: // Entity.js onMarkMvp: removeNpcMark('mvp'), then addNpcMark for type 1.
        boss_.reset();
        // minimap-markers: type 2 (BOSS_INFO_ALIVE_WITHMSG) has the cell too
        // (rathena clif_bossmapinfo), roBrowserLegacy marks only type 1.
        if (p.size() >= 11 && (p[2] == 1 || p[2] == 2)) boss_ = std::pair{std::uint16_t(u32(p, 3)), std::uint16_t(u32(p, 7))};
        if (p.size() >= 70) boss_name_ = text(p, 19, 51);
        break;
    case zc_overweight_percent: // Item.js onRecoverPenaltyOverweight (overWeightPercent)
        if (p.size() >= 6 && u32(p, 2) > 0 && u32(p, 2) <= 100) overweight_percent_ = int(u32(p, 2));
        break;
    case ro::protocol::zc_npcack_mapmove: // a new map: its NPC marks and boss go (MiniMap.js resets on map change)
        clear_map();
        break;
    default: break;
    }
}

bool EntityFx::handle(std::span<const std::uint8_t> p) {
    if (p.size() < 2) return false;
    switch (u16(p, 0)) {
    case zc_showscript: { // Entity.js onEntityTalk (the ZC_NOTIFY_CHAT handler)
        Bytes chat(p.begin(), p.end());
        put16(chat, 0, ro::protocol::zc_notify_chat);
        rewrites_.push_back(std::move(chat));
        return true;
    }
    case zc_skill_entry2: { // Entity.js onSkillAppear: EffectManager.spamSkillZone(job, x, y, AID, creator)
        if (p.size() < 17) return true;
        Bytes unit(23, 0);
        put16(unit, 0, ro::protocol::zc_skill_entry5);
        put16(unit, 2, 23);
        put32(unit, 4, u32(p, 2));        // AID
        put32(unit, 8, u32(p, 6));        // creatorAID
        put16(unit, 12, u16(p, 10));      // x
        put16(unit, 14, u16(p, 12));      // y
        put32(unit, 16, p[14]);           // job (unit ID, UNT_GRAFFITI)
        unit[20] = 0;                     // range
        unit[21] = p[15];                 // isVisible
        unit[22] = 1;                     // level (not in ZC_SKILL_ENTRY2)
        rewrites_.push_back(std::move(unit));
        return true;
    }
    case zc_skill_scale: { // Skill.js: SKILL_SCALE is hooked to onSkillToGround
        if (p.size() < 18) return true;
        Bytes ground(18, 0);
        put16(ground, 0, ro::protocol::zc_notify_groundskill);
        put16(ground, 2, u16(p, 6));      // SKID
        put32(ground, 4, u32(p, 2));      // AID
        put16(ground, 8, u16(p, 8));      // level
        put16(ground, 10, u16(p, 10));    // x
        put16(ground, 12, u16(p, 12));    // y
        put32(ground, 14, u32(p, 14));    // start time (cast time here)
        rewrites_.push_back(std::move(ground));
        return true;
    }
    case zc_highjump: { // Entity.js onEntityJump
        if (p.size() < 10) return true;
        Bytes stop(p.begin(), p.begin() + 10);
        put16(stop, 0, ro::protocol::zc_stopmove);
        rewrites_.push_back(std::move(stop));
        return true;
    }
    case zc_npcsprite_change: { // Entity.js onNPCViewChange: entity.job = value ("type is fixed")
        if (p.size() < 11) return true;
        Bytes look(15, 0);
        put16(look, 0, ro::protocol::zc_sprite_change);
        put32(look, 2, u32(p, 2));
        look[6] = 0; // LOOK_BASE
        put32(look, 7, u32(p, 7));
        rewrites_.push_back(std::move(look));
        return true;
    }
    case zc_fastmove: // Entity.js onEntityFastMove
        if (p.size() >= 10) fast_moves_.push_back({u32(p, 2), u16(p, 6), u16(p, 8)});
        return true;
    case zc_bladestop: // Entity.js onBladeStopPacket -> onBladeStopVisual both ways
        if (p.size() >= 14) blade_stops_.push_back({u32(p, 2), u32(p, 6), u32(p, 10) != 0});
        return true;
    case zc_quest_notify_effect: { // Entity.js onEntityQuestNotifyEffect
        if (p.size() < 14) return true;
        const auto npc = u32(p, 2);
        const auto effect = u16(p, 10);
        const auto color = std::int16_t(u16(p, 12));
        // 推論: rathena pc_show_questinfo (src/map/pc.cpp) hides an NPC's
        // icon with QTYPE_NONE + QMARK_NONE (0). roBrowser would still add a
        // yellow mark for colour 0 (Hercules clif.cpp documents 0 as
        // yellow, rathena script.hpp as QMARK_NONE); here it clears instead.
        if (effect == qtype_none && color == 0) {
            quests_.erase(npc);
            return true;
        }
        QuestMark mark{u16(p, 6), u16(p, 8)};
        // Emotions.js: indexes[81..87] = actions 80..86 ("ET_!QUEST" ...).
        if (effect != qtype_none && effect <= 6) mark.action = int(effect) + 80;
        switch (color + 1) {
        case 1: mark.colour = ro::Rgba{0xff, 0xff, 0x00, 255}; break; // yellow
        case 2: mark.colour = ro::Rgba{0xff, 0xa5, 0x00, 255}; break; // orange
        case 3: mark.colour = ro::Rgba{0x00, 0xe1, 0x6a, 255}; break; // green
        case 4: mark.colour = ro::Rgba{0x80, 0x00, 0x80, 255}; break; // purple
        default: break; // no minimap mark
        }
        // QTYPE_NONE with no colour removes what the NPC had (pc.cpp
        // pc_show_questinfo sends it when the quest no longer applies).
        if (mark.action < 0 && !mark.colour) quests_.erase(npc);
        else quests_[npc] = mark;
        return true;
    }
    case zc_hat_effect: { // Entity.js onHatEffects
        if (p.size() < 9) return true;
        const auto unit = u32(p, 4);
        const bool enabled = p[8] == 1;
        auto& worn = worn_[unit];
        for (std::size_t at = 9; at + 2 <= p.size(); at += 2) {
            const int id = std::int16_t(u16(p, at));
            // review full R4: PacketStructure.js reads readShort (rathena and
            // Hercules declare uint16); an ID <= 0 has no hateffectinfo row and
            // would overflow the token (hat_base + generation << 16 + id).
            if (id <= 0) continue;
            if (enabled) worn.ids.insert(id);
            else worn.ids.erase(id);
        }
        hats_changed(unit);
        return true;
    }
    case zc_mvp: // Entity.js onEntityMvpReward: EF_MVP on the unit
        if (p.size() >= 6) effects_.push_back({ef_mvp, u32(p, 2)});
        return true;
    case zc_millenniumshield: { // Skill.js onMillenniumShield
        // EF_MILSHIELD_STR is a one-shot STR (EffectTable.js 749), so the
        // "remove existing" step has nothing left to stop here.
        if (p.size() >= 10 && std::int16_t(u16(p, 6)) > 0 && std::int16_t(u16(p, 8)) > 0) {
            effects_.push_back({ef_milshield_str, u32(p, 2)});
        }
        return true;
    }
    case zc_devotionlist: { // Skill.js onDevotionList: remove the caster's EF_LINELINK, one per target
        if (p.size() < 28) return true;
        const auto caster = u32(p, 2);
        auto& links = links_[caster];
        ++links.generation;
        links.targets.clear();
        for (std::size_t i = 0; i < 5; ++i) links.targets.push_back(u32(p, 6 + i * 4));
        for (std::size_t i = 0; i < 5; ++i) {
            if (!links.targets[i]) continue;
            const auto token = token_base + std::uint32_t(links.generation) * 8 + std::uint32_t(i);
            effects_.push_back({ef_linelink, caster, links.targets[i], true, token});
        }
        return true;
    }
    case zc_autorun_skill: { // Skill.js onAutoCastSkill -> SkillWindow.useSkill(data)
        if (p.size() < 39) return true;
        AutoSkill skill;
        skill.skill = u16(p, 2);
        skill.type = u32(p, 4);
        skill.level = u16(p, 8);
        skill.sp = u16(p, 10);
        skill.range = u16(p, 12);
        skill.name = text(p, 14, 24);
        autorun_ = std::move(skill);
        return true;
    }
    case zc_ack_reqnameall_npc: // Entity.js onEntityIdentity (display.name or fakename)
        if (p.size() >= 58) {
            if (auto name = text(p, 10, 24); !name.empty()) names_.emplace_back(u32(p, 2), std::move(name));
        }
        return true;
    default: return false;
    }
}
