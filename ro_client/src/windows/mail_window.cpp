#include "windows/mail_window.hpp"
#include "ui/minimap_column.hpp"

#include "windows/social_data.hpp"
#include "windows/status_window.hpp" // job_name

#include <algorithm>

using namespace ui;

namespace {

constexpr int box_w = 360, read_w = 320, write_w = 340;
constexpr int page_size = 6; // Rodex.pageSize
const ro::Rgba red{255, 110, 110, 255}, blue{140, 190, 255, 255};

// prettifyZeny (ReadRodex.js / WriteRodex.js): 15000 -> 15,000.
std::string grouped(std::int64_t value) {
    std::string digits = std::to_string(value < 0 ? -value : value), out;
    for (std::size_t i = 0; i < digits.size(); ++i) {
        if (i && (digits.size() - i) % 3 == 0) out += ',';
        out += digits[i];
    }
    return value < 0 ? "-" + out : out;
}

// Rodex.createRodexList shortens titles and senders past 18 characters.
std::string shorten(const std::string& s, std::size_t chars) {
    std::size_t i = 0, n = 0;
    while (i < s.size() && n < chars) {
        const unsigned char c = static_cast<unsigned char>(s[i]);
        i += c < 0x80 ? 1 : c < 0xe0 ? 2 : c < 0xf0 ? 3 : 4;
        ++n;
    }
    return i < s.size() ? s.substr(0, i) + "..." : s;
}

std::uint32_t bag_count(const WindowContext& ctx, std::uint32_t item_id) {
    std::uint32_t n = 0;
    if (!ctx.inventory) return 0;
    for (const auto& [index, item] : *ctx.inventory) {
        if (item.item_id == item_id && !item.wear_state) n += item.amount;
    }
    return n;
}

void item_icon(Panel& panel, const WindowContext& ctx, std::uint32_t item_id, int x, int y) {
    auto& out = panel.canvas();
    fill(out, x, y, 26, 26, slot_bg);
    frame(out, x, y, 26, 26, slot_edge);
    if (const auto* icon = ctx.item_icon ? ctx.item_icon(item_id) : nullptr) blit(out, *icon, x + 1, y + 1);
}

// An attachment's hover box and information.
item_tooltip::Source source_of(const MailItem& item) {
    return {.item_id = item.item_id, .refine = item.refine, .amount = item.count, .grade = item.grade,
            .identified = item.identified, .cards = item.cards, .options = item.options, .type = item.type};
}

std::string item_label(const WindowContext& ctx, const MailItem& item) {
    std::string name = ctx.name(item.item_id);
    if (item.refine) name = "+" + std::to_string(item.refine) + " " + name;
    if (!item.identified) name += "（未鑑定）";
    if (item.damaged) name += "（損壞）";
    return name;
}

} // namespace

// --- TypedText -------------------------------------------------------------

void TypedText::type(const std::string& utf8) {
    for (std::size_t i = 0; i < utf8.size();) {
        const unsigned char c = static_cast<unsigned char>(utf8[i]);
        const std::size_t n = c < 0x80 ? 1 : c < 0xe0 ? 2 : c < 0xf0 ? 3 : 4;
        const std::string glyph = utf8.substr(i, n);
        i += n;
        if (digits && (glyph.size() != 1 || glyph[0] < '0' || glyph[0] > '9')) continue;
        if (value.size() + glyph.size() > max_bytes) break;
        value += glyph;
    }
}

void TypedText::backspace() {
    if (value.empty()) return;
    std::size_t n = value.size() - 1;
    while (n > 0 && (static_cast<unsigned char>(value[n]) & 0xc0) == 0x80) --n;
    value.resize(n);
}

// --- mail box ----------------------------------------------------------------

void MailBoxWindow::opened() {
    tab_ = 0, page_ = 0, search_mode_ = 1, confirm_ = 0;
    search_.value.clear();
    search_term_.clear();
    typing_ = false;
    ++state_;
}

