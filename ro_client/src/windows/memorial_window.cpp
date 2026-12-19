// MemorialWindow (memorial_window.hpp).
#include "windows/memorial_window.hpp"
#include "windows/memorial_data.hpp"

#include <algorithm>
#include <cmath>

using namespace ui;

bool MemorialWindow::command(const std::string& line, MemorialData* data, std::string& reply) {
    if (line != "/memorial") return false;
    if (!data || !data->active()) {
        reply = "記憶迷宮：目前沒有預約或進行中的副本";
        return true;
    }
    panel.place.visible = true;
    return true;
}

void MemorialWindow::on_hot(const Hot& hot, MemorialData* data) {
    switch (hot.action) {
    case Panel::close:
        panel.place.visible = false;
        asking_ = false;
        break;
    case destroy: asking_ = true; break;
    case confirm_yes:
        if (data) data->request_destroy();
        asking_ = false;
        break;
    case confirm_no: asking_ = false; break;
    default: break;
    }
}

bool MemorialWindow::escape() {
    if (!panel.place.visible) return false;
    if (asking_) asking_ = false;
    else panel.place.visible = false;
    return true;
}

bool MemorialWindow::mouse_down(float x, float y, MemorialData* data) {
    if (!panel.contains(x, y)) return false;
    if (const auto hot = panel.hot_at(x, y)) on_hot(*hot, data);
    else panel.place.start_drag(x, y, panel.width());
    return true;
}

void MemorialWindow::refresh(const TextRenderer& text, const MemorialData& data, std::uint64_t now) {
    if (drawn_ == data.version && drawn_now_ == now && drawn_asking_ == asking_ && panel.width()) return;
    drawn_ = data.version;
    drawn_now_ = now;
    drawn_asking_ = asking_;
    constexpr int w = 300, row = 18, button_w = 110, button_h = 22;
    std::vector<std::string> rows;
    for (const auto& line : data.lines(now)) {
        for (auto& part : Panel::wrap(text, line, w - pad * 2 - 4)) rows.push_back(std::move(part));
    }
    const bool made = data.instance.phase == MemorialData::Phase::made;
    int h = title_h + pad + int(rows.size()) * row + pad;
    if (made) h += button_h + pad;
    if (made && asking_) h += row + button_h + pad;
    panel.begin(text, w, h, data.msg(memorial::msg_title, "記憶迷宮"), "/memorial");
    int y = title_h + pad;
    for (std::size_t i = 0; i < rows.size(); ++i) {
        panel.label(text, pad + 2, y, rows[i], i == 0 ? gold : white);
        y += row;
    }
    if (!made) return;
    y += pad;
    const auto label = data.msg(memorial::msg_destroy, "副本關閉");
    panel.button(text, (w - button_w) / 2, y, button_w, button_h, label, destroy, 0, !asking_);
    y += button_h + pad;
    if (!asking_) return;
    // rustnarok-client draws a message box here with the button's own label as
    // the question (no msgstringtable row for it); this one asks inside the window.
    panel.label(text, pad + 2, y, label + "？", warn);
    y += row;
    panel.button(text, w / 2 - button_w - 4, y, button_w, button_h, "確定", confirm_yes);
    panel.button(text, w / 2 + 4, y, button_w, button_h, "取消", confirm_no);
}

void MemorialWindow::draw(const TextRenderer& text, MemorialData* data, std::uint64_t now,
                          const std::function<void(const ro::RasterImage&, float, float)>& put) {
    if (!data) return;
    if (data->version != seen_) {
        seen_ = data->version;
        // A new reservation or the instance being made shows it; other updates
        // only redraw it (memorial_window.hpp); the end closes it.
        if (!data->active()) {
            panel.place.visible = false;
            opened_for_.clear();
        } else {
            const auto key = std::to_string(int(data->instance.phase)) + "/" + data->instance.name;
            if (key != opened_for_) {
                opened_for_ = key;
                panel.place.visible = true;
            }
        }
        if (!data->active() || data->instance.phase != MemorialData::Phase::made) asking_ = false;
    }
    if (!panel.place.visible || !data->active()) return;
    refresh(text, *data, now);
    put(panel.image(), std::round(panel.place.x), std::round(panel.place.y));
}
