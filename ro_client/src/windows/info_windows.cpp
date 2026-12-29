#include "windows/info_windows.hpp"

#include "windows/item_tooltip.hpp" // strip_links
#include "windows/world_info_data.hpp"
#include "windows/world_info_ui.hpp"

#include <algorithm>
#include <cmath>
#include <ctime>
#include <regex>

using namespace ui;

namespace {

void pop_utf8(std::string& s) {
    if (s.empty()) return;
    std::size_t cut = s.size() - 1;
    while (cut > 0 && (static_cast<unsigned char>(s[cut]) & 0xc0) == 0x80) --cut;
    s.resize(cut);
}

// "^RRGGBB" colour codes (quest_window.cpp strips them the same way).
std::string strip_colours(const std::string& text) {
    static const std::regex colour("\\^[0-9A-Fa-f]{6}");
    return std::regex_replace(text, colour, "");
}

} // namespace

std::string strip_navi(const std::string& text, std::vector<QuestHelperWindow::Link>* links) {
    // The links are read first; then every tag goes (<TIPBOX>, and the unpaired </ITEM> of twRO's quest 8772).
    return strip_colours(item_tooltip::strip_links(strip_navi_tags(text, links)));
}

std::string strip_navi_tags(const std::string& text, std::vector<NaviLink>* links) {
    // NpcBox.js processNAVITags / processItemTags.
    static const std::regex navi("<NAVI>([^<]*)<INFO>([^<]*)</INFO></NAVI>");
    static const std::regex item("<(ITEMLINK|ITEM)>([\\s\\S]*?)<INFO>[\\s\\S]*?</INFO></\\1>");
    std::string out;
    auto begin = std::sregex_iterator(text.begin(), text.end(), navi);
    std::size_t last = 0;
    for (auto it = begin; it != std::sregex_iterator(); ++it) {
        const auto& m = *it;
        out += text.substr(last, std::size_t(m.position(0)) - last);
        std::string name = m[1].str();
        out += name;
        last = std::size_t(m.position(0) + m.length(0));
        if (!links) continue;
        // INFO: map,x,y,0,000,flag (rathena npc/re/other/Global_Functions.txt F_Navi).
        std::vector<std::string> parts;
        std::string part;
        for (const char c : m[2].str() + ",") {
            if (c == ',') parts.push_back(std::exchange(part, {}));
            else part += c;
        }
        if (parts.size() < 3) continue;
        name.erase(std::remove(name.begin(), name.end(), '['), name.end());
        name.erase(std::remove(name.begin(), name.end(), ']'), name.end());
        int x = 0, y = 0;
        try {
            x = std::stoi(parts[1]), y = std::stoi(parts[2]);
        } catch (...) {
        }
        links->push_back({name, parts[0], x, y});
    }
    out += text.substr(last);
    return std::regex_replace(out, item, "$2");
}

// --- Bank ---------------------------------------------------------------------

void BankWindow::type(const std::string& utf8) {
    amount_ = wi::digits(amount_ + utf8);
    if (amount_.size() > 10) amount_.resize(10);
    ++state_;
}
void BankWindow::backspace() {
    pop_utf8(amount_);
    ++state_;
}

void BankWindow::on_hot(const ui::Hot& hot, const WindowContext& ctx) {
    if (hot.action == amount_field) {
        typing_ = true;
        ++state_;
        return;
    }
    // review client#38: only the two buttons move money (no other action
    // falls through to a withdrawal).
    if (!ctx.world || (hot.action != deposit && hot.action != withdraw)) return;
    auto& w = *ctx.world;
    // Bank.js onRequestDeposit / onRequestWithdraw checks before sending.
    const long long amount = amount_.empty() ? -1 : std::stoll(amount_);
    error_.clear();
    if (amount < 0) error_ = "請輸入金額"; // msg 2781
    else if (amount < 1) error_ = "金額至少 1 Zeny"; // msg 2784
    else if (amount > 2147483647LL) error_ = "超過可輸入的上限"; // msg 2783
    else if (hot.action == deposit && amount > w.zeny) error_ = "身上的 Zeny 不足"; // msg 2785
    else if (hot.action == withdraw && amount > w.bank_money) error_ = "銀行存款不足"; // msg 2786
    if (error_.empty()) {
        if (hot.action == deposit) w.bank_deposit(std::int32_t(amount));
        else if (hot.action == withdraw) w.bank_withdraw(std::int32_t(amount));
        amount_.clear(); // Bank.js clearInput
        typing_ = false;
    }
    ++state_;
}

