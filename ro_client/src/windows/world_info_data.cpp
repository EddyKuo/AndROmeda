#include "windows/world_info_data.hpp"

#include <algorithm>
#include <cstring>
#include <iostream>

using namespace world_info;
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
    [[nodiscard]] std::uint64_t u64(std::size_t at) const {
        return std::uint64_t(u32(at)) | (std::uint64_t(u32(at + 4)) << 32);
    }
    // A NUL-padded text field; bytes that are not UTF-8 become '?'.
    [[nodiscard]] std::string str(std::size_t at, std::size_t n) const {
        if (at >= p.size()) return {};
        n = std::min(n, p.size() - at);
        std::string s(reinterpret_cast<const char*>(p.data() + at), n);
        s.resize(std::strlen(s.c_str()));
        std::size_t i = 0;
        while (i < s.size()) {
            const unsigned char c = static_cast<unsigned char>(s[i]);
            const std::size_t k = c < 0x80 ? 1 : (c >> 5) == 6 ? 2 : (c >> 4) == 14 ? 3 : (c >> 3) == 30 ? 4 : 0;
            bool ok = k > 0 && i + k <= s.size();
            for (std::size_t j = 1; ok && j < k; ++j) ok = (static_cast<unsigned char>(s[i + j]) & 0xc0) == 0x80;
            if (!ok) {
                s[i] = '?';
                ++i;
            } else {
                i += k;
            }
        }
        return s;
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
    Out& str(std::size_t at, const std::string& s, std::size_t n) {
        std::memcpy(b.data() + at, s.data(), std::min(s.size(), n - 1));
        return *this;
    }
};

} // namespace

