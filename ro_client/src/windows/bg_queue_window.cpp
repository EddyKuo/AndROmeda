// BgQueueWindow (bg_queue_window.hpp).
#include "windows/bg_queue_window.hpp"
#include "windows/bg_queue_data.hpp"
#include "ui/ui.hpp"

#include <algorithm>
#include <cmath>
#include <vector>

using namespace ui;

namespace {

// Replaces the first %s or %d with each value in turn.
std::string fill(std::string text, const std::vector<std::string>& values) {
    for (const auto& value : values) {
        std::size_t at = std::string::npos;
        for (const char* code : {"%s", "%d"}) at = std::min(at, text.find(code));
        if (at == std::string::npos) break;
        text.replace(at, 2, value);
    }
    return text;
}

} // namespace

bool BgQueueWindow::command(const std::string& line, BgQueueData* data, std::string& reply) {
    if (line != "/battleground") return false;
    if (!data) {
        reply = "戰場：離線時不能用";
        return true;
    }
    panel.place.visible = !panel.place.visible;
    asking_ = 0;
    opened_by_lobby_ = false; // opened (or closed) by the player: it stays
    if (panel.place.visible) data->ask_number();
    return true;
}

void BgQueueWindow::act(int action, int arg, BgQueueData* data) {
    switch (action) {
    case Panel::close:
        // Closing the question answers no (rustnarok-client game.rs close_esc QueueAsked).
        if (data && data->lobby) data->answer_lobby(false);
        panel.place.visible = false;
        asking_ = 0;
        opened_by_lobby_ = false;
        break;
    case row: pick(std::size_t(arg)); break;
    case apply: asking_ = arg; break;
    case cancel: asking_ = -1; break;
    case yes:
        if (data && asking_ == -1) {
            data->cancel();
        } else if (data && asking_ > 0 && picked_ && data->battlegrounds && *picked_ < data->battlegrounds->size()) {
            data->apply(std::uint16_t(asking_), (*data->battlegrounds)[*picked_].name);
        }
        asking_ = 0;
        break;
    case no: asking_ = 0; break;
    case accept:
        if (data) data->answer_lobby(true);
        break;
    case decline:
        if (data) data->answer_lobby(false);
        break;
    default: break;
    }
}

bool BgQueueWindow::escape(BgQueueData* data) {
    if (!panel.place.visible) return false;
    act(Panel::close, -1, data);
    return true;
}

bool BgQueueWindow::mouse_down(float x, float y, BgQueueData* data) {
    if (!panel.contains(x, y)) return false;
    if (const auto hot = panel.hot_at(x, y)) act(hot->action, hot->arg, data);
    else panel.place.start_drag(x, y, panel.width());
    return true;
}

const ro::TextureImage* BgQueueWindow::picture(const std::string& file, const ReadFile& read_file) {
    if (file.empty() || !read_file) return nullptr;
    auto found = pictures_.find(file);
    if (found == pictures_.end()) {
        ro::TextureImage image;
        if (const auto bytes = read_file(std::string(picture_folder) + file)) {
            try {
                image = ro::read_bmp(*bytes, ro::BmpTransparency::magenta_key);
            } catch (const std::exception&) {
            }
        }
        found = pictures_.emplace(file, std::move(image)).first;
    }
    return found->second.width ? &found->second : nullptr;
}