void BankWindow::refresh(const WindowContext& ctx) {
    const unsigned version = ctx.world ? ctx.world->bank_version * 7919u + unsigned(ctx.world->zeny) : 0;
    const unsigned stamp = version * 1000003u + state_;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    constexpr int w = 300;
    panel.begin(ctx.text, w, 172, "銀行", "Ctrl+B");
    int y = title_h + 8;
    if (!ctx.world) {
        panel.label(ctx.text, pad, y, "離線", dim);
        return;
    }
    const auto& d = *ctx.world;
    panel.label(ctx.text, pad, y, "銀行存款", dim);
    panel.label_right(ctx.text, w - pad, y, wi::grouped(d.bank_money) + " z", gold);
    y += 22;
    panel.label(ctx.text, pad, y, "身上的 Zeny", dim);
    panel.label_right(ctx.text, w - pad, y, wi::grouped(d.zeny) + " z", white);
    y += 26;
    panel.field(ctx.text, pad, y, w - 2 * pad, amount_, typing_, amount_field);
    y += 28;
    const int bw = (w - 2 * pad - 8) / 2;
    panel.button(ctx.text, pad, y, bw, 24, "存款", deposit);
    panel.button(ctx.text, pad + bw + 8, y, bw, 24, "提款", withdraw);
    y += 30;
    const std::string error = !error_.empty() ? error_ : d.bank_error;
    if (!error.empty()) panel.label(ctx.text, pad, y, error, warn, 12);
}

// --- Attendance ---------------------------------------------------------------

void AttendanceWindow::on_hot(const ui::Hot& hot, const WindowContext& ctx) {
    if (hot.action != claim || !ctx.world || !ctx.world->attendance) return;
    // CheckAttendance.js onClickAttendance: marks today's slot at once and
    // keeps it through a rebuild until the server's next data.
    const int counter = *ctx.world->attendance;
    ctx.world->attendance = (counter / 10 + 1) * 10 + 1;
    ctx.world->claim_attendance();
    ++ctx.world->attendance_version;
    ++state_;
}

