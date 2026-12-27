#include "windows/mail_refine_windows.hpp"

#include <algorithm>
#include <cmath>
#include <map>

namespace {
const std::map<std::string, int>& names() {
    static const std::map<std::string, int> out{
        {"mail", 0}, {"mailread", 1}, {"mailwrite", 2}, {"refine", 3}, {"mailicon", 4}};
    return out;
}
} // namespace

ui::Panel& MailRefineWindows::panel(int id) {
    switch (id) {
    case box_id: return box_.panel;
    case read_id: return read_.panel;
    case write_id: return write_.panel;
    case refine_id: return refine_.panel;
    default: return icon_.panel;
    }
}

void MailRefineWindows::raise(int id) {
    std::erase(order_, id);
    order_.push_back(id);
}

void MailRefineWindows::stop_typing() {
    box_.stop_typing();
    write_.stop_typing();
}

void MailRefineWindows::toggle_box() {
    // Rodex.toggle: open asks for the box (and shows it), close tells the
    // server (CZ_CLOSE_RODEXBOX).
    auto& p = box_.panel;
    if (p.place.visible) {
        p.place.visible = false;
        box_.stop_typing();
        if (data_) data_->close_mailbox();
        return;
    }
    if (data_) data_->open_mailbox();
    box_.opened();
    p.place.visible = true;
    raise(box_id);
}

bool MailRefineWindows::command(const std::string& line) {
    if (line != "/mail") return false;
    toggle_box();
    return true;
}

bool MailRefineWindows::key(SDL_Keycode key, SDL_Keymod, const WindowContext& ctx) {
    if (typing()) {
        if (key == SDLK_RETURN || key == SDLK_KP_ENTER) {
            if (write_.typing()) write_.enter(ctx);
            else box_.enter(ctx);
        } else if (key == SDLK_ESCAPE) {
            stop_typing();
        } else if (key == SDLK_BACKSPACE) {
            if (write_.typing()) write_.backspace();
            else box_.backspace();
        } else if (key == SDLK_TAB && write_.typing()) {
            // Not in roBrowser (HTML focus order); moves between the fields.
            write_.stop_typing();
        }
        return true;
    }
    if (key == SDLK_ESCAPE) {
        // The top window of these closes (Rodex.onKeyDown for the box).
        for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
            if (*it == icon_id || !panel(*it).place.visible) continue;
            switch (*it) {
            case box_id: toggle_box(); break;
            case read_id: read_.on_hot({{}, ui::Panel::close, 0}, ctx); break;
            case write_id: write_.close(ctx); break;
            case refine_id: refine_.close(ctx); break;
            default: break;
            }
            return true;
        }
    }
    return false;
}

void MailRefineWindows::text_input(const std::string& utf8) {
    if (write_.typing()) write_.type(utf8);
    else if (box_.typing()) box_.type(utf8);
}

bool MailRefineWindows::contains(float x, float y) const {
    for (int id = 0; id < count; ++id) {
        if (panel(id).contains(x, y)) return true;
    }
    return false;
}

std::optional<item_tooltip::Source> MailRefineWindows::item_at(float x, float y) const {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        if (panel(*it).contains(x, y)) return panel(*it).item_at(x, y);
    }
    return std::nullopt;
}

bool MailRefineWindows::mouse_down(float x, float y, int clicks, const WindowContext& ctx, std::uint32_t now_s) {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        const int id = *it;
        auto& p = panel(id);
        if (!p.contains(x, y)) continue;
        if (id != icon_id) raise(id);
        const auto hot = p.hot_at(x, y);
        if (!hot) {
            stop_typing();
            if (id != icon_id) p.place.start_drag(x, y, p.width());
            return true;
        }
        if (id != box_id) box_.stop_typing();
        if (id != write_id) write_.stop_typing();
        switch (id) {
        case box_id:
            if (hot->action == ui::Panel::close) toggle_box();
            else box_.on_hot(*hot, ctx);
            break;
        case read_id: read_.on_hot(*hot, ctx); break;
        case write_id: write_.on_hot(*hot, ctx); break;
        case refine_id:
            // A double click on the item takes it out (Refine.js dblclick).
            if (hot->action == RefineWindow::take_out && clicks < 2 && hot->rect.w == 36) break;
            refine_.on_hot(*hot, ctx, now_s);
            break;
        case icon_id:
            // RodexIcon onClickRodexIcon.
            if (!box_.panel.place.visible) toggle_box();
            else raise(box_id);
            break;
        default: break;
        }
        return true;
    }
    return false;
}