void BgQueueWindow::refresh(const TextRenderer& text, const BgQueueData& data, double now_ms, const ReadFile& read_file) {
    using namespace bg_queue;
    const int left_s = data.lobby ? int(std::ceil(std::max(0.0, data.lobby->until_ms - now_ms) / 1000)) : 0;
    const std::string key = std::to_string(data.version) + "/" + std::to_string(left_s) + "/" +
                            std::to_string(picked_ ? int(*picked_) : -1) + "/" + std::to_string(asking_);
    if (key == drawn_key_ && panel.width()) return;
    drawn_key_ = key;
    constexpr int w = 470, line = 18, button_w = 96, button_h = 22, list_w = 170;
    // The picture slot: bat_*.bmp is 180x128, no_battle.bmp 230x120 (twRO data.grf).
    constexpr int picture_h = 128;
    picture_shown_.clear();
    // Draws battle_field\<file> centred in [x, x + span) at y; true when it was found.
    const auto put_picture = [&](const std::string& file, int x, int span, int y) {
        const auto* image = picture(file, read_file);
        if (!image) return false;
        ui::blit(panel.canvas(), *image, x + (span - int(image->width)) / 2, y);
        picture_shown_ = file;
        return true;
    };
    const auto title = data.msg(msg_title, "戰場目錄");

    // The question box under the text: two buttons.
    const auto question = [&](int& y, const std::string& ask, int yes_action, int no_action) {
        for (auto& part : Panel::wrap(text, ask, w - pad * 2 - 4)) {
            panel.label(text, pad + 2, y, part, warn);
            y += line;
        }
        y += 4;
        panel.button(text, w / 2 - button_w - 4, y, button_w, button_h, "確定", yes_action);
        panel.button(text, w / 2 + 4, y, button_w, button_h, "取消", no_action);
        y += button_h + pad;
    };

    if (data.lobby) {
        // draw.rs QueueAsked::Lobby: 2127, the four notes, the time left.
        std::vector<std::string> rows;
        for (auto& part : Panel::wrap(text, data.msg(msg_lobby_ask, "你要返回戰場嗎?") + " (" + data.lobby->name + ")",
                                      w - pad * 2 - 4)) {
            rows.push_back(std::move(part));
        }
        for (std::size_t i = 0; i < 4; ++i) {
            for (auto& part : Panel::wrap(text, data.msg(msg_lobby_note + i, ""), w - pad * 2 - 4)) rows.push_back(part);
        }
        rows.push_back(fill(data.msg(msg_lobby_time, "同意等候時間:%d 秒"), {std::to_string(left_s)}));
        const int h = title_h + pad + int(rows.size()) * line + 4 + button_h + pad * 2;
        panel.begin(text, w, h, title, "/battleground");
        int y = title_h + pad;
        for (std::size_t i = 0; i < rows.size(); ++i) {
            panel.label(text, pad + 2, y, rows[i], i == 0 ? gold : white);
            y += line;
        }
        y += 4;
        panel.button(text, w / 2 - button_w - 4, y, button_w, button_h, "確定", accept);
        panel.button(text, w / 2 + 4, y, button_w, button_h, "取消", decline);
        return;
    }

    if (!data.queued.empty()) {
        // While queued: the name, the number waiting, cancel (draw.rs / battle_queue.rs).
        const auto* bg = data.find(data.queued);
        const auto shown = bg && !bg->display.empty() ? bg->display : data.queued;
        std::vector<std::string> rows{data.msg(msg_state, "等候進入狀態"),
                                      fill(data.msg(msg_queued_name, "戰場名稱: %s"), {shown})};
        if (data.waiting) rows.push_back(fill(data.msg(msg_queued_rank, "我的等候順序: %d"), {std::to_string(*data.waiting)}));
        // battle_queue.rs:241-244: the queued battleground's picture over the wait.
        const std::string file = bg ? bg->picture : "";
        const bool with_picture = picture(file, read_file) != nullptr;
        int h = title_h + pad + (with_picture ? picture_h + pad : 0) + int(rows.size()) * line + pad + button_h + pad;
        if (asking_ == -1) h += line * 2 + 4 + button_h + pad;
        panel.begin(text, w, h, title, "/battleground");
        int y = title_h + pad;
        if (with_picture && put_picture(file, 0, w, y)) y += picture_h + pad;
        for (std::size_t i = 0; i < rows.size(); ++i) {
            panel.label(text, pad + 2, y, rows[i], i == 0 ? gold : white);
            y += line;
        }
        y += pad;
        panel.button(text, (w - button_w) / 2, y, button_w, button_h, "取消申請", cancel, 0, asking_ == 0);
        y += button_h + pad;
        if (asking_ == -1) question(y, fill(data.msg(msg_ask_cancel, "確定取消%s 戰場申請嗎?"), {shown}), yes, no);
        return;
    }

    // The list and the picked one's details.
    static const std::vector<ro::Battleground> none;
    const auto& list = data.battlegrounds ? *data.battlegrounds : none;
    const auto* bg = picked_ && *picked_ < list.size() ? &list[*picked_] : nullptr;
    std::vector<std::pair<std::string, std::string>> details;
    if (bg) {
        details = {{data.msg(msg_name, "名稱 :"), bg->display},
                   {data.msg(msg_aim, "目標 :"), bg->goal},
                   {data.msg(msg_member, "戰場人數架構:"),
                    fill(data.msg(msg_vs, "%d VS %d"), {std::to_string(bg->sizes[0]), std::to_string(bg->sizes[1])})},
                   {data.msg(msg_required, "參與條件:"), data.level_line(*bg)},
                   {data.msg(msg_win, "獎勵(勝) :"), bg->rewards[0]},
                   {data.msg(msg_draw, "獎勵(平手) :"), bg->rewards[1]},
                   {data.msg(msg_loss, "獎勵(敗) :"), bg->rewards[2]}};
    }
    // battle_queue.rs:258-263: the picked one's picture (no_battle.bmp before a pick) above its details.
    const std::string file = bg ? bg->picture : "no_battle.bmp";
    const int top = picture(file, read_file) ? picture_h + pad : 0;
    const int body = std::max(int(list.size()) * line, top + (bg ? int(details.size()) * line + pad + button_h : 0));
    int h = title_h + pad + std::max(body, line * 2) + pad;
    if (asking_ > 0) h += line * 2 + 4 + button_h + pad;
    panel.begin(text, w, h, title, "/battleground");
    int y = title_h + pad;
    if (list.empty()) panel.label(text, pad + 2, y, "（外觀表裡沒有戰場清單）", warn);
    for (std::size_t i = 0; i < list.size(); ++i) {
        const auto& name = list[i].display.empty() ? list[i].name : list[i].display;
        panel.button(text, pad, y + int(i) * line, list_w, line - 2, name, row, int(i), true, picked_ == i);
    }
    const int dx = pad + list_w + pad;
    if (top) put_picture(file, dx, w - pad - dx, y);
    for (std::size_t i = 0; i < details.size(); ++i) {
        panel.label(text, dx, y + top + int(i) * line, details[i].first, gold);
        panel.label(text, dx + 100, y + top + int(i) * line, details[i].second, white);
    }
    if (bg) {
        static constexpr const char* labels[3] = {"個人申請", "隊伍申請", "公會申請"};
        int bx = dx;
        const int by = y + top + int(details.size()) * line + pad;
        for (std::size_t k = 0; k < 3; ++k) {
            if (!bg->applies[k]) continue;
            panel.button(text, bx, by, button_w, button_h, labels[k], apply, bg_queue::kinds[k], asking_ == 0);
            bx += button_w + 6;
        }
    }
    y = title_h + pad + std::max(body, line * 2) + pad;
    if (asking_ > 0) question(y, data.msg(ask_message(std::uint16_t(asking_)), "你要申請戰場嗎?"), yes, no);
}