std::vector<std::size_t> MailBoxWindow::shown(const WindowContext& ctx) const {
    std::vector<std::size_t> out;
    if (!ctx.mail) return out;
    const auto& mails = ctx.mail->mails;
    for (std::size_t i = 0; i < mails.size(); ++i) {
        const auto& m = mails[i];
        // getMailsByTabID / getMailsByTitle / getMailsBySender.
        if (tab_ < 3 ? m.tab == tab_
                     : (search_mode_ == 1 ? m.title : m.sender).find(search_term_) != std::string::npos) {
            out.push_back(i);
        }
    }
    return out;
}

void MailBoxWindow::refresh(const WindowContext& ctx) {
    if (!ctx.mail) return;
    if (list_seen_ != ctx.mail->list_version) {
        list_seen_ = ctx.mail->list_version;
        ++state_;
    }
    if (drawn_ == state_ && panel.width()) return;
    drawn_ = state_;
    const auto& mails = ctx.mail->mails;
    const auto list = shown(ctx);
    const int pages = std::max<int>(1, (int(list.size()) + page_size - 1) / page_size);
    page_ = std::clamp(page_, 0, pages - 1);
    constexpr int row_h = 40;
    const int h = title_h + 8 + 26 + 28 + 26 + page_size * row_h + 30 + (confirm_ ? 34 : 0);
    auto& out = panel.begin(ctx.text, box_w, h, "郵件", "/mail");
    int y = title_h + 6;
    // Rodex.html icon bar (msg 2849 refresh, 1026 write) and the take /
    // delete everything buttons.
    panel.button(ctx.text, pad, y, 70, 22, "重新整理", reload);
    panel.button(ctx.text, pad + 76, y, 60, 22, "寫信", write);
    panel.button(ctx.text, box_w - pad - 152, y, 74, 22, "全部領取", take_all);
    panel.button(ctx.text, box_w - pad - 74, y, 74, 22, "全部刪除", delete_all);
    y += 28;
    // Search bar: title / sender toggle (msg 3192 / 3193), box, button.
    panel.button(ctx.text, pad, y, 44, 22, "標題", search_mode, 1, true, search_mode_ == 1);
    panel.button(ctx.text, pad + 48, y, 56, 22, "寄件人", search_mode, 2, true, search_mode_ == 2);
    panel.field(ctx.text, pad + 110, y + 1, box_w - 2 * pad - 168, search_.value, typing_, search_field);
    panel.button(ctx.text, box_w - pad - 52, y, 52, 22, "搜尋", search_go);
    y += 28;
    // Tabs: Rodex.html tab_0..tab_3.
    static constexpr const char* names[]{"一般", "帳號", "退回", "搜尋結果"};
    for (int t = 0; t < 4; ++t) {
        if (t == 3 && search_term_.empty()) continue;
        panel.button(ctx.text, pad + t * 78, y, 74, 22, names[t], tab, t, true, tab_ == t);
    }
    y += 28;
    const int list_y = y;
    fill(out, pad, list_y, box_w - 2 * pad, page_size * row_h, field_bg);
    if (list.empty()) panel.label(ctx.text, pad + 8, list_y + 8, tab_ == 3 ? "沒有符合的郵件" : "沒有郵件", dim);
    for (int r = 0; r < page_size; ++r) {
        const std::size_t at = std::size_t(page_ * page_size + r);
        if (at >= list.size()) break;
        const auto& m = mails[list[at]];
        const int ry = list_y + r * row_h;
        fill(out, pad + 1, ry + 1, box_w - 2 * pad - 2, row_h - 2, slot_bg);
        // Read / unread mark (icon_status_mail_read / _received).
        fill(out, pad + 6, ry + 8, 16, 12, m.read ? slot_edge : gold);
        frame(out, pad + 6, ry + 8, 16, 12, border);
        if (m.deleted) {
            // Rodex.updateDeletedMailContent: msg 2907 MSI_RODEX_DELETED_MAIL.
            panel.label(ctx.text, pad + 30, ry + 4, MailRefineData::msg(2907, "這封郵件已刪除"), dim);
            continue;
        }
        panel.label(ctx.text, pad + 30, ry + 3, shorten(m.title, 18), m.read ? dim : white);
        panel.area(pad + 28, ry + 2, box_w - 2 * pad - 110, 18, row_read, int(list[at]));
        panel.label(ctx.text, pad + 30, ry + 21, "寄件人：" + shorten(m.sender, 18), dim, 12);
        panel.area(pad + 28, ry + 20, box_w - 2 * pad - 110, 18, row_reply, int(list[at]));
        // Attachment mark (Rodex.attachmentType 2 zeny, 4 item, 6 both)
        // and days left (expireDateTime / 86400).
        std::string mark;
        if (m.type & 2) mark += "Z";
        if (m.type & 4) mark += mark.empty() ? "物" : "+物";
        if (!mark.empty()) panel.label_right(ctx.text, box_w - pad - 8, ry + 3, mark, gold);
        panel.label_right(ctx.text, box_w - pad - 8, ry + 21, std::to_string(m.expire_s / 86400) + " 天", dim, 12);
    }
    y = list_y + page_size * row_h + 4;
    panel.button(ctx.text, pad, y, 30, 22, "<", prev_page, 0, page_ > 0);
    panel.label(ctx.text, pad + 40, y + 3, std::to_string(page_ + 1) + " / " + std::to_string(pages), dim);
    panel.button(ctx.text, pad + 100, y, 30, 22, ">", next_page, 0, page_ + 1 < pages);
    panel.label_right(ctx.text, box_w - pad, y + 3, std::to_string(mails.size()) + " 封", dim);
    y += 28;
    if (confirm_) {
        // msg 3594 MSI_RODEX_MESSAGE_RECEIVE_ALL / 3590 MSI_RODEX_MESSAGE_DELETE_ALL.
        panel.label(ctx.text, pad, y + 4,
                    confirm_ == take_all ? MailRefineData::msg(3594, "要領取所有郵件的 Zeny 和物品嗎？")
                                         : MailRefineData::msg(3590, "要刪除信箱裡所有郵件嗎？"),
                    gold);
        panel.button(ctx.text, box_w - pad - 112, y + 2, 54, 22, "確定", confirm_yes);
        panel.button(ctx.text, box_w - pad - 54, y + 2, 54, 22, "取消", confirm_no);
    }
}

