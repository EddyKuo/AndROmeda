#include "windows/family_data.hpp"

namespace {

using ro::protocol::Bytes;

std::uint32_t le32(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint32_t(p[at]) | std::uint32_t(p[at + 1]) << 8 | std::uint32_t(p[at + 2]) << 16 |
           std::uint32_t(p[at + 3]) << 24;
}
std::uint16_t le16(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint16_t(p[at] | p[at + 1] << 8);
}
// A NUL-padded name of up to n bytes.
std::string name_at(std::span<const std::uint8_t> p, std::size_t at, std::size_t n) {
    std::string out;
    for (std::size_t i = at; i < at + n && i < p.size() && p[i]; ++i) out += char(p[i]);
    return out;
}
void put16(Bytes& b, std::uint16_t v) {
    b.push_back(std::uint8_t(v));
    b.push_back(std::uint8_t(v >> 8));
}
void put32(Bytes& b, std::uint32_t v) {
    put16(b, std::uint16_t(v));
    put16(b, std::uint16_t(v >> 16));
}
// Fills the %s of a message in turn.
std::string fill(std::string text, const std::vector<std::string>& values) {
    std::size_t from = 0;
    for (const auto& value : values) {
        const auto at = text.find("%s", from);
        if (at == std::string::npos) break;
        text.replace(at, 2, value);
        from = at + value.size();
    }
    return text;
}

} // namespace

namespace family {

Bytes encode_join_couple(std::uint32_t aid, std::uint32_t gid, bool accept) {
    // PacketStructure.js CZ.JOIN_COUPLE: AID.L GID.L answer.L.
    Bytes b;
    put16(b, cz_join_couple);
    put32(b, aid);
    put32(b, gid);
    put32(b, accept ? 1 : 0);
    return b;
}

Bytes encode_join_baby(std::uint32_t father, std::uint32_t mother, bool accept) {
    // rathena PACKET_CZ_JOIN_BABY: father_AID.L mother_AID.L accepted.L.
    Bytes b;
    put16(b, cz_join_baby);
    put32(b, father);
    put32(b, mother);
    put32(b, accept ? 1 : 0);
    return b;
}

Bytes encode_req_join_baby(std::uint32_t aid) {
    // PacketStructure.js CZ.REQ_JOIN_BABY, rathena clif_parse_Adopt_request: AID.L.
    Bytes b;
    put16(b, cz_req_join_baby);
    put32(b, aid);
    return b;
}

std::string shout_text(std::uint16_t skill, const std::string& name, const std::string& partner,
                       const std::string& protect_words) {
    if (!partner.empty() && (skill == we_male || skill == we_female)) return partner + " !!  " + protect_words;
    if (!partner.empty() && skill == we_callpartner) return partner + " !!  " + name + " \u2661";
    return name + " !!";
}

} // namespace family

void FamilyData::add_lengths(ro::protocol::PacketLengths& lengths) {
    // rathena src/map/clif_packetdb.hpp (sizes kept at PACKETVER 20260219).
    lengths.set(family::zc_req_couple, 34);
    lengths.set(family::cz_join_couple, 14);
    lengths.set(family::zc_start_couple, 2);
    lengths.set(family::cz_req_join_couple, 6);
    lengths.set(family::zc_couplename, 26);
    lengths.set(family::zc_congratulation, 6);
    lengths.set(family::zc_req_baby, 34);
    lengths.set(family::cz_join_baby, 14);
    lengths.set(family::zc_start_baby, 2);
    lengths.set(family::cz_req_join_baby, 6);
    lengths.set(family::zc_divorce, 26);
    lengths.set(family::zc_babymsg, 6);
}

std::string FamilyData::msg(std::size_t id, const char* fallback) const {
    if (messages && id < messages->size() && !(*messages)[id].empty()) return (*messages)[id];
    return fallback;
}