void MailRefineWindows::mouse_up() {
    for (int id = 0; id < count; ++id) panel(id).place.dragging = false;
}

void MailRefineWindows::mouse_move(float x, float y, int screen_w, int screen_h) {
    screen_w_ = screen_w;
    for (int id = 0; id < count; ++id) {
        auto& p = panel(id);
        p.place.drag_to(x, y, p.width(), p.height(), screen_w, screen_h);
    }
}

bool MailRefineWindows::bag_double_click(std::uint16_t index, const WindowContext& ctx) {
    if (!ctx.mail) return false;
    const auto* item = ctx.item_at(index);
    if (!item) return false;
    if (ctx.mail->draft.open && write_.panel.place.visible) {
        // WriteRodex onDrop: only from the bag, not worn items.
        if (item->wear_state) return false;
        write_.attach(*item, ctx);
        raise(write_id);
        return true;
    }
    if (ctx.mail->refine_state.open) {
        const bool taken = refine_.offer(*item, ctx);
        if (taken) raise(refine_id);
        return taken;
    }
    return false;
}

bool MailRefineWindows::bag_drop(std::uint16_t index, float x, float y, const WindowContext& ctx) {
    if (!contains(x, y)) return false;
    const auto* item = ctx.item_at(index);
    if (!item || !ctx.mail) return true;
    if (write_.panel.contains(x, y) && ctx.mail->draft.open) {
        if (!item->wear_state) write_.attach(*item, ctx);
        raise(write_id);
    } else if (refine_.panel.contains(x, y) && ctx.mail->refine_state.open) {
        if (refine_.offer(*item, ctx)) raise(refine_id);
    }
    return true;
}

void MailRefineWindows::draw(const WindowContext& ctx, std::uint32_t now_s,
                             const std::function<void(const ro::RasterImage&, float, float)>& put) {
    data_ = ctx.mail;
    last_ctx_.reset();
    last_ctx_.emplace(ctx);
    if (!ctx.mail) return;
    if (bag_test_ && ctx.inventory) {
        for (const auto& [index, item] : *ctx.inventory) {
            if (item.item_id == bag_test_ && !item.wear_state) {
                bag_double_click(index, ctx);
                break;
            }
        }
        bag_test_ = 0;
    }
    icon_.refresh(ctx, screen_w_);
    if (box_.panel.place.visible) box_.refresh(ctx);
    read_.refresh(ctx);
    write_.refresh(ctx);
    refine_.refresh(ctx, now_s);
    // A window the server just opened comes to the front.
    for (int id = 0; id < count; ++id) {
        const bool visible = panel(id).place.visible;
        if (visible && !was_visible_[std::size_t(id)] && id != box_id) raise(id);
        was_visible_[std::size_t(id)] = visible;
    }
    // A sent mail closes the writing window (rodexSend → WriteRodex.close);
    // refresh the open box so the new mail shows.
    if (ctx.mail->sent_result) {
        ctx.mail->sent_result.reset();
        if (box_.panel.place.visible) ctx.mail->refresh_mailbox();
    }
    for (const int id : order_) {
        auto& p = panel(id);
        if (!p.place.visible || !p.width()) continue;
        put(p.image(), std::round(p.place.x), std::round(p.place.y));
    }
}

bool MailRefineWindows::knows(const std::string& name) const { return names().contains(name); }

std::optional<std::array<float, 2>> MailRefineWindows::centre_of(const std::string& name, int action, int arg) const {
    const auto found = names().find(name);
    if (found == names().end()) return std::nullopt;
    const auto& p = panel(found->second);
    if (!p.place.visible) return std::nullopt;
    return p.centre_of(action, arg);
}

void MailRefineWindows::open(const std::string& name) {
    if (name == "mail") toggle_box();
}

void MailRefineWindows::enter() {
    if (!last_ctx_) return;
    if (write_.typing()) write_.enter(*last_ctx_);
    else if (box_.typing()) box_.enter(*last_ctx_);
}

void MailRefineWindows::backspace() {
    if (write_.typing()) write_.backspace();
    else if (box_.typing()) box_.backspace();
}