void MailBoxWindow::enter(const WindowContext& ctx) {
    typing_ = false;
    on_hot({{}, search_go, 0}, ctx);
}

void MailBoxWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    auto* mail = ctx.mail;
    if (!mail) return;
    if (hot.action != search_field) typing_ = false;
    switch (hot.action) {
    case reload: mail->refresh_mailbox(); break; // onClickRefresh
    case write: mail->open_write(""); break;      // onClickWriteMail
    case take_all:
    case delete_all: confirm_ = hot.action; break;
    case confirm_yes:
        if (confirm_ == take_all) {
            // Rodex.getAll: items (type 4 / 6) and Zeny (2 / 6) of every mail.
            for (const auto& m : mail->mails) {
                if (m.deleted) continue;
                if (m.type & 4) mail->take_items(m.tab, m.id);
                if (m.type & 2) mail->take_zeny(m.tab, m.id);
            }
        } else if (confirm_ == delete_all) {
            // Rodex.deleteAll: only mails without attachments (else msg 2612).
            bool kept = false;
            for (const auto& m : mail->mails) {
                if (m.deleted) continue;
                if ((m.type & 6) == 0) mail->remove(m.tab, m.id);
                else kept = true;
            }
            if (kept) mail->notice(MailRefineData::msg(2612, "有附件的郵件要先領取才能刪除"), red);
        }
        confirm_ = 0;
        break;
    case confirm_no: confirm_ = 0; break;
    case tab:
        tab_ = hot.arg, page_ = 0; // onClickTab
        break;
    case search_field: typing_ = true; break;
    case search_mode: search_mode_ = hot.arg; break;
    case search_go:
        // onClickSearchButton: searches all mails when the text is longer
        // than 2 characters (JS length), shown in tab 3.
        if (search_.value.size() > 2) {
            search_term_ = search_.value;
            tab_ = 3, page_ = 0;
        }
        break;
    case row_read:
        if (std::size_t(hot.arg) < mail->mails.size()) mail->read(mail->mails[std::size_t(hot.arg)]);
        break;
    case row_reply:
        // onClickReplyMail: a click on the sender writes to them.
        if (std::size_t(hot.arg) < mail->mails.size()) mail->open_write(mail->mails[std::size_t(hot.arg)].sender);
        break;
    case prev_page: page_ = std::max(0, page_ - 1); break;
    case next_page: ++page_; break;
    default: break;
    }
    ++state_;
}

