#include "windows/mail_refine_data.hpp"
#include "locale/fallback_names.hpp"

#include <algorithm>
#include <cstring>

using namespace mail_refine;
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
    // A NUL-padded text field (rathena sends UTF-8 on this server; invalid
    // bytes are shown as '?').
    [[nodiscard]] std::string str(std::size_t at, std::size_t n) const {
        if (at >= p.size()) return {};
        n = std::min(n, p.size() - at);
        std::string out(reinterpret_cast<const char*>(p.data() + at), n);
        out.resize(std::strlen(out.c_str()));
        return valid(out);
    }
    static std::string valid(std::string s) {
        // Same rule as ro::protocol::display_name, without its '#' cut (mail
        // titles and bodies may contain '#').
        std::size_t i = 0;
        while (i < s.size()) {
            const unsigned char c = static_cast<unsigned char>(s[i]);
            const std::size_t n = c < 0x80 ? 1 : (c >> 5) == 6 ? 2 : (c >> 4) == 14 ? 3 : (c >> 3) == 30 ? 4 : 0;
            bool ok = n > 0 && i + n <= s.size();
            for (std::size_t k = 1; ok && k < n; ++k) ok = (static_cast<unsigned char>(s[i + k]) & 0xc0) == 0x80;
            if (!ok) {
                s[i] = '?';
                ++i;
            } else {
                i += n;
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
    Out& u64(std::size_t at, std::uint64_t v) {
        for (int i = 0; i < 8; ++i) b[at + i] = std::uint8_t(v >> (8 * i));
        return *this;
    }
    Out& str(std::size_t at, const std::string& s, std::size_t n) {
        std::memcpy(b.data() + at, s.data(), std::min(s.size(), n - 1));
        return *this;
    }
};

// Cuts UTF-8 text to at most max bytes without splitting a character.
std::string cut_utf8(const std::string& s, std::size_t max) {
    if (s.size() <= max) return s;
    std::size_t n = max;
    while (n > 0 && (static_cast<unsigned char>(s[n]) & 0xc0) == 0x80) --n;
    return s.substr(0, n);
}

// WriteRodex.js onClickSend / onClickValidateName: a leading '$' or '%'
// and tabs are removed.
std::string clean(std::string s) {
    if (!s.empty() && (s[0] == '$' || s[0] == '%')) s.erase(0, 1);
    std::erase(s, '\t');
    return s;
}

// Five ItemOptions {index.W value.W param.B}.
ro::protocol::ItemOptions read_options(const In& in, std::size_t at) {
    ro::protocol::ItemOptions options;
    for (auto& o : options) {
        o = {std::int16_t(in.u16(at)), std::int16_t(in.u16(at + 2)), in.u8(at + 4)};
        at += 5;
    }
    return options;
}

// PACKET_ZC_ACK_READ_RODEX_SUB at PACKETVER 20260219 (60 bytes): count.W
// ITID.L identified.B damaged.B cards 4*L location.L type.B view.W
// bindOnEquip.W options 5*5B refine.B grade.B.
MailItem read_item(const In& in, std::size_t at) {
    MailItem item;
    item.count = in.u16(at);
    item.item_id = in.u32(at + 2);
    item.identified = in.u8(at + 6) != 0;
    item.damaged = in.u8(at + 7) != 0;
    for (int c = 0; c < 4; ++c) item.cards[std::size_t(c)] = in.u32(at + 8 + 4 * std::size_t(c));
    item.type = in.u8(at + 28);
    item.options = read_options(in, at + 33);
    item.refine = in.u8(at + 58);
    item.grade = in.u8(at + 59);
    return item;
}

} // namespace

void MailRefineData::add_lengths(ro::protocol::PacketLengths& lengths) {
    // sizeof the rathena structs at PACKETVER 20260219; -1 = length at offset 2.
    constexpr std::pair<std::uint16_t, int> known[]{
        {zc_notify_unreadmail, 3},    {cz_open_mailbox2, 26},     {cz_refresh_mail_list2, 26},
        {cz_close_mailbox, 2},        {zc_ack_mail_list3, -1},    {cz_req_read_mail, 11},
        {zc_ack_read_rodex, -1},      {cz_req_zeny_from_mail, 11}, {zc_ack_zeny_from_mail, 12},
        {cz_req_item_from_mail, 11},  {zc_ack_item_from_mail, 12}, {cz_req_delete_mail, 11},
        {zc_ack_delete_mail, 11},     {cz_req_open_write_mail, 26}, {zc_ack_open_write_mail, 27},
        {cz_req_cancel_write_mail, 2}, {cz_req_add_item_to_mail, 6}, {zc_ack_add_item_rodex, 64},
        {cz_req_remove_item_mail, 6}, {zc_ack_remove_item_mail, 9}, {cz_checkname2, 27},
        {zc_checkname, 34},           {cz_req_write_mail2, -1},   {zc_write_mail_result, 3},
        {zc_open_refining_ui, 2},     {cz_refining_select_item, 4}, {zc_refining_material_list, -1},
        {cz_req_refining, 9},         {cz_close_refining_ui, 2},  {zc_broadcast_itemrefining_result, 32},
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

bool MailRefineData::handle(std::span<const std::uint8_t> packet) {
    const In in{packet};
    const auto item_text = [&](std::uint32_t id) {
        auto name = item_name ? item_name(id) : std::string{};
        return name.empty() ? fallback_names::item(id) : name;
    };
    switch (in.u16(0)) {
    // --- RODEX (roBrowserLegacy Engine/MapEngine/Rodex.js) -----------------
    case zc_notify_unreadmail:
        // 09e7 result.B: 1 = unread or unchecked mail (rodexIcon).
        unread = in.u8(2) != 0;
        ++unread_version;
        return true;
    case zc_ack_mail_list3: {
        // 0ac2 len.W unknown.B { tab.B id.Q read.B type.B sender.24B
        //   expire.L titleLength.W title.?B }* — rathena always sends the
        // whole box, newest first.
        std::vector<MailSummary> list;
        const std::size_t end = std::min<std::size_t>(in.u16(2), packet.size());
        std::size_t at = 5;
        while (at + 41 <= end) {
            MailSummary m;
            m.tab = in.u8(at);
            m.id = in.u64(at + 1);
            m.read = in.u8(at + 9) != 0;
            m.type = in.u8(at + 10);
            m.sender = in.str(at + 11, 24);
            m.expire_s = in.u32(at + 35);
            const std::uint16_t title_len = in.u16(at + 39);
            m.title = in.str(at + 41, title_len);
            at += 41 + title_len;
            list.push_back(std::move(m));
        }
        mails = std::move(list);
        ++list_version;
        return true;
    }
    case zc_ack_read_rodex: {
        // 0b63 len.W tab.B id.Q textLength.W zeny.Q itemCount.B text.?B items*60
        OpenedMail mail;
        mail.known = true;
        mail.tab = in.u8(4);
        mail.id = in.u64(5);
        const std::uint16_t text_len = in.u16(13);
        mail.zeny = std::int64_t(in.u64(15));
        const std::uint8_t count = in.u8(23);
        mail.body = in.str(24, text_len);
        std::size_t at = 24 + text_len;
        for (std::uint8_t i = 0; i < count && in.has(at, 60); ++i, at += 60) mail.items.push_back(read_item(in, at));
        // Rodex.getMailByID: sender and title come from the list.
        for (const auto& m : mails) {
            if (m.id == mail.id) mail.sender = m.sender, mail.title = m.title;
        }
        opened = std::move(mail);
        ++opened_version;
        return true;
    }
    case zc_ack_zeny_from_mail: {
        // 09f2 id.Q tab.B result.B; Rodex.js rodexGetZeny: 0 ok (msg 2591
        // MSI_GET_ZENY_FROM_MAIL_SUCCEED), 1 failed (2592), 2 over the limit (2593).
        const std::uint8_t result = in.u8(11);
        if (result == 0) {
            notice(msg(2591, "已領取 Zeny"));
            if (opened.id == in.u64(2)) opened.zeny = 0, ++opened_version;
        } else {
            notice(result == 2 ? msg(2593, "超過 Zeny 持有上限，無法領取") : msg(2592, "Zeny 領取失敗"),
                   {255, 120, 120, 255});
        }
        return true;
    }
    case zc_ack_item_from_mail: {
        // 09f4 id.Q tab.B result.B; rodexGetItem: 0 ok (2588
        // MSI_GET_ITEMS_FROM_MAIL_SUCCEED), 1 failed (2589), 2 too heavy or
        // no room (2590 MSI_GET_ITEMS_FROM_MAIL_OVERWEIGHT).
        const std::uint8_t result = in.u8(11);
        if (result == 0) {
            notice(msg(2588, "物品已放進背包"));
            if (opened.id == in.u64(2)) opened.items.clear(), ++opened_version;
        } else {
            notice(result == 2 ? msg(2590, "背包太重或沒有空位，請先整理背包") : msg(2589, "物品領取失敗"),
                   {255, 120, 120, 255});
        }
        return true;
    }
    case zc_ack_delete_mail: {
        // 09f6 tab.B id.Q — rathena sends it only on success (clif_mail_delete);
        // rodexDelete: msg 1038 MSI_MAIL_DELETE_SUCCESS, the row becomes
        // "deleted" (2907) and the read window closes.
        const std::uint64_t id = in.u64(3);
        notice(msg(1038, "郵件已刪除"));
        for (auto& m : mails) {
            if (m.id == id) m.deleted = true;
        }
        ++list_version;
        if (opened.id == id) opened = {}, ++opened_version;
        return true;
    }
    case zc_ack_open_write_mail: {
        // 0a12 receiver.24B result.B (clif_send_Mail_beginwrite_ack: 1 = may
        // write; 0 while storage or a trade is open or a mail is being written).
        if (in.u8(26) == 0) {
            notice("現在無法寫信（倉庫或交易視窗開著）", {255, 120, 120, 255});
            return true;
        }
        draft = {};
        draft.open = true;
        draft.receiver = in.str(2, 24);
        ++draft_version;
        return true;
    }
    case zc_checkname: {
        // 0a51 charId.L class.W level.W name.24B; char id 0 = no such
        // character (rodexCharacterInfo, msg 2615 MSI_FAILE_MAIL_RECIEVER_INFO).
        const std::uint32_t char_id = in.u32(2);
        if (char_id == 0) {
            draft.checked.reset();
            notice(msg(2615, "找不到這個收件人"), {255, 120, 120, 255});
        } else {
            draft.checked = MailDraft::Receiver{char_id, in.u16(6), in.u16(8), in.str(10, 24)};
        }
        ++draft_version;
        return true;
    }
    case zc_ack_add_item_rodex: {
        // 0b3f result.B index.W count.W itemId.L type.B identified.B damaged.B
        // cards 4*L options 5*5B weight.W favorite.B location.L refine.B grade.B
        // onRodexItemAdded: 0 ok (2594 MSI_SET_ITEMS_TO_MAIL_SUCCEED), else
        // failed. Reasons: rathena mail_attach_result 1 weight, 2 error,
        // 3 no free slot, 4 not tradeable.
        const std::uint8_t result = in.u8(2);
        if (result != 0) {
            static constexpr const char* why[]{"", "超過郵件重量上限", "無法附加", "附件已滿（最多 5 種）", "這個物品不能寄送"};
            notice("附加物品失敗：" + std::string(result < 5 ? why[result] : "無法附加"), {255, 120, 120, 255});
            return true;
        }
        MailItem item;
        item.index = in.u16(3);
        item.count = in.u16(5);
        item.item_id = in.u32(7);
        item.type = in.u8(11);
        item.identified = in.u8(12) != 0;
        item.damaged = in.u8(13) != 0;
        for (int c = 0; c < 4; ++c) item.cards[std::size_t(c)] = in.u32(14 + 4 * std::size_t(c));
        item.options = read_options(in, 30);
        item.refine = in.u8(62);
        item.grade = in.u8(63);
        draft.weight = in.u16(55);
        // WriteRodex.addItem: the same bag slot again adds to its count.
        const auto same = std::ranges::find(draft.items, item.index, &MailItem::index);
        if (same != draft.items.end()) same->count = std::uint16_t(same->count + item.count);
        else draft.items.push_back(item);
        notice(msg(2594, "已附加 " + item_text(item.item_id) + " " + std::to_string(item.count) + " 個"));
        ++draft_version;
        return true;
    }
    case zc_ack_remove_item_mail: {
        // 0a07 result.B index.W count.W weight.W (clif_mail_removeitem:
        // result 1 = removed).
        if (in.u8(2) == 0) {
            notice("取回附件失敗", {255, 120, 120, 255});
            return true;
        }
        const std::uint16_t index = in.u16(3), count = in.u16(5);
        if (const auto it = std::ranges::find(draft.items, index, &MailItem::index); it != draft.items.end()) {
            if (it->count > count) it->count = std::uint16_t(it->count - count);
            else draft.items.erase(it);
        }
        draft.weight = in.u16(7);
        ++draft_version;
        return true;
    }
    case zc_write_mail_result: {
        // 09ed result.B (rathena mail_send_result): 0 sent (2587
        // MSI_MAIL_SENT), else failed (2597 MSI_FAILED_SEND_MAIL); rodexSend
        // closes the write window either way.
        const std::uint8_t result = in.u8(2);
        static constexpr const char* why[]{"", "", "今天的寄信次數已用完", "附件有問題", "收件人名字有誤", "對方拒收"};
        if (result == 0) notice(msg(2587, "郵件已寄出"));
        else notice(msg(2597, "郵件寄送失敗") + (result < 6 && *why[result] ? std::string("：") + why[result] : ""),
                    {255, 120, 120, 255});
        sent_result = result;
        draft = {};
        ++draft_version;
        return true;
    }
    // --- refine UI (roBrowserLegacy UI/Components/Refine/Refine.js) --------
    case zc_open_refining_ui:
        // onOpenRefineUI: show the window (and the bag).
        refine_state = {};
        refine_state.open = true;
        ++refine_version;
        return true;
    case zc_refining_material_list: {
        // 0aa2 len.W index.W blessing.B { item.L chance.B zeny.L }*
        // onRefineUIUpdateMaterials: no materials = "cannot be refined" (2970).
        const std::size_t end = std::min<std::size_t>(in.u16(2), packet.size());
        std::vector<RefineMaterial> list;
        for (std::size_t at = 7; at + 9 <= end; at += 9) {
            list.push_back({in.u32(at), in.u8(at + 4), std::int32_t(in.u32(at + 5))});
        }
        if (list.empty()) {
            refine_state.cannot_refine = true;
            refine_state.index.reset();
            refine_state.materials.clear();
            refine_state.blessing = 0;
        } else {
            refine_state.cannot_refine = false;
            refine_state.index = in.u16(4);
            refine_state.materials = std::move(list);
            refine_state.blessing = in.u8(6);
        }
        ++refine_state.materials_seen;
        ++refine_lists;
        ++refine_version;
        return true;
    }
    case zc_broadcast_itemrefining_result: {
        // 0ada name.24B itemId.L refine.B status.B (status 1 = success;
        // onBroadcastRefineResult: 3271 / 3272 MSI_BROADCASTING_REFINING_*).
        const std::string who = in.str(2, 24), item = item_text(in.u32(26));
        const std::string level = "+" + std::to_string(in.u8(30)) + " " + item;
        notice(in.u8(31) ? msg(3271, "[" + who + "] 精煉成功，得到了 [" + level + "]")
                         : msg(3272, "[" + who + "] 精煉 [" + level + "] 失敗了"),
               {255, 181, 99, 255});
        return true;
    }
    case zc_ack_itemrefining:
        // 0188 result.W index.W refine.W — WindowData applies the new level
        // and prints 498 / 499 / 1537; the refine window only needs the result.
        // Result 3 (ITEMREFINING_FAILURE2: failed, nothing lost) has no line
        // there; Refine.js onShowFailure prints 499 for it.
        if (refine_state.open) {
            refine_state.result = in.u16(2);
            ++refine_version;
            if (in.u16(2) == 3) notice(msg(499, "精煉失敗！"), {255, 120, 120, 255});
        }
        return false;
    default: return false;
    }
}

void MailRefineData::open_mailbox() {
    // Rodex.toggle → openRodexBox. rathena reads <mail id>.Q at offset 2 and
    // sends the whole box at this PACKETVER; 0x0ac0 is that layout
    // (roBrowserLegacy PACKET.CZ.OPEN_ALL_RODEX).
    outbox_.push_back(Out(26, cz_open_mailbox2).b);
}

void MailRefineData::refresh_mailbox() { outbox_.push_back(Out(26, cz_refresh_mail_list2).b); }

void MailRefineData::close_mailbox() { outbox_.push_back(Out(2, cz_close_mailbox).b); }

void MailRefineData::read(const MailSummary& mail) {
    outbox_.push_back(Out(11, cz_req_read_mail).u8(2, mail.tab).u64(3, mail.id).b);
}

void MailRefineData::take_zeny(std::uint8_t tab, std::uint64_t id) {
    outbox_.push_back(Out(11, cz_req_zeny_from_mail).u64(2, id).u8(10, tab).b);
}

void MailRefineData::take_items(std::uint8_t tab, std::uint64_t id) {
    outbox_.push_back(Out(11, cz_req_item_from_mail).u64(2, id).u8(10, tab).b);
}

void MailRefineData::remove(std::uint8_t tab, std::uint64_t id) {
    outbox_.push_back(Out(11, cz_req_delete_mail).u8(2, tab).u64(3, id).b);
}

void MailRefineData::open_write(const std::string& receiver) {
    outbox_.push_back(Out(26, cz_req_open_write_mail).str(2, clean(receiver), 24).b);
}

void MailRefineData::cancel_write() {
    outbox_.push_back(Out(2, cz_req_cancel_write_mail).b);
    draft = {};
    ++draft_version;
}

void MailRefineData::add_item(std::uint16_t index, std::uint16_t count) {
    // Inventory.reqMoveItemToWriteRodex (Engine/MapEngine/Item.js).
    if (count == 0) return;
    outbox_.push_back(Out(6, cz_req_add_item_to_mail).u16(2, index).u16(4, count).b);
}

void MailRefineData::remove_item(std::uint16_t index, std::uint16_t count) {
    // WriteRodex.requestRemoveItemRodex.
    if (count == 0) return;
    outbox_.push_back(Out(6, cz_req_remove_item_mail).u16(2, index).u16(4, count).b);
}

void MailRefineData::check_name(const std::string& name) {
    // WriteRodex.validateName: CZ_CHECK_RODEX_RECEIVE (0x0b97) at
    // PACKETVER >= 20201104, the last byte set to 1 as roBrowserLegacy does
    // (rathena's PACKET_CZ_CHECKNAME2 calls it own_char and ignores it).
    draft.checked.reset();
    ++draft_version;
    outbox_.push_back(Out(27, cz_checkname2).str(2, clean(name), 24).u8(26, 1).b);
}

void MailRefineData::send_mail(const std::string& receiver, std::int64_t zeny, const std::string& title,
                               const std::string& body) {
    // 0a6e len.W receiver.24B sender.24B zeny.Q titleLength.W textLength.W
    // charId.L title.?B text.?B; lengths count the closing NUL
    // (WriteRodex.onClickSend). roBrowser cuts to 23 / 499 JS characters;
    // rathena keeps at most MAIL_TITLE_LENGTH - 1 and MAIL_BODY_LENGTH - 1
    // bytes (clif_parse_Mail_send), so this cuts by bytes.
    const std::string t = cut_utf8(clean(title), mail_title_bytes - 1) + '\0';
    const std::string b = cut_utf8(clean(body), mail_body_bytes - 1) + '\0';
    Out out(68 + t.size() + b.size(), cz_req_write_mail2);
    out.u16(2, std::uint16_t(out.b.size()));
    out.str(4, receiver, 24).str(28, self_name, 24);
    out.u64(52, std::uint64_t(std::max<std::int64_t>(zeny, 0)));
    out.u16(60, std::uint16_t(t.size())).u16(62, std::uint16_t(b.size()));
    out.u32(64, draft.checked ? draft.checked->char_id : 0);
    std::memcpy(out.b.data() + 68, t.data(), t.size());
    std::memcpy(out.b.data() + 68 + t.size(), b.data(), b.size());
    outbox_.push_back(std::move(out.b));
    // onClickSend also tells the server the writing is over right after.
    outbox_.push_back(Out(2, cz_req_cancel_write_mail).b);
}

void MailRefineData::refine_select(std::uint16_t index) {
    // Refine.onRequestItemRefine.
    outbox_.push_back(Out(4, cz_refining_select_item).u16(2, index).b);
}

void MailRefineData::refine(std::uint16_t index, std::uint32_t material, std::uint8_t blessing) {
    // onRequestRefine: CZ_REQ_REFINING index, material, blessing count.
    refine_state.result.reset();
    ++refine_version;
    outbox_.push_back(Out(9, cz_req_refining).u16(2, index).u32(4, material).u8(8, blessing).b);
}

void MailRefineData::refine_close() {
    // onRefineClose.
    outbox_.push_back(Out(2, cz_close_refining_ui).b);
    refine_state = {};
    ++refine_version;
}

void MailRefineData::refine_drop() {
    if (!refine_state.open) return;
    refine_state = {};
    ++refine_version;
}

void MailRefineData::refine_clear_item() {
    refine_state.index.reset();
    refine_state.materials.clear();
    refine_state.blessing = 0;
    refine_state.result.reset();
    refine_state.cannot_refine = false;
    ++refine_version;
}