void AttendanceWindow::refresh(const WindowContext& ctx, const WorldInfoDb& db) {
    const unsigned version = ctx.world ? ctx.world->attendance_version : 0;
    const unsigned stamp = version * 1000003u + state_;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    constexpr int cols = 5, cell_w = 116, cell_h = 64;
    constexpr int w = cols * cell_w + 2 * pad;
    auto& out = panel.begin(ctx.text, w, title_h + 64 + 4 * cell_h + pad, "出席簽到", "/attendance");
    int y = title_h + 8;
    const auto md = [](int yyyymmdd) {
        return std::to_string(yyyymmdd / 100 % 100) + "/" + std::to_string(yyyymmdd % 100);
    };
    // CheckAttendance.updateUI: "Event Period: From MM/DD ~ Until MM/DD 24:00".
    if (db.attendance_start) {
        panel.label(ctx.text, pad, y, "活動期間 " + md(db.attendance_start) + " ～ " + md(db.attendance_end) + " 24:00", white);
    }
    const auto counter = ctx.world ? ctx.world->attendance : std::nullopt;
    const int claimed_today = counter ? *counter % 10 : 0, days = counter ? *counter / 10 : 0;
    y += 20;
    if (!counter) {
        panel.label(ctx.text, pad, y, "目前沒有出席活動（伺服器沒有開啟中的期間）", warn, 12);
    } else {
        panel.label(ctx.text, pad, y,
                    days >= 20 || claimed_today ? std::to_string(days) + " 天出席成功"
                                                : "點今天的格子領取第 " + std::to_string(days + 1) + " 天的獎勵",
                    gold, 12);
    }
    y += 30;
    for (int i = 0; i < 20; ++i) {
        const int day = i + 1;
        const int x = pad + (i % cols) * cell_w, cy = y + (i / cols) * cell_h;
        const auto reward = std::ranges::find_if(db.attendance, [&](const auto& r) { return r.day == day; });
        const bool done = day <= days;
        const bool today = counter && !claimed_today && day == days + 1;
        fill(out, x + 2, cy + 2, cell_w - 4, cell_h - 4, today ? row_on : slot_bg);
        frame(out, x + 2, cy + 2, cell_w - 4, cell_h - 4, today ? gold : slot_edge);
        panel.label(ctx.text, x + 8, cy + 6, "第 " + std::to_string(day) + " 天", today ? gold : dim, 12);
        if (reward != db.attendance.end()) {
            const auto lines = Panel::wrap(ctx.text, ctx.name(reward->item), cell_w - 16, 12);
            if (!lines.empty()) panel.label(ctx.text, x + 8, cy + 24, lines.front(), white, 12);
            panel.label_right(ctx.text, x + cell_w - 8, cy + 6, "×" + std::to_string(reward->amount), dim, 12);
        }
        if (done) panel.label(ctx.text, x + 8, cy + 42, "已簽到", good, 12);
        if (today) panel.button(ctx.text, x + cell_w - 62, cy + cell_h - 26, 54, 20, "領取", claim, day);
    }
}

// --- Clan -----------------------------------------------------------------------

void ClanWindow::refresh(const WindowContext& ctx) {
    const unsigned stamp = ctx.world ? ctx.world->clan_version + 1 : 0;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    constexpr int w = 300;
    const ClanInfo* clan = ctx.world && ctx.world->clan.known ? &ctx.world->clan : nullptr;
    const int lines = clan ? int(std::max(clan->allies.size(), clan->antagonists.size())) : 0;
    panel.begin(ctx.text, w, clan ? 150 + std::max(1, lines) * 18 : 70, "代理公會", "Ctrl+G");
    int y = title_h + 8;
    if (!clan) {
        panel.label(ctx.text, pad, y, ctx.world ? "沒有加入代理公會" : "離線", dim);
        return;
    }
    const auto row = [&](const std::string& key, const std::string& value) {
        panel.label(ctx.text, pad, y, key, dim);
        panel.label(ctx.text, pad + 70, y, value, white);
        y += 20;
    };
    row("名稱", clan->name);
    row("族長", clan->master);
    row("領地", ctx.world->map_title ? ctx.world->map_title(clan->map) : clan->map);
    row("成員", std::to_string(clan->online) + " / " + std::to_string(clan->total));
    y += 6;
    panel.label(ctx.text, pad, y, "同盟", good);
    panel.label(ctx.text, pad + 140, y, "敵對", warn);
    y += 20;
    for (int i = 0; i < std::max(1, lines); ++i) {
        if (i < int(clan->allies.size())) panel.label(ctx.text, pad, y, clan->allies[std::size_t(i)], white, 12);
        if (i < int(clan->antagonists.size())) panel.label(ctx.text, pad + 140, y, clan->antagonists[std::size_t(i)], white, 12);
        if (lines == 0) panel.label(ctx.text, pad, y, "（無）", dim, 12);
        y += 18;
    }
}

// --- Reputation -------------------------------------------------------------------

void ReputationWindow::on_hot(const ui::Hot& hot) {
    if (hot.action == group) group_ = hot.arg;
    ++state_;
}