// --- reading -----------------------------------------------------------------

void MailReadWindow::refresh(const WindowContext& ctx) {
    if (!ctx.mail) return;
    const auto& m = ctx.mail->opened;
    if (seen_ != ctx.mail->opened_version) {
        // rodexRead: ReadRodex.append + initData for each opened mail;
        // a deleted mail closes it (rodexDelete → ReadRodex.close).
        seen_ = ctx.mail->opened_version;
        panel.place.visible = m.known;
        confirm_ = false;
        ++state_;
    }
    if (!m.known) {
        panel.place.visible = false;
        return;
    }
    if (drawn_ == state_ && panel.width()) return;
    drawn_ = state_;
    const auto body = Panel::wrap(ctx.text, m.body, read_w - 2 * pad - 12);
    const int body_lines = std::clamp<int>(int(body.size()), 3, 12);
    const int h = title_h + 8 + 44 + body_lines * 17 + 16 + 30 + 40 + 32 + (confirm_ ? 32 : 0);
    auto& out = panel.begin(ctx.text, read_w, h, "讀信", {});
    int y = title_h + 6;
    panel.label(ctx.text, pad, y, "寄件人", dim);
    panel.label(ctx.text, pad + 56, y, m.sender, white);
    y += 20;
    panel.label(ctx.text, pad, y, "標題", dim);
    panel.label(ctx.text, pad + 56, y, m.title, white);
    y += 24;
    fill(out, pad, y, read_w - 2 * pad, body_lines * 17 + 10, field_bg);
    frame(out, pad, y, read_w - 2 * pad, body_lines * 17 + 10, slot_edge);
    for (int i = 0; i < body_lines && i < int(body.size()); ++i) {
        panel.label(ctx.text, pad + 6, y + 5 + i * 17, body[std::size_t(i)], white);
    }
    y += body_lines * 17 + 16;
    // Zeny (ReadRodex .value / .get-zeny shown only when zeny > 0).
    panel.label(ctx.text, pad, y + 3, "Zeny", dim);
    panel.label(ctx.text, pad + 56, y + 3, m.zeny > 0 ? grouped(m.zeny) : "-", m.zeny > 0 ? gold : dim);
    if (m.zeny > 0) panel.button(ctx.text, read_w - pad - 90, y, 90, 22, "領取 Zeny", take_zeny);
    y += 30;
    // Items (.item-list with icon and count; .get-content when any).
    int x = pad;
    for (const auto& item : m.items) {
        item_icon(panel, ctx, item.item_id, x, y);
        panel.item(x, y, 26, 26, source_of(item));
        panel.label_right(ctx.text, x + 26, y + 14, std::to_string(item.count), white, 11);
        x += 30;
    }
    if (m.items.empty()) panel.label(ctx.text, pad, y + 6, "沒有附件物品", dim);
    else panel.button(ctx.text, read_w - pad - 90, y + 2, 90, 22, "領取物品", take_items);
    if (!m.items.empty()) {
        panel.label(ctx.text, pad, y + 28, item_label(ctx, m.items.front()) + (m.items.size() > 1 ? " 等" : ""), dim, 12);
    }
    y += 40 + 4;
    panel.button(ctx.text, pad, y, 60, 22, "刪除", remove);
    panel.button(ctx.text, pad + 66, y, 60, 22, "回覆", reply);
    // social: CZ_RODEX_RETURN (rathena packets.hpp PACKET_CZ_RODEX_RETURN).
    if (ctx.social) panel.button(ctx.text, pad + 132, y, 60, 22, "退件", give_back);
    y += 28;
    if (confirm_) {
        // onClickDelete: msg 356 MSI_DO_YOU_REALLY_WANT_DELETE.
        panel.label(ctx.text, pad, y + 4, MailRefineData::msg(356, "確定要刪除嗎？"), gold);
        panel.button(ctx.text, read_w - pad - 112, y + 2, 54, 22, "確定", confirm_yes);
        panel.button(ctx.text, read_w - pad - 54, y + 2, 54, 22, "取消", confirm_no);
    }
}

void MailReadWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    auto* mail = ctx.mail;
    if (!mail) return;
    const auto& m = mail->opened;
    switch (hot.action) {
    case take_zeny: mail->take_zeny(m.tab, m.id); break;
    case take_items: mail->take_items(m.tab, m.id); break;
    case remove:
        // rathena clif_parse_Mail_delete ignores a mail that still holds
        // Zeny or items without an answer; say so here (msg 2612
        // MSI_FAILED_DELETE_MAIL, which Rodex.deleteAll prints).
        if (m.zeny > 0 || !m.items.empty()) mail->notice(MailRefineData::msg(2612, "有附件的郵件要先領取才能刪除"), red);
        else confirm_ = true;
        break;
    case confirm_yes:
        mail->remove(m.tab, m.id);
        confirm_ = false;
        break;
    case confirm_no: confirm_ = false; break;
    case reply: mail->open_write(m.sender); break; // onClickReply
    case give_back:
        if (ctx.social) ctx.social->return_mail(m.id);
        break;
    case Panel::close:
        // onClickClose.
        mail->opened = {};
        ++mail->opened_version;
        break;
    default: break;
    }
    ++state_;
}

// --- writing -----------------------------------------------------------------

TypedText& MailWriteWindow::text_of(Field f) {
    switch (f) {
    case receiver_f: return receiver_;
    case title_f: return title_;
    case body_f: return body_;
    case zeny_f: return zeny_;
    default: return amount_;
    }
}

void MailWriteWindow::set_field(Field f, const std::string& value) {
    if (f == none_f) return;
    auto& t = text_of(f);
    t.value.clear();
    t.type(value);
    ++state_;
}

void MailWriteWindow::type(const std::string& utf8) {
    if (focus_ == none_f) return;
    text_of(focus_).type(utf8);
    ++state_;
}

void MailWriteWindow::backspace() {
    if (focus_ == none_f) return;
    text_of(focus_).backspace();
    ++state_;
}

void MailWriteWindow::enter(const WindowContext& ctx) {
    switch (focus_) {
    case body_f: body_.type("\n"); break;
    case receiver_f: on_hot({{}, check, 0}, ctx); break;
    case amount_f: on_hot({{}, amount_ok, 0}, ctx); break;
    default: focus_ = none_f; break;
    }
    ++state_;
}

bool MailWriteWindow::receiver_checked(const WindowContext& ctx) const {
    // review client#38: editing the name after the check (WriteRodex locks the
    // field instead) needs a new check, or the mail would go to the old one.
    return ctx.mail && ctx.mail->draft.checked && receiver_.value == checked_for_;
}