void BgQueueWindow::draw(const TextRenderer& text, BgQueueData* data, double now_ms,
                         const std::function<void(const ro::RasterImage&, float, float)>& put, const ReadFile& read_file) {
    if (!data) return;
    if (data->version != seen_) {
        seen_ = data->version;
        // The lobby question opens the window by itself (rustnarok draws it as a message box),
        // and takes it away again when the question ends, if it opened it.
        if (data->inits != inits_seen_) {
            // ZC_ENTRY_QUEUE_INIT (entering the battleground, declining, the time running
            // out): the queue is gone and the window with it (bg_queue_data.hpp inits).
            inits_seen_ = data->inits;
            panel.place.visible = false;
            opened_by_lobby_ = false;
            asking_ = 0;
        }
        if (data->lobby && !panel.place.visible) {
            panel.place.visible = true;
            opened_by_lobby_ = true;
        } else if (!data->lobby && opened_by_lobby_) {
            panel.place.visible = false;
            opened_by_lobby_ = false;
        }
        if (!data->queued.empty() && asking_ > 0) asking_ = 0;
        if (data->queued.empty() && asking_ == -1) asking_ = 0;
    }
    if (!panel.place.visible) return;
    refresh(text, *data, now_ms, read_file);
    put(panel.image(), std::round(panel.place.x), std::round(panel.place.y));
}