void ReputationWindow::refresh(const WindowContext& ctx, const WorldInfoDb& db) {
    const unsigned version = ctx.world ? ctx.world->reputation_version : 0;
    const unsigned stamp = version * 1000003u + state_;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    // The reputations to show: a group's list, or every one (group 0).
    std::vector<int> ids;
    if (group_ == 0) {
        for (const auto& [id, info] : db.repute_info) ids.push_back(id);
    } else {
        for (const auto& g : db.repute_groups) {
            if (g.order == group_) ids = g.repute_ids;
        }
    }
    const auto points = [&](int id) -> std::int64_t {
        if (!ctx.world) return 0;
        const auto found = ctx.world->reputation.find(std::uint64_t(id));
        return found == ctx.world->reputation.end() ? 0 : found->second;
    };
    std::erase_if(ids, [&](int id) {
        const auto info = db.repute_info.find(id);
        if (info == db.repute_info.end()) return true;
        // Reputation.js isReputeVisible.
        if (info->second.visibility == "VISIBLE_FALSE") return true;
        if (info->second.visibility == "VISIBLE_EXIST") return points(id) == 0;
        return false;
    });
    constexpr int w = 460;
    const int group_rows = (int(db.repute_groups.size()) + 1 + 3) / 4;
    const int top = title_h + 8 + group_rows * 26 + 4;
    auto& out = panel.begin(ctx.text, w, top + std::max(1, int(ids.size())) * 40 + pad, "聲望", "/reputation");
    for (int i = 0; i <= int(db.repute_groups.size()); ++i) {
        const int order = i == 0 ? 0 : db.repute_groups[std::size_t(i - 1)].order;
        const std::string name = i == 0 ? "全部" : db.repute_groups[std::size_t(i - 1)].name;
        panel.button(ctx.text, pad + (i % 4) * 110, title_h + 8 + (i / 4) * 26, 106, 22, name, group, order, true,
                     order == group_);
    }
    int y = top;
    if (ids.empty()) panel.label(ctx.text, pad, y + 4, "沒有可以顯示的聲望", dim);
    for (const int id : ids) {
        const auto& info = db.repute_info.at(id);
        const auto p = points(id);
        panel.label(ctx.text, pad, y, info.name, white);
        panel.label_right(ctx.text, w - pad, y, std::to_string(p), p > 0 ? good : p < 0 ? warn : dim);
        // A bar from -MaxPoint_Negative to +MaxPoint_Positive with 0 marked.
        const int bx = pad, bw = w - 2 * pad, by = y + 20;
        fill(out, bx, by, bw, 10, bar_bg);
        const int range = std::max(1, info.max_negative + info.max_positive);
        const int zero = bx + bw * info.max_negative / range;
        const int at = bx + int(std::clamp<double>(double(p + info.max_negative) / range, 0, 1) * bw);
        if (at > zero) fill(out, zero, by + 1, at - zero, 8, hp_fill);
        else if (at < zero) fill(out, at, by + 1, zero - at, 8, warn);
        fill(out, zero, by - 2, 1, 14, white);
        frame(out, bx, by, bw, 10, slot_edge);
        y += 40;
    }
}

// --- Sense ----------------------------------------------------------------------