bool MailWriteWindow::pending_still_there(const WindowContext& ctx) const {
    if (!pending_) return false;
    const auto* now = ctx.item_at(*pending_);
    return now && now->item_id == pending_item_.item_id && now->refine == pending_item_.refine &&
           now->cards == pending_item_.cards && now->identified == pending_item_.identified &&
           now->wear_state == pending_item_.wear_state;
}

std::int64_t MailWriteWindow::fee(const WindowContext& ctx) const {
    // WriteRodex.updateTax: 2500 a item + 2 % of the Zeny.
    const std::int64_t zeny = zeny_.value.empty() ? 0 : std::stoll(zeny_.value);
    const std::int64_t items = ctx.mail ? std::int64_t(ctx.mail->draft.items.size()) : 0;
    return items * mail_refine::mail_item_fee + zeny * mail_refine::mail_zeny_fee_percent / 100;
}

void MailWriteWindow::refresh(const WindowContext& ctx) {
    if (!ctx.mail) return;
    const auto& d = ctx.mail->draft;
    if (seen_ != ctx.mail->draft_version) {
        if (d.open && !panel.place.visible) {
            // WriteRodex.initData: the receiver the server echoed, the
            // default title (msg 3575 MSI_TRANSLATE_TITLE), empty text.
            receiver_.value = d.receiver;
            title_.value = MailRefineData::msg(3575, "標題");
            body_.value.clear();
            zeny_.value.clear();
            pending_.reset();
            checked_for_.clear();
            focus_ = none_f;
        }
        panel.place.visible = d.open;
        seen_ = ctx.mail->draft_version;
        ++state_;
    }
    if (!d.open) {
        panel.place.visible = false;
        focus_ = none_f;
        return;
    }
    if (pending_ && !pending_still_there(ctx)) {
        // review refactor-review P1: the stack left the bag (or its slot holds
        // another item now): no amount box for it.
        pending_.reset();
        if (focus_ == amount_f) focus_ = none_f;
        ++state_;
    }
    if (drawn_ == state_ && panel.width()) return;
    drawn_ = state_;
    const auto body = Panel::wrap(ctx.text, body_.value + (focus_ == body_f ? "_" : ""), write_w - 2 * pad - 12);
    constexpr int body_lines = 6;
    const int h = title_h + 8 + 26 + 22 + 26 + body_lines * 17 + 14 + 26 + 22 + 40 + 22 + (pending_ ? 30 : 0) + 34;
    auto& out = panel.begin(ctx.text, write_w, h, "寫信", {});
    int y = title_h + 6;
    const int fx = pad + 56, fw = write_w - fx - pad;
    panel.label(ctx.text, pad, y + 3, "收件人", dim);
    panel.field(ctx.text, fx, y, fw - 58, receiver_.value, focus_ == receiver_f, field, receiver_f);
    panel.button(ctx.text, write_w - pad - 52, y, 52, 20, "確認", check);
    y += 24;
    // The balloon of WriteRodex.characterInfo: level, job, char id.
    if (receiver_checked(ctx)) {
        panel.label(ctx.text, fx, y, "Lv" + std::to_string(d.checked->level) + "  " + job_name(d.checked->job) +
                                         "  #" + std::to_string(d.checked->char_id),
                    good, 12);
    } else {
        panel.label(ctx.text, fx, y, "寄出前要先確認收件人", dim, 12);
    }
    y += 22;
    panel.label(ctx.text, pad, y + 3, "標題", dim);
    panel.field(ctx.text, fx, y, fw, title_.value, focus_ == title_f, field, title_f);
    y += 26;
    // The text box: several lines, Enter starts a new line.
    fill(out, pad, y, write_w - 2 * pad, body_lines * 17 + 8, field_bg);
    frame(out, pad, y, write_w - 2 * pad, body_lines * 17 + 8, focus_ == body_f ? gold : slot_edge);
    const int first = std::max(0, int(body.size()) - body_lines);
    for (int i = first; i < int(body.size()); ++i) {
        panel.label(ctx.text, pad + 6, y + 4 + (i - first) * 17, body[std::size_t(i)], white);
    }
    if (body.empty()) panel.label(ctx.text, pad + 6, y + 4, "（內容）", dim);
    panel.area(pad, y, write_w - 2 * pad, body_lines * 17 + 8, field, body_f);
    y += body_lines * 17 + 14;
    // Zeny with what the character has (.character-zeny) and the fee
    // (.tax-text, red when fee + Zeny is more than the character has).
    const std::int64_t zeny = zeny_.value.empty() ? 0 : std::stoll(zeny_.value);
    const std::int64_t tax = fee(ctx);
    const bool short_of = tax + zeny > ctx.mail->zeny;
    panel.label(ctx.text, pad, y + 3, "Zeny", dim);
    panel.field(ctx.text, fx, y, 110, zeny_.value, focus_ == zeny_f, field, zeny_f);
    panel.label(ctx.text, fx + 118, y + 3, "持有 " + grouped(ctx.mail->zeny), dim, 12);
    y += 26;
    panel.label(ctx.text, pad, y, "手續費", dim);
    panel.label(ctx.text, fx, y, grouped(tax), short_of ? red : white);
    panel.label_right(ctx.text, write_w - pad, y, "重量 " + std::to_string(d.weight) + " / " +
                                                        std::to_string(mail_refine::mail_weight_limit),
                      dim, 12);
    y += 22;
    // Attached items: 5 slots; a click takes that item back
    // (WriteRodex.requestRemoveItemRodex with its whole count).
    for (int s = 0; s < int(mail_refine::mail_max_items); ++s) {
        const int x = pad + s * 32;
        if (s < int(d.items.size())) {
            const auto& item = d.items[std::size_t(s)];
            item_icon(panel, ctx, item.item_id, x, y);
            panel.label_right(ctx.text, x + 26, y + 14, std::to_string(item.count), white, 11);
            panel.area(x, y, 26, 26, remove_item, s);
            panel.item(x, y, 26, 26, source_of(item));
        } else {
            fill(out, x, y, 26, 26, field_bg);
            frame(out, x, y, 26, 26, slot_edge);
        }
    }
    panel.label(ctx.text, pad + 5 * 32 + 4, y + 6, d.items.empty() ? "在背包雙擊物品來附加" : "點附件可取回", dim, 12);
    y += 30;
    if (!d.items.empty()) panel.label(ctx.text, pad, y - 2, item_label(ctx, d.items.back()) + " ×" +
                                                                std::to_string(d.items.back().count),
                                      dim, 12);
    y += 18;
    if (pending_) {
        // InputBox for a stack: how many to attach.
        const auto* item = ctx.item_at(*pending_);
        panel.label(ctx.text, pad, y + 3, "附加 " + (item ? ctx.name(item->item_id) : std::string("?")), dim, 12);
        panel.field(ctx.text, write_w - pad - 170, y, 54, amount_.value, focus_ == amount_f, field, amount_f);
        panel.button(ctx.text, write_w - pad - 110, y, 52, 20, "附加", amount_ok);
        panel.button(ctx.text, write_w - pad - 52, y, 52, 20, "取消", amount_cancel);
        y += 30;
    }
    panel.button(ctx.text, write_w - pad - 132, y + 4, 64, 24, "寄出", send);
    panel.button(ctx.text, write_w - pad - 64, y + 4, 64, 24, "取消", cancel);
}

