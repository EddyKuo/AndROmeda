#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <cstdint>
#include <optional>
#include <string>

// RODEX mail windows, after roBrowserLegacy src/UI/Components/Rodex
// (Rodex.js mail box, ReadRodex.js, WriteRodex.js, RodexIcon.js) and
// src/Engine/MapEngine/Rodex.js. Data and packets: mail_refine_data.hpp.
// The look is this project's own (ui_panel.hpp), not the official images.

// A one-line text box that takes typed UTF-8 up to max_bytes.
struct TypedText {
    std::string value;
    std::size_t max_bytes = 24;
    bool digits = false; // only 0-9 (Zeny, amounts)
    void type(const std::string& utf8);
    void backspace();
};

// The mail box (Rodex.js): three tabs (normal, account, returned) and a
// search result tab, 6 mails a page, refresh, write, take all, delete all.
class MailBoxWindow {
public:
    enum Action { reload = 1, write, take_all, delete_all, tab, search_field, search_mode, search_go, row_read,
                  row_reply, prev_page, next_page, confirm_yes, confirm_no };
    ui::Panel panel;
    MailBoxWindow() { panel.place = {false, 350, 150}; }

    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    // Rodex.onAppend: back to the first tab and page, empty search.
    void opened();

    [[nodiscard]] bool typing() const { return typing_; }
    void type(const std::string& utf8) { search_.type(utf8), ++state_; }
    void backspace() { search_.backspace(), ++state_; }
    void enter(const WindowContext& ctx);
    void stop_typing() { typing_ = false, ++state_; }

private:
    std::vector<std::size_t> shown(const WindowContext& ctx) const; // indexes into data->mails
    int tab_ = 0;         // 0..2 open types, 3 search result
    int page_ = 0;
    int search_mode_ = 1; // Rodex.searchType: 1 title, 2 sender
    std::string search_term_;
    TypedText search_{{}, 24};
    bool typing_ = false;
    int confirm_ = 0; // take_all / delete_all waiting for yes
    unsigned drawn_ = ~0u, state_ = 0, list_seen_ = ~0u;
};

// One opened mail (ReadRodex.js): sender, title, text, Zeny and items with
// take buttons, delete (after msg 356) and reply.
class MailReadWindow {
public:
    enum Action { take_zeny = 1, take_items, remove, reply, confirm_yes, confirm_no, give_back };
    ui::Panel panel;
    MailReadWindow() { panel.place = {false, 720, 150}; }

    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);

private:
    bool confirm_ = false;
    unsigned drawn_ = ~0u, state_ = 0, seen_ = ~0u;
};

// Writing a mail (WriteRodex.js): receiver with a check button, title,
// text, Zeny with the fee, up to 5 attached items (double-click them in the
// bag; click one here to take it back), send.
class MailWriteWindow {
public:
    enum Action { field = 1, check, send, cancel, remove_item, amount_ok, amount_cancel };
    enum Field { receiver_f, title_f, body_f, zeny_f, amount_f, none_f };
    ui::Panel panel;
    MailWriteWindow() { panel.place = {false, 720, 130}; }

    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    // A double-click on a bag item while writing (WriteRodex onDrop): one
    // item goes on at once, a stack asks how many first (InputBox).
    void attach(const ro::protocol::InventoryItem& item, const WindowContext& ctx);
    void close(const WindowContext& ctx);

    [[nodiscard]] bool typing() const { return focus_ != none_f; }
    void type(const std::string& utf8);
    void backspace();
    void enter(const WindowContext& ctx);
    void stop_typing() { focus_ = none_f, ++state_; }

    // For --ui-test: put text into a field.
    void set_field(Field f, const std::string& value);

private:
    TypedText& text_of(Field f);
    [[nodiscard]] std::int64_t fee(const WindowContext& ctx) const;
    void submit(const WindowContext& ctx);
    // review client#38: the check counts only for the name it was made for.
    [[nodiscard]] bool receiver_checked(const WindowContext& ctx) const;
    // review refactor-review P1: the stack waiting for an amount is still the
    // one double-clicked (its index may hold another item by then).
    [[nodiscard]] bool pending_still_there(const WindowContext& ctx) const;
    TypedText receiver_{{}, 23}, title_{{}, 39}, body_{{}, 499}, zeny_{{}, 10, true}, amount_{{}, 5, true};
    Field focus_ = none_f;
    std::optional<std::uint16_t> pending_; // bag index waiting for an amount
    std::uint16_t pending_max_ = 0;
    ro::protocol::InventoryItem pending_item_; // what was at pending_ then
    std::string checked_for_;                  // receiver_ when "check" was pressed
    unsigned drawn_ = ~0u, state_ = 0, seen_ = ~0u;
};

// RodexIcon.js: a small button while the server says there is unread mail
// (ZC_NOTIFY_UNREADMAIL); a click opens the mail box.
class MailIcon {
public:
    enum Action { open = 1 };
    ui::Panel panel;
    MailIcon() { panel.place = {false, 0, 0}; }
    void refresh(const WindowContext& ctx, int screen_w);

private:
    bool drawn_ = false;
};