void WorldInfoData::add_lengths(ro::protocol::PacketLengths& lengths) {
    // sizeof the rathena structs at PACKETVER 20260219; -1 = length at offset 2.
    constexpr std::pair<std::uint16_t, int> known[]{
        {zc_all_ach_list, -1},
        {zc_ach_update, 66},
        {zc_req_ach_reward_ack, 7},
        {zc_ack_open_banking, 4},
        {zc_ack_close_banking, 4},
        {zc_banking_check, 12},
        {zc_ack_banking_deposit, 16},
        {zc_ack_banking_withdraw, 16},
        {zc_ui_open, 7},
        {zc_ui_action, 10},
        {zc_claninfo, -1},
        {zc_notify_clan_connectinfo, 6},
        {zc_ack_clan_leave, 2},
        {zc_notify_clan_chat, -1},
        {zc_repute_info, -1},
        {zc_repute_open, 18},
        {zc_notify_ranking, 14},
        {zc_mapproperty_r2, 8},
        {zc_monster_info, 29},
        {zc_goldpccafe_point, 12},
        {zc_navigation_active, 27},
        {zc_ack_upload_macro_detector, 10},
        {zc_complete_upload_macro_detector_captcha, 2},
        {zc_ack_apply_macro_detector, 6},
        {zc_apply_macro_detector, 8},
        {zc_apply_macro_detector_captcha, -1},
        {zc_req_answer_macro_detector, 7},
        {zc_close_macro_detector, 6},
        {zc_ack_preview_macro_detector, 12},
        {zc_preview_macro_detector_captcha, -1},
        {zc_ack_player_aid_in_range, -1},
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

// One 50-byte achievement entry (clif_achievement_list_all: id.L
// completed.B count[10].L completed_time.L rewarded.B).
void WorldInfoData::read_achievement(std::span<const std::uint8_t> p, std::size_t at, bool announce) {
    const In in{p};
    AchievementState a;
    a.id = in.u32(at);
    a.completed = in.u8(at + 4) != 0;
    for (std::size_t i = 0; i < a.counts.size(); ++i) a.counts[i] = in.u32(at + 5 + i * 4);
    a.completed_at = in.u32(at + 45);
    a.rewarded = in.u8(at + 49) != 0;
    if (a.id == 0) return;
    const auto old = achievements.find(a.id);
    // The raw completion time, to check what the window shows against what
    // the server sent (achievement_date.hpp).
    if (a.completed && (old == achievements.end() || old->second.completed_at != a.completed_at)) {
        std::cerr << "achievement " << a.id << " completed_at " << a.completed_at << '\n';
    }
    // Achievement.js onAchievementUpdate: announce a new completion.
    if (announce && a.completed && (old == achievements.end() || !old->second.completed)) {
        ach_completed_now.push_back(a.id);
    }
    achievements[a.id] = a;
}

bool WorldInfoData::handle(std::span<const std::uint8_t> packet) {
    const In in{packet};
    switch (in.u16(0)) {
    // --- achievements (roBrowserLegacy Engine/MapEngine/Achievement.js) ----
    case zc_all_ach_list: {
        // 0a23 len.W count.L points.L level.W exp.L next.L { 50-byte entry }*
        const std::uint32_t count = in.u32(4);
        ach_points = in.u32(8), ach_level = in.u16(12), ach_exp = in.u32(14), ach_next = in.u32(18);
        for (std::uint32_t i = 0; i < count && in.has(22 + std::size_t(i) * 50, 50); ++i) {
            read_achievement(packet, 22 + std::size_t(i) * 50, false);
        }
        ach_known = true;
        ++ach_version;
        return true;
    }
    case zc_ach_update:
        // 0a24 points.L level.W exp.L next.L entry(50)
        ach_points = in.u32(2), ach_level = in.u16(6), ach_exp = in.u32(8), ach_next = in.u32(12);
        read_achievement(packet, 16, true);
        ach_known = true;
        ++ach_version;
        return true;
    case zc_req_ach_reward_ack: {
        // 0a26 result.B id.L. rathena achievement.cpp achievement_get_reward
        // sends 1 after giving the reward and 0 for every refusal;
        // roBrowserLegacy Engine/MapEngine/Achievement.js
        // onRequestAchievementRewardACK reads the byte as "failed" (0 =
        // claimed). This client follows the server it talks to.
        const auto id = in.u32(3);
        if (in.u8(2) == 1) {
            if (const auto found = achievements.find(id); found != achievements.end()) found->second.rewarded = true;
        } else {
            say("無法領取成就獎勵", {255, 120, 120, 255});
        }
        ++ach_version;
        return true;
    }

    // --- bank (Engine/MapEngine/Bank.js) -------------------------------------
    case zc_ack_open_banking:
        // Bank.js onOpenBank: ask for the balance right away.
        send(Out(6, cz_req_banking_check).u32(2, self).b);
        return true;
    case zc_banking_check:
        // 09a6 money.Q reason.W
        bank_money = std::int64_t(in.u64(2));
        bank_known = true, bank_reason = 0, ++bank_answers;
        if (bank_looks > 0) {
            --bank_looks;
            return true;
        }
        bank_shown = true;
        bank_error.clear();
        ++bank_version;
        return true;
    case zc_ack_banking_deposit: {
        // 09a8 reason.W money.Q zeny.L (rathena e_BANKING_DEPOSIT_ACK)
        const auto reason = in.u16(2);
        bank_money = std::int64_t(in.u64(4));
        bank_known = true, bank_reason = int(reason), ++bank_answers;
        zeny = std::int32_t(in.u32(12));
        // Bank.js onBankDepoUpdate: 2 -> msg 2780 / 2456, 3 -> 2783 / 2787.
        if (reason == 0) bank_error.clear();
        else if (reason == 2) bank_error = "身上的 Zeny 不足", say("身上的 Zeny 不足，無法存款", {255, 120, 120, 255});
        else if (reason == 3) bank_error = "超過上限", say("身上的 Zeny 超過上限", {255, 120, 120, 255});
        ++bank_version;
        return true;
    }
    case zc_ack_banking_withdraw: {
        // 09aa reason.W money.Q zeny.L (e_BANKING_WITHDRAW_ACK)
        const auto reason = in.u16(2);
        bank_money = std::int64_t(in.u64(4));
        bank_known = true, bank_reason = int(reason), ++bank_answers;
        zeny = std::int32_t(in.u32(12));
        // Bank.js onBankWithdrawUpdate: 1 -> msg 2786 / 2455.
        if (reason == 0) bank_error.clear();
        else if (reason == 1) bank_error = "銀行存款不足", say("銀行存款不足", {255, 120, 120, 255});
        ++bank_version;
        return true;
    }
    case zc_ack_close_banking:
        bank_shown = false;
        ++bank_version;
        return true;

    // --- UI open (Engine/MapEngine/UIOpen.js) --------------------------------
    case zc_ui_open: {
        // 0ae2 type.B data.L. Other types (stylist, enchant, ...) belong to
        // other windows: leave them to the next handler.
        const auto type = in.u8(2);
        if (type == out_ui_attendance) {
            attendance = std::int32_t(in.u32(3));
            ++attendance_version;
        } else if (type == out_ui_bank) {
            bank_open();
        } else if (type != out_ui_captcha && type != out_ui_macro) {
            return false;
        }
        ui_open_type = type;
        ++ui_open_version;
        return true;
    }
    case zc_ui_action:
        // 0af0 action.L data.L (clif_attendence_response): the new counter;
        // action is feature.attendance_close (close the window).
        attendance = std::int32_t(in.u32(6));
        attendance_close = in.u32(2) != 0;
        say("已領取出席獎勵，請到信箱（RODEX）收取");
        ++attendance_version;
        return true;

    // --- clan (Engine/MapEngine/Clan.js) -------------------------------------
    case zc_claninfo: {
        // 098a len.W id.L name.24B master.24B map.16B allies.B antagonists.B { name.24B }*
        clan.known = true;
        clan.id = in.u32(4);
        clan.name = in.str(8, 24);
        clan.master = in.str(32, 24);
        clan.map = in.str(56, 16);
        const int allies = in.u8(72), antagonists = in.u8(73);
        clan.allies.clear();
        clan.antagonists.clear();
        for (int i = 0; i < allies + antagonists; ++i) {
            const auto name = in.str(74 + std::size_t(i) * 24, 24);
            (i < allies ? clan.allies : clan.antagonists).push_back(name);
        }
        ++clan_version;
        return true;
    }
    case zc_notify_clan_connectinfo:
        clan.online = std::int16_t(in.u16(2));
        clan.total = std::int16_t(in.u16(4));
        ++clan_version;
        return true;
    case zc_ack_clan_leave:
        clan = {};
        ++clan_version;
        return true;
    case zc_notify_clan_chat: {
        // 098e len.W name.24B message (Clan.js onNotifyClanChat).
        const auto name = in.str(4, 24);
        const auto text = in.str(28, in.u16(2) > 28 ? in.u16(2) - 28 : 0);
        say("[氏族] " + (name.empty() ? text : name + ": " + text), {120, 230, 170, 255});
        return true;
    }

    // --- reputation (UI/Components/Reputation/Reputation.js) ----------------
    case zc_repute_info:
        // 0b8d len.W success.B { type.Q points.q }*
        for (std::size_t at = 5; in.has(at, 16); at += 16) reputation[in.u64(at)] = std::int64_t(in.u64(at + 8));
        ++reputation_version;
        return true;
    case zc_repute_open:
        // 0b8e table.Q type.L mode.L
        repute_open = std::pair{in.u64(2), in.u32(10)};
        ++reputation_version;
        return true;

    // --- PvP (Engine/MapEngine/MapState.js) ----------------------------------
    case zc_mapproperty_r2:
        // 099b property.W flags.L; clif_map_property also goes to other units'
        // owners, but only the hero's map matters here.
        map_property = in.u16(2);
        map_flags = in.u32(4);
        if (!(map_flags & 1)) {
            pvp_rank = pvp_total = 0;
            pvp_since_ms = -1;
        }
        ++pvp_version;
        return true;
    case zc_notify_ranking:
        // 019a id.L ranking.L total.L: sent to the area for every player;
        // only the hero's own line is shown (MapState.js onNotifyRanking).
        if (in.u32(2) == self) {
            pvp_rank = in.u32(6), pvp_total = in.u32(10);
            // PvPTimer.show when total > 0 and ranking 1, hide otherwise.
            if (pvp_total > 0 && pvp_rank == 1) {
                if (pvp_since_ms < 0) pvp_since_ms = now_ms;
            } else {
                pvp_since_ms = -1;
            }
            ++pvp_version;
        }
        return true;

    // --- Sense (Engine/MapEngine/Skill.js onSense) ---------------------------
    case zc_monster_info: {
        MonsterInfo m;
        m.job = in.u16(2), m.level = in.u16(4), m.size = in.u16(6), m.hp = in.u32(8);
        m.def = std::int16_t(in.u16(12)), m.race = in.u16(14), m.mdef = std::int16_t(in.u16(16));
        m.element = in.u16(18);
        for (std::size_t i = 0; i < m.elements.size(); ++i) m.elements[i] = in.u8(20 + i);
        sense = m;
        ++sense_version;
        return true;
    }

    // --- Gold PC (Engine/MapEngine/PCGoldTimer.js) ---------------------------
    case zc_goldpccafe_point:
        goldpc_active = in.u8(2) != 0;
        goldpc_mode = in.u8(3);
        goldpc_point = std::int32_t(in.u32(4));
        goldpc_played = std::int32_t(in.u32(8));
        ++goldpc_version;
        return true;

    // --- navigation (clif_navigateTo) ----------------------------------------
    case zc_navigation_active: {
        // 08e2 kind.B services.B hide.B map.16B x.W y.W mob.W
        NaviRequest r;
        r.kind = in.u8(2), r.services = in.u8(3), r.hide_window = in.u8(4) != 0;
        r.map = in.str(5, 16);
        if (r.map.ends_with(".gat")) r.map.resize(r.map.size() - 4);
        r.x = in.u16(21), r.y = in.u16(23), r.mob = in.u16(25);
        navi = r;
        ++navi_version;
        return true;
    }

    // --- macro detector (Engine/MapEngine/Captcha.js) ------------------------
    case zc_ack_upload_macro_detector: {
        // 0a53 key.4B flag.L: 0 = send the image in chunks (Captcha.js
        // onUploadRequest: 1024 bytes; here 504, so a chunk packet is 512
        // bytes and a few of them fill rathena's 2 KB buffer exactly).
        // review client#30: a short packet (u32 reads 0 past the end) is not
        // a "send it" answer and has no key to copy.
        if (packet.size() >= 10 && in.u32(6) == 0 && !upload_.empty()) {
            for (std::size_t at = 0; at < upload_.size(); at += 504) {
                const std::size_t n = std::min<std::size_t>(504, upload_.size() - at);
                Out out(8 + n, cz_upload_macro_detector_captcha);
                out.u16(2, std::uint16_t(8 + n));
                std::memcpy(out.b.data() + 4, packet.data() + 2, 4);
                std::memcpy(out.b.data() + 8, upload_.data() + at, n);
                upload_chunks_.push_back(std::move(out.b));
            }
        } else {
            say("驗證圖片上傳失敗", {255, 120, 120, 255});
        }
        upload_.clear();
        return true;
    }
    case zc_complete_upload_macro_detector_captcha:
        say("驗證圖片已上傳");
        return true;
    case zc_ack_apply_macro_detector: {
        // 0a57 status.L: msg 2877 / 2878 / 2879.
        const auto status = in.u32(2);
        say(status == 0   ? "已送出外掛檢測"
            : status == 1 ? "伺服器沒有登錄外掛檢測用的驗證圖片"
            : status == 2 ? "對方已在檢測中"
                          : "外掛檢測：未知狀態 " + std::to_string(status),
            {255, 120, 120, 255});
        return true;
    }
    case zc_apply_macro_detector:
        // 0a58 size.W key.4B: the image chunks follow.
        answer_image = {{}, in.u16(2), false};
        captcha_status = -1;
        return true;
    case zc_apply_macro_detector_captcha:
    case zc_preview_macro_detector_captcha: {
        // len.W key.4B data
        auto& target = in.u16(0) == zc_apply_macro_detector_captcha ? answer_image : preview_image;
        const std::size_t len = std::min<std::size_t>(in.u16(2), packet.size());
        if (len > 8) target.image.insert(target.image.end(), packet.begin() + 8, packet.begin() + std::ptrdiff_t(len));
        if (target.image.size() >= target.expected && target.expected > 0) {
            target.complete = true;
            // Captcha.js onApplyCaptcha: shown with the defaults until
            // ZC_REQ_ANSWER_MACRO_DETECTOR says otherwise (3 tries, 60 s).
            if (&target == &answer_image) {
                captcha_retry = 3, captcha_timeout_ms = 60000, captcha_asked_ms = now_ms;
                send(Out(2, cz_complete_apply_macro_detector_captcha).b);
            }
            ++captcha_version;
        }
        return true;
    }
    case zc_req_answer_macro_detector:
        // 0a5b retry.B timeout.L
        captcha_retry = in.u8(2), captcha_timeout_ms = std::int32_t(in.u32(3));
        captcha_asked_ms = now_ms;
        ++captcha_version;
        return true;
    case zc_close_macro_detector:
        // 0a5d status.L (e_macro_detect_status: 0 timeout, 1 incorrect, 2 good)
        captcha_status = std::int32_t(in.u32(2));
        answer_image = {};
        say(captcha_status == 2 ? "驗證成功" : "驗證失敗", captcha_status == 2 ? ro::Rgba{140, 220, 140, 255}
                                                                              : ro::Rgba{255, 120, 120, 255});
        ++captcha_version;
        return true;
    case zc_ack_preview_macro_detector:
        // 0a6a flag.L size.W key.4B
        if (in.u32(2) == 0) preview_image = {{}, in.u16(6), false};
        else say("沒有這個驗證圖片", {255, 120, 120, 255});
        return true;
    case zc_ack_player_aid_in_range:
        players_in_range.clear();
        for (std::size_t at = 4; at + 4 <= std::min<std::size_t>(in.u16(2), packet.size()); at += 4) {
            players_in_range.push_back(in.u32(at));
        }
        ++captcha_version;
        return true;
    default: return false;
    }
}

std::vector<ro::protocol::Bytes> WorldInfoData::take_outbox() {
    auto out = std::exchange(outbox_, {});
    if (!upload_chunks_.empty()) {
        out.push_back(std::move(upload_chunks_.front()));
        upload_chunks_.pop_front();
    }
    return out;
}

void WorldInfoData::request_reward(std::uint32_t achievement) {
    send(Out(6, cz_req_ach_reward).u32(2, achievement).b);
}

void WorldInfoData::bank_open() { send(Out(6, cz_req_open_banking).u32(2, self).b); }
void WorldInfoData::bank_look() {
    ++bank_looks;
    send(Out(6, cz_req_banking_check).u32(2, self).b);
}
void WorldInfoData::bank_close() {
    send(Out(6, cz_req_close_banking).u32(2, self).b);
    bank_shown = false;
    ++bank_version;
}
void WorldInfoData::bank_deposit(std::int32_t money) {
    send(Out(10, cz_req_banking_deposit).u32(2, self).u32(6, std::uint32_t(money)).b);
}
void WorldInfoData::bank_withdraw(std::int32_t money) {
    send(Out(10, cz_req_banking_withdraw).u32(2, self).u32(6, std::uint32_t(money)).b);
}
void WorldInfoData::open_ui(std::uint8_t type) { send(Out(3, cz_open_ui).u8(2, type).b); }
void WorldInfoData::claim_attendance() { send(Out(2, cz_req_check_attendance).b); }

void WorldInfoData::clan_chat(const std::string& self_name, const std::string& text) {
    // ProcessCommand.js "cl": "<name> : <message>" (clif_process_message checks the name).
    const std::string line = self_name + " : " + text;
    Out out(4 + line.size() + 1, cz_clan_chat);
    out.u16(2, std::uint16_t(out.b.size()));
    std::memcpy(out.b.data() + 4, line.data(), line.size());
    send(std::move(out.b));
}

void WorldInfoData::captcha_register(const std::string& answer, std::vector<std::uint8_t> deflated_bmp) {
    // 0a52 answer.16B size.W; the image goes after ZC_ACK_UPLOAD_MACRO_DETECTOR.
    Out out(20, cz_req_upload_macro_detector);
    out.str(2, answer, 16).u16(18, std::uint16_t(deflated_bmp.size()));
    upload_ = std::move(deflated_bmp);
    send(std::move(out.b));
}
void WorldInfoData::captcha_preview(std::int32_t id) {
    send(Out(6, cz_req_preview_macro_detector).u32(2, std::uint32_t(id)).b);
}
void WorldInfoData::captcha_players_in_range(int x, int y, int radius) {
    send(Out(7, cz_req_player_aid_in_range).u16(2, std::uint16_t(x)).u16(4, std::uint16_t(y)).u8(6, std::uint8_t(radius)).b);
}
void WorldInfoData::captcha_apply(std::uint32_t account) {
    send(Out(6, cz_req_apply_macro_detector).u32(2, account).b);
}
void WorldInfoData::captcha_answer(const std::string& answer) {
    send(Out(18, cz_ack_answer_macro_detector).str(2, answer, 16).b);
}