void MailWriteWindow::attach(const ro::protocol::InventoryItem& item, const WindowContext& ctx) {
    if (!ctx.mail || !ctx.mail->draft.open) return;
    if (item.amount > 1) {
        pending_ = item.index;
        pending_max_ = item.amount;
        pending_item_ = item;
        amount_.value = std::to_string(item.amount);
        focus_ = amount_f;
    } else {
        ctx.mail->add_item(item.index, 1);
    }
    ++state_;
}

void MailWriteWindow::submit(const WindowContext& ctx) {
    // WriteRodex.onClickSend.
    auto* mail = ctx.mail;
    const auto& d = mail->draft;
    if (!receiver_checked(ctx)) {
        // msg 2611 (WriteRodex sends nothing without a checked receiver).
        mail->notice(MailRefineData::msg(2611, "請先按「確認」檢查收件人"), red);
        return;
    }
    const std::int64_t zeny = zeny_.value.empty() ? 0 : std::stoll(zeny_.value);
    if (fee(ctx) + zeny > mail->zeny) {
        // msg 2643 MSI_FAILED_SEND_MAIL_ITEMS.
        mail->notice(MailRefineData::msg(2643, "Zeny 不夠付寄送金額和手續費"), red);
        return;
    }
    if (title_.value.empty()) {
        // rathena mail_send returns without an answer for an empty title.
        mail->notice("標題不能是空的", red);
        return;
    }
    mail->send_mail(d.checked->name.empty() ? receiver_.value : d.checked->name, zeny, title_.value, body_.value);
    focus_ = none_f;
}