bool FamilyData::handle(std::span<const std::uint8_t> p) {
    if (p.size() < 2) return false;
    const auto id = le16(p, 0);
    switch (id) {
    case family::zc_req_couple:
    case family::zc_req_baby: {
        if (p.size() < 34) return true;
        invite = Invite{id == family::zc_req_baby, le32(p, 2), le32(p, 6), name_at(p, 10, 24)};
        ++version;
        traces_.push_back(std::string(invite->baby ? "adoption offer from " : "marriage proposal from ") + invite->name +
                          " (" + std::to_string(invite->aid) + ", " + std::to_string(invite->gid) + ")");
        return true;
    }
    case family::zc_start_couple:
    case family::zc_start_baby:
        // rathena clif_marriage_process (commented out): "no longer being officially used".
        traces_.push_back(id == family::zc_start_couple ? "ZC_START_COUPLE" : "ZC_START_BABY");
        return true;
    case family::zc_couplename:
        // clif_callpartner (WE_CALLPARTNER): the caster's partner's name, empty
        // when none, sent to the caster's AREA, so not always the hero's own
        // (seen live 2026-12-06: the called partner gets its own name).
        if (p.size() < 26) return true;
        {
            const auto name = name_at(p, 2, 24);
            if (!name.empty() && name != self_name) {
                partner = name;
                ++version;
            }
            traces_.push_back("partner call: " + (name.empty() ? std::string("(none)") : name));
        }
        return true;
    case family::zc_congratulation:
        if (p.size() < 6) return true;
        weddings_.push_back(le32(p, 2));
        traces_.push_back("wedding effect on " + std::to_string(le32(p, 2)));
        return true;
    case family::zc_divorce: {
        // MSG_DIVORCE (836) "%s先生和 %s小姐已離婚了": the hero and the
        // partner, husband first (推論: openkore divorced() fills in its own
        // name and the packet's).
        if (p.size() < 26) return true;
        const auto other = name_at(p, 2, 24);
        partner.clear();
        ++version;
        const auto text = msg(836, "%s 和 %s 已離婚了");
        notices_.push_back({fill(text, self_male ? std::vector<std::string>{self_name, other}
                                                 : std::vector<std::string>{other, self_name}),
                            ro::Rgba{255, 200, 120, 255}});
        traces_.push_back("divorced from " + other);
        return true;
    }
    case family::zc_babymsg: {
        // clif_Adopt_reply: 0 MSG_BABY1 (899), 1 MSG_BABY2 (900), 2 MSG_BABY3 (916).
        if (p.size() < 6) return true;
        const auto type = le32(p, 2);
        static constexpr std::size_t ids[3]{899, 900, 916};
        static constexpr const char* fallbacks[3]{"領養過一次小孩的父母，不能再領養其它小孩了",
                                                  "兩位父母雙方都要等級超過70級以上，才能領養小孩",
                                                  "結過婚的角色，不能被領養"};
        if (type < 3) notices_.push_back({msg(ids[type], fallbacks[type]), ro::Rgba{255, 200, 120, 255}});
        traces_.push_back("adoption message " + std::to_string(type));
        return true;
    }
    default:
        return false;
    }
}

std::pair<std::string, std::vector<std::string>> FamilyData::invite_text() const {
    if (!invite) return {};
    if (invite->baby) {
        // MSG_SUGGEST_BABY (794), then the warning MSG_SUGGEST_BABY3 (2965,
        // its "\n" split into lines).
        std::vector<std::string> lines{msg(794, "有人想要領養您， 請問您要答應嗎?"), invite->name};
        auto warning = msg(2965, "");
        for (std::size_t at; (at = warning.find("\\n")) != std::string::npos;) {
            lines.push_back(warning.substr(0, at));
            warning.erase(0, at + 2);
        }
        if (!warning.empty()) lines.push_back(warning);
        return {"領養", lines};
    }
    // MSG_SUGGEST_COUPLE (737).
    return {"求婚", {msg(737, "有人向您求婚, 您要不要答應?"), invite->name}};
}

void FamilyData::answer(bool accept) {
    if (!invite) return;
    outbox_.push_back(invite->baby ? family::encode_join_baby(invite->aid, invite->gid, accept)
                                   : family::encode_join_couple(invite->aid, invite->gid, accept));
    traces_.push_back(std::string(invite->baby ? "adoption " : "proposal ") + (accept ? "accepted" : "refused"));
    invite.reset();
    ++version;
}

void FamilyData::adopt(std::uint32_t aid, const std::string& name) {
    outbox_.push_back(family::encode_req_join_baby(aid));
    traces_.push_back("adoption request to " + name + " (" + std::to_string(aid) + ")");
}
