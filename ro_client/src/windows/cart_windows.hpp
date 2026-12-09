#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <cstdint>
#include <string>

// Cart change (MC_CHANGECART), after roBrowserLegacy
// src/UI/Components/ChangeCart/ChangeCart.js: shown by the client when the
// hero uses skill 154 with a cart (Engine/MapEngine/Skill.js onUseSkill);
// carts 1..9 by base level (updateList: 1 always, 2 above 40, 3 above 65,
// 4 above 80, 5 above 90, 6 above 100, 7 above 110, 8 above 120, 9 above
// 130, the same as rathena clif_parse_ChangeCart); a click sends
// CZ_REQ_CHANGECART. roBrowser draws each cart sprite; this client lists them.
class ChangeCartWindow {
public:
    enum Action { cart = 1 };
    ui::Panel panel;
    ChangeCartWindow() { panel.place = {false, 300, 160}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    // Opens unless a chat room is open (onChangeCartSkill).
    void open(const WindowContext& ctx);

private:
    std::uint64_t drawn_ = ~0ull;
    unsigned asked_ = 0;
};

// Cart decoration (MC_CARTDECORATE; rathena sends ZC_SELECTCART after the
// skill), after src/UI/Components/CartDecoration/CartDecoration.js: the
// offered cart types (10, 11, 12), a click sends CZ_SELECTCART.
class CartDecorationWindow {
public:
    enum Action { pick = 1 };
    ui::Panel panel;
    CartDecorationWindow() { panel.place = {false, 320, 180}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);

private:
    unsigned seen_ = ~0u;
};

// Vending report (ZC_DELETEITEM_FROM_MCSTORE2 rows), after
// src/UI/Components/VendingReport/VendingReport.js: what sold, to whom, for
// how much and when; shown when the own shop closes, cleared on close.
class VendingReportWindow {
public:
    ui::Panel panel;
    VendingReportWindow() { panel.place = {false, 340, 140}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    void toggle() { panel.place.visible = !panel.place.visible, drawn_ = ~0u; }

private:
    unsigned drawn_ = ~0u;
    bool was_vending_ = false;
};

// The guild create / disband dialog (roBrowserLegacy
// src/UI/Components/GuildCompanion/GuildCompanion.js, the client's
// UICreateGuildWnd): an intro pane with "create guild", then a name box
// (create: CZ_REQ_MAKE_GUILD; disband: the guild name, checked here first
// because rathena sends no answer for a wrong one, then
// CZ_REQ_DISORGANIZE_GUILD). Opened with /guildcreate and /guildbreak (this
// client's own commands; roBrowser opens it from the guild window).
class GuildCompanionWindow {
public:
    enum Action { to_namebox = 1, name_field, ok, cancel };
    enum class Mode { companion, create, disband };
    ui::Panel panel;
    GuildCompanionWindow() { panel.place = {false, 330, 200}; }
    void open(Mode mode);
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    [[nodiscard]] bool typing() const { return typing_; }
    void stop_typing() { typing_ = false, ++state_; }
    void type(const std::string& utf8);
    void backspace();
    void enter(const WindowContext& ctx) { on_hot({{}, ok, 0}, ctx); }

private:
    Mode mode_ = Mode::companion;
    std::string name_, message_;
    bool typing_ = false;
    unsigned state_ = 0, drawn_ = ~0u;
};