void SenseWindow::refresh(const WindowContext& ctx) {
    const unsigned stamp = ctx.world ? ctx.world->sense_version + 1 : 0;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    constexpr int w = 320;
    panel.begin(ctx.text, w, 250, "魔物情報", ""); // msg 406
    if (!ctx.world || !ctx.world->sense) return;
    const auto& m = *ctx.world->sense;
    // Sense.js tables: msgstringtable 414..423 (elements), 443..445 (sizes),
    // 2276..2285 (races); this client's own words.
    static const char* elements[]{"無", "水", "地", "火", "風", "毒", "聖", "暗", "念", "不死"};
    static const char* sizes[]{"小型", "中型", "大型"};
    static const char* races[]{"無形系", "不死系", "動物系", "植物系", "昆蟲系", "魚貝系", "惡魔系", "人類系", "天使系", "龍族"};
    int y = title_h + 8;
    const auto row = [&](int x, const std::string& key, const std::string& value) {
        panel.label(ctx.text, x, y, key, dim);
        panel.label(ctx.text, x + 50, y, value, white);
    };
    row(pad, "魔物", m.name.empty() ? "#" + std::to_string(m.job) : m.name);
    row(pad + 150, "等級", std::to_string(m.level));
    y += 20;
    row(pad, "HP", std::to_string(m.hp));
    row(pad + 150, "體型", m.size < 3 ? sizes[m.size] : "?");
    y += 20;
    row(pad, "種族", m.race < 10 ? races[m.race] : "?");
    // ZC_MONSTER_INFO element: def_ele (element) with its level in the 20s.
    row(pad + 150, "屬性", std::string(m.element % 20 < 10 ? elements[m.element % 20] : "?") +
                               (m.element / 20 ? " " + std::to_string(m.element / 20) : ""));
    y += 20;
    row(pad, "DEF", std::to_string(m.def));
    row(pad + 150, "MDEF", std::to_string(m.mdef));
    y += 28;
    panel.label(ctx.text, pad, y, "受到各屬性傷害（%）", gold, 12);
    y += 20;
    // Order of the packet: water earth fire wind poison holy shadow ghost undead.
    static const char* order[]{"水", "地", "火", "風", "毒", "聖", "暗", "念", "不死"};
    for (int i = 0; i < 9; ++i) {
        const int v = m.elements[std::size_t(i)];
        // Sense.js _setElementClass: below 100 "bad", above 100 "good".
        panel.label(ctx.text, pad + (i % 3) * 100, y + (i / 3) * 20, std::string(order[i]) + " " + std::to_string(v),
                    v < 100 ? warn : v > 100 ? good : white, 12);
    }
}

// --- Gold PC --------------------------------------------------------------------

void GoldPcWindow::refresh(const WindowContext& ctx) {
    const unsigned stamp = ctx.world ? ctx.world->goldpc_version + 1 : 0;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    panel.begin(ctx.text, 200, 84, "金幣 PC 房", "");
    if (!ctx.world) return;
    const auto& d = *ctx.world;
    panel.label(ctx.text, pad, title_h + 8, "點數 " + std::to_string(d.goldpc_point), gold);
    panel.label(ctx.text, pad, title_h + 30, "遊玩 " + std::to_string(d.goldpc_played) + " 分鐘", white);
}

// --- Captcha ------------------------------------------------------------------------

void CaptchaAnswerWindow::type(const std::string& utf8) {
    if (answer_.size() < 15) answer_ += utf8; // CZ_ACK_ANSWER_MACRO_DETECTOR answer.16B
    ++state_;
}
void CaptchaAnswerWindow::backspace() {
    pop_utf8(answer_);
    ++state_;
}
void CaptchaAnswerWindow::submit(const WindowContext& ctx) {
    if (ctx.world && !answer_.empty()) ctx.world->captcha_answer(answer_);
    answer_.clear();
    ++state_;
}
void CaptchaAnswerWindow::on_hot(const ui::Hot& hot, const WindowContext& ctx) {
    if (hot.action == field) typing_ = true;
    if (hot.action == send) submit(ctx);
    ++state_;
}