void MailWriteWindow::close(const WindowContext& ctx) {
    // onClickClose: cancel on the server and forget the draft.
    if (ctx.mail && ctx.mail->draft.open) ctx.mail->cancel_write();
    panel.place.visible = false;
    focus_ = none_f;
    pending_.reset();
}

void MailWriteWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    auto* mail = ctx.mail;
    if (!mail) return;
    if (hot.action != field) focus_ = none_f;
    switch (hot.action) {
    case field:
        focus_ = Field(hot.arg);
        break;
    case check:
        // onClickValidateName.
        if (!receiver_.value.empty()) {
            mail->check_name(receiver_.value);
            checked_for_ = receiver_.value;
        }
        break;
    case send: submit(ctx); break;
    case cancel:
    case Panel::close: close(ctx); break;
    case remove_item:
        if (std::size_t(hot.arg) < mail->draft.items.size()) {
            const auto& item = mail->draft.items[std::size_t(hot.arg)];
            mail->remove_item(item.index, item.count);
        }
        break;
    case amount_ok:
        if (pending_) {
            const int n = amount_.value.empty() ? 0 : std::stoi(amount_.value);
            // review refactor-review P1: only the stack the box was opened for.
            if (n > 0 && pending_still_there(ctx)) {
                mail->add_item(*pending_, std::uint16_t(std::min<int>(n, pending_max_)));
            }
            pending_.reset();
        }
        break;
    case amount_cancel: pending_.reset(); break;
    default: break;
    }
    ++state_;
}

// --- icon --------------------------------------------------------------------

void MailIcon::refresh(const WindowContext& ctx, int screen_w) {
    const bool show = ctx.mail && ctx.mail->unread;
    if (!show) {
        panel.place.visible = false;
        drawn_ = false;
        return;
    }
    // gps: left of the minimap's button column (minimap_column.hpp), 6 px apart.
    if (!panel.place.visible) panel.place.x = float(std::max(0, minimap_column::left(screen_w) - 6 - 92)), panel.place.y = 8;
    panel.place.visible = true;
    if (drawn_ && panel.width()) return;
    drawn_ = true;
    constexpr int w = 92, h = 30;
    auto& img = panel.begin(ctx.text, w, h, {}, {});
    fill(img, 0, 0, w, h, title_bar);
    frame(img, 0, 0, w, h, gold);
    fill(img, 8, 9, 18, 12, gold);
    frame(img, 8, 9, 18, 12, border);
    panel.label(ctx.text, 32, 7, "新郵件", white);
    panel.area(0, 0, w, h, open);
}
