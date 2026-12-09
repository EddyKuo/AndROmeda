#pragma once

#include "windows/navigation.hpp"
#include "windows/quest_window.hpp"
#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"
#include "windows/world_info_db.hpp"

#include <cstdint>
#include <optional>
#include <string>
#include <vector>

// The smaller world-info windows. Each follows the roBrowserLegacy
// component named in its comment; the look is this project's own.

// Bank (Ctrl+B), after src/UI/Components/Bank/Bank.js and
// Engine/MapEngine/Bank.js: the balance (ZC_BANKING_CHECK), Zeny in hand, an
// amount box and deposit / withdraw (CZ_REQ_BANKING_DEPOSIT / _WITHDRAW).
// Closing sends CZ_REQ_CLOSE_BANKING.
class BankWindow {
public:
    enum Action { amount_field = 1, deposit, withdraw };
    ui::Panel panel;
    BankWindow() { panel.place = {false, 380, 220}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    [[nodiscard]] bool typing() const { return typing_; }
    void type(const std::string& utf8);
    void backspace();
    void stop_typing() { typing_ = false, ++state_; }

private:
    std::string amount_, error_;
    bool typing_ = false;
    unsigned drawn_ = ~0u, state_ = 0;
};

// Attendance check, after src/UI/Components/CheckAttendance/CheckAttendance.js:
// the event period and the 20 daily rewards of System/CheckAttendance.lub;
// the counter from ZC_UI_OPEN type 7 (days * 10 + claimed today); today's
// slot claims with CZ_REQ_CHECK_ATTENDANCE. Opened with CZ_OPEN_UI 5
// (/attendance; roBrowserLegacy opens it from the BasicInfo menu).
class AttendanceWindow {
public:
    enum Action { claim = 1 };
    ui::Panel panel;
    AttendanceWindow() { panel.place = {false, 200, 140}; }
    void refresh(const WindowContext& ctx, const WorldInfoDb& db);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);

private:
    unsigned drawn_ = ~0u, state_ = 0;
};

// Clan (Ctrl+G), after src/UI/Components/Clan/Clan.js and
// Engine/MapEngine/Clan.js: name, master, territory, members online,
// allies and antagonists (ZC_CLANINFO, ZC_NOTIFY_CLAN_CONNECTINFO).
class ClanWindow {
public:
    ui::Panel panel;
    ClanWindow() { panel.place = {false, 420, 160}; }
    void refresh(const WindowContext& ctx);

private:
    unsigned drawn_ = ~0u;
};

// Reputation (/reputation), after src/UI/Components/Reputation/Reputation.js:
// the groups of reputegroupdata.bson, each reputation of
// reputeinfodata.bson with its points (ZC_REPUTE_INFO) on a bar from the
// negative to the positive maximum, hidden by its Invisible rule
// (isReputeVisible). ZC_REPUTE_OPEN opens it on a group.
class ReputationWindow {
public:
    enum Action { group = 1 };
    ui::Panel panel;
    ReputationWindow() { panel.place = {false, 300, 140}; }
    void refresh(const WindowContext& ctx, const WorldInfoDb& db);
    void on_hot(const ui::Hot& hot);
    void select(int group_order) { group_ = group_order, ++state_; }

private:
    int group_ = 0; // 0: all
    unsigned drawn_ = ~0u, state_ = 0;
};

// Sense / Monster Information, after src/UI/Components/Sense/Sense.js:
// ZC_MONSTER_INFO's level, HP, race, size, element, DEF / MDEF and the
// damage taken from each element.
class SenseWindow {
public:
    ui::Panel panel;
    SenseWindow() { panel.place = {false, 260, 200}; }
    void refresh(const WindowContext& ctx);

private:
    unsigned drawn_ = ~0u;
};

// Gold PC cafe timer, after src/UI/Components/PCGoldTimer/PCGoldTimer.js
// (ZC_GOLDPCCAFE_POINT: active, mode, points, played minutes).
class GoldPcWindow {
public:
    ui::Panel panel;
    GoldPcWindow() { panel.place = {false, 8, 220}; }
    void refresh(const WindowContext& ctx);

private:
    unsigned drawn_ = ~0u;
};

// Macro detector windows, after src/UI/Components/Captcha/*.js and
// Engine/MapEngine/Captcha.js: the answer box for a captcha sent by a GM
// (CaptchaAnswer), the preview of a registered captcha (CaptchaPreview) and
// the player picker for /macro_detector (CaptchaSelector).
class CaptchaAnswerWindow {
public:
    enum Action { field = 1, send };
    ui::Panel panel;
    CaptchaAnswerWindow() { panel.place = {false, 340, 200}; }
    void refresh(const WindowContext& ctx, double now_ms);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    [[nodiscard]] bool typing() const { return typing_; }
    void type(const std::string& utf8);
    void backspace();
    void submit(const WindowContext& ctx);
    void stop_typing() { typing_ = false, ++state_; }
    void set_image(ro::TextureImage image) { image_ = std::move(image), answer_.clear(), typing_ = true, ++state_; }

private:
    ro::TextureImage image_;
    std::string answer_;
    bool typing_ = false;
    unsigned drawn_ = ~0u, state_ = 0;
    int drawn_second_ = -1;
};

class CaptchaPreviewWindow {
public:
    ui::Panel panel;
    CaptchaPreviewWindow() { panel.place = {false, 360, 220}; }
    void set_image(ro::TextureImage image) { image_ = std::move(image), drawn_ = ~0u; }
    void refresh(const WindowContext& ctx);

private:
    ro::TextureImage image_;
    unsigned drawn_ = ~0u;
};

class CaptchaSelectorWindow {
public:
    enum Action { range_down = 1, range_up, request, pick, apply };
    ui::Panel panel;
    CaptchaSelectorWindow() { panel.place = {false, 230, 295}; }
    void refresh(const WindowContext& ctx, const std::function<std::string(std::uint32_t)>& name_of);
    // hero: the hero's cell, for the range request.
    void on_hot(const ui::Hot& hot, const WindowContext& ctx, int hero_x, int hero_y);

private:
    int range_ = 1; // CaptchaSelector.js: 1..9
    std::vector<std::uint32_t> chosen_;
    unsigned drawn_ = ~0u, state_ = 0;
};

// Quest helper, after src/UI/Components/Quest/QuestHelperCommon.js: the
// selected quest's title, summary and description with its <NAVI> links
// (processNAVITags) as buttons that start navigation (Navigation.setNaviInfo).
class QuestHelperWindow {
public:
    enum Action { navi = 1 };
    ui::Panel panel;
    QuestHelperWindow() { panel.place = {false, 730, 200}; }
    using Link = NaviLink;
    void refresh(const WindowContext& ctx, const QuestDb& db, std::uint32_t quest, const WorldInfoDb& world);
    // A link button returns where to navigate.
    std::optional<Link> on_hot(const ui::Hot& hot) const;

private:
    std::vector<Link> links_;
    std::uint32_t drawn_quest_ = ~0u;
    unsigned drawn_ = ~0u;
};

// "<NAVI>[name]<INFO>map,x,y,0,000,flag</INFO></NAVI>" tags (NpcBox.js /
// QuestHelperCommon.js processNAVITags): the text with each tag replaced by
// its name, and the links found.
std::string strip_navi(const std::string& text, std::vector<QuestHelperWindow::Link>* links = nullptr);
// The same, keeping ^RRGGBB colour codes (for the NPC window).
std::string strip_navi_tags(const std::string& text, std::vector<NaviLink>* links = nullptr);