void CaptchaAnswerWindow::refresh(const WindowContext& ctx, double now_ms) {
    // CaptchaAnswer.setData: the remaining tries and a per-second countdown.
    int left = 0;
    if (ctx.world && ctx.world->captcha_asked_ms >= 0) {
        left = std::max(0, int((ctx.world->captcha_timeout_ms - (now_ms - ctx.world->captcha_asked_ms)) / 1000));
    }
    const unsigned stamp = (ctx.world ? ctx.world->captcha_version : 0) * 1000003u + state_;
    if (stamp == drawn_ && left == drawn_second_ && panel.width()) return;
    drawn_ = stamp, drawn_second_ = left;
    const int iw = std::max(200, int(image_.width)), ih = int(image_.height);
    const int w = iw + 2 * pad;
    auto& out = panel.begin(ctx.text, w, title_h + 8 + ih + 100, "外掛檢測", "");
    int y = title_h + 8;
    if (image_.width) blit(out, image_, pad + (iw - int(image_.width)) / 2, y);
    y += ih + 8;
    panel.label(ctx.text, pad, y, "請輸入圖片中的文字", white, 12);
    panel.label_right(ctx.text, w - pad, y,
                      "剩餘 " + std::to_string(ctx.world ? ctx.world->captcha_retry : 0) + " 次・" +
                          std::to_string(left) + " 秒",
                      gold, 12);
    y += 20;
    panel.field(ctx.text, pad, y, w - 2 * pad - 64, answer_, typing_, field);
    panel.button(ctx.text, w - pad - 58, y, 58, 20, "確定", send, 0, !answer_.empty());
    y += 26;
    const double ratio = ctx.world && ctx.world->captcha_timeout_ms > 0 ? left * 1000.0 / ctx.world->captcha_timeout_ms : 0;
    bar(out, pad, y, w - 2 * pad, 10, ratio, exp_fill);
}

void CaptchaPreviewWindow::refresh(const WindowContext& ctx) {
    if (drawn_ == 1 && panel.width()) return;
    drawn_ = 1;
    const int iw = std::max(160, int(image_.width));
    auto& out = panel.begin(ctx.text, iw + 2 * pad, title_h + 16 + int(image_.height), "驗證圖片預覽", "");
    if (image_.width) blit(out, image_, pad + (iw - int(image_.width)) / 2, title_h + 8);
}

void CaptchaSelectorWindow::on_hot(const ui::Hot& hot, const WindowContext& ctx, int hero_x, int hero_y) {
    switch (hot.action) {
    case range_down: range_ = std::max(1, range_ - 1); break;
    case range_up: range_ = std::min(9, range_ + 1); break;
    case request:
        // CaptchaSelector.js: the cells around a clicked floor cell; here
        // around the hero.
        if (ctx.world) ctx.world->captcha_players_in_range(hero_x, hero_y, range_);
        chosen_.clear();
        break;
    case pick: {
        const auto id = std::uint32_t(hot.arg);
        if (std::erase(chosen_, id) == 0) chosen_.push_back(id);
        break;
    }
    case apply:
        // sendCaptchaToPlayers: one CZ_REQ_APPLY_MACRO_DETECTOR per player.
        if (ctx.world) {
            for (const auto id : chosen_) ctx.world->captcha_apply(id);
        }
        chosen_.clear();
        break;
    default: break;
    }
    ++state_;
}

void CaptchaSelectorWindow::refresh(const WindowContext& ctx, const std::function<std::string(std::uint32_t)>& name_of) {
    const unsigned stamp = (ctx.world ? ctx.world->captcha_version : 0) * 1000003u + state_;
    if (stamp == drawn_ && panel.width()) return;
    drawn_ = stamp;
    constexpr int w = 280;
    std::vector<std::uint32_t> players;
    if (ctx.world) {
        // setPlayers filters out the hero.
        for (const auto id : ctx.world->players_in_range) {
            if (id != ctx.world->self) players.push_back(id);
        }
    }
    auto& out = panel.begin(ctx.text, w, title_h + 100 + std::max(1, int(players.size())) * 22, "外掛檢測對象", "");
    int y = title_h + 8;
    panel.label(ctx.text, pad, y + 2, "範圍", dim);
    panel.button(ctx.text, pad + 40, y, 22, 20, "-", range_down);
    panel.label(ctx.text, pad + 70, y + 2, std::to_string(range_) + " 格", white);
    panel.button(ctx.text, pad + 110, y, 22, 20, "+", range_up);
    panel.button(ctx.text, w - pad - 90, y, 90, 20, "搜尋附近", request);
    y += 30;
    fill(out, pad - 2, y - 2, w - 2 * pad + 4, std::max(1, int(players.size())) * 22 + 4, slot_bg);
    if (players.empty()) panel.label(ctx.text, pad + 4, y + 3, "沒有其他玩家", dim, 12);
    for (const auto id : players) {
        const bool on = std::ranges::find(chosen_, id) != chosen_.end();
        if (on) fill(out, pad, y, w - 2 * pad, 20, row_on);
        panel.area(pad, y, w - 2 * pad, 20, pick, int(id));
        const auto name = name_of ? name_of(id) : std::string{};
        panel.label(ctx.text, pad + 4, y + 3, (on ? "■ " : "□ ") + (name.empty() ? "#" + std::to_string(id) : name),
                    white, 12);
        y += 22;
    }
    y += 10;
    panel.button(ctx.text, w - pad - 120, y, 120, 22, "送出檢測", apply, 0, !chosen_.empty());
}

// --- Quest helper -----------------------------------------------------------------

std::optional<QuestHelperWindow::Link> QuestHelperWindow::on_hot(const ui::Hot& hot) const {
    if (hot.action == navi && hot.arg >= 0 && hot.arg < int(links_.size())) return links_[std::size_t(hot.arg)];
    return std::nullopt;
}

void QuestHelperWindow::refresh(const WindowContext& ctx, const QuestDb& db, std::uint32_t quest,
                                const WorldInfoDb& world) {
    const unsigned stamp = (ctx.data ? ctx.data->quest_version : 0) + 1;
    if (quest == drawn_quest_ && stamp == drawn_ && panel.width()) return;
    drawn_quest_ = quest, drawn_ = stamp;
    constexpr int w = 340;
    links_.clear();
    const auto* info = db.find(quest);
    std::vector<std::pair<std::string, ro::Rgba>> lines;
    const auto add = [&](const std::string& text, ro::Rgba color) {
        for (const auto& l : Panel::wrap(ctx.text, text, w - 2 * pad, 12)) lines.emplace_back(l, color);
    };
    std::string title = "任務 " + std::to_string(quest);
    if (info) {
        title = strip_navi(info->title, &links_);
        add(strip_navi(info->summary, &links_), white);
        lines.emplace_back("", dim);
        add(strip_navi(info->description, &links_), dim);
    } else {
        add(quest ? "沒有這個任務的說明" : "在任務視窗選一個任務", dim);
    }
    // Hunting targets (QuestHelper.setQuestInfo hunt_list).
    if (ctx.data) {
        if (const auto found = ctx.data->quests.find(quest); found != ctx.data->quests.end()) {
            for (const auto& o : found->second.objectives) {
                add("・" + (o.mob_name.empty() ? "目標" : o.mob_name) + " " + std::to_string(o.count) + " / " + std::to_string(o.total), gold);
            }
        }
    }
    const int h = title_h + 30 + int(lines.size()) * 16 + int(links_.size()) * 26 + pad + 10;
    panel.begin(ctx.text, w, std::min(h, 560), "任務小幫手", "");
    int y = title_h + 6;
    panel.label(ctx.text, pad, y, title, gold, 14);
    y += 24;
    for (const auto& [text, color] : lines) {
        if (y > 560 - pad - int(links_.size()) * 26 - 16) break;
        panel.label(ctx.text, pad, y, text, color, 12);
        y += 16;
    }
    y += 6;
    for (std::size_t i = 0; i < links_.size(); ++i) {
        const auto& l = links_[i];
        panel.button(ctx.text, pad, y, w - 2 * pad, 22,
                     "導航：" + l.name + "（" + world.map_name(l.map) + " " + std::to_string(l.x) + "," +
                         std::to_string(l.y) + "）",
                     navi, int(i));
        y += 26;
    }
}
