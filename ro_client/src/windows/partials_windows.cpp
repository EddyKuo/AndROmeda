#include "windows/partials_windows.hpp"

#include "windows/companion_data.hpp"
#include "windows/equip_misc_data.hpp"
#include "windows/partials_data.hpp"
#include "windows/social_data.hpp" // whose name an item carries

#include <SDL3/SDL_timer.h>

#include <algorithm>
#include <cmath>
#include <iostream>
#include <map>
#include <sstream>

namespace {

const std::map<std::string, int>& names() {
    static const std::map<std::string, int> n{{"iteminfo", 0}, {"airship", 1}, {"forge", 2}, {"prompt", 3}};
    return n;
}

// PrivateAirship.js MSG ids, worded by this client (twRO's msgstringtable
// has no usable text, window_data.hpp msg()).
std::string airship_message(int result) {
    switch (result) {
    case 1: return "請稍後再試";                 // 2825 TRY_AGAIN
    case 2: return "付款道具不足";               // 3333 NOT_ENOUGH_ITEM
    case 3: return "無法飛往這張地圖";           // 3332 NOT_ENDABLE
    case 4: return "這張地圖不能搭乘私人飛行船"; // 3331 NOT_STARTABLE
    case 5: return "無法使用這個道具";           // 3352 CANNOT_USE_ITEM
    default: return "請稍後再試";
    }
}

constexpr std::uint32_t nyangvine_fruit = 6909;

} // namespace

void PartialsWindows::load(const std::filesystem::path& file) { db.load(file); }

void PartialsWindows::set_map(const std::string& map, double now_ms) {
    const auto stem = map_stem_lower(map);
    if (stem != map_) {
        // A map load ends a pending airship request (syncRequests) and
        // closes the window when the flight went through.
        if (!map_.empty() && last_ctx_ && last_ctx_->partials) last_ctx_->partials->map_loaded();
        if (!map_.empty()) airship_.panel.place.visible = false;
        map_ = stem;
    }
    map_name_.set_map(map, db, now_ms);
}

ui::Panel* PartialsWindows::panel(int id) {
    switch (id) {
    case info_id: return &info_.panel;
    case airship_id: return &airship_.panel;
    case forge_id: return &forge_.panel;
    case prompt_id: return &prompt_.panel;
    default:
        if (auto* b = box(id)) return &b->panel;
        return nullptr;
    }
}

WhisperBox* PartialsWindows::box(int id) {
    for (std::size_t i = 0; i < boxes_.size(); ++i) {
        if (box_base + serials_[i] == id) return boxes_[i].get();
    }
    return nullptr;
}

void PartialsWindows::raise(int id) {
    std::erase(order_, id);
    order_.push_back(id);
}

void PartialsWindows::focus(WhisperBox* target) {
    for (auto& b : boxes_) {
        const bool on = b.get() == target;
        if (b->focused != on) {
            b->focused = on;
            ++b->version;
        }
    }
}

WhisperBox& PartialsWindows::open_box(const std::string& name) {
    for (std::size_t i = 0; i < boxes_.size(); ++i) {
        if (boxes_[i]->with == name) {
            boxes_[i]->panel.place.visible = true;
            raise(box_base + serials_[i]);
            return *boxes_[i];
        }
    }
    auto b = std::make_unique<WhisperBox>();
    b->with = name;
    // WhisperBox.show: preferences x / y 100, + (_spawnCounter % 10) * 20,
    // kept inside the screen (280 x 156).
    const int offset = (spawn_++ % 10) * 20;
    b->panel.place = {true, float(std::clamp(100 + offset, 0, std::max(0, screen_w_ - 280))),
                      float(std::clamp(100 + offset, 0, std::max(0, screen_h_ - 156)))};
    boxes_.push_back(std::move(b));
    serials_.push_back(next_serial_++);
    raise(box_base + serials_.back());
    return *boxes_.back();
}

void PartialsWindows::close_box(int id) {
    for (std::size_t i = 0; i < boxes_.size(); ++i) {
        if (box_base + serials_[i] != id) continue;
        boxes_.erase(boxes_.begin() + std::ptrdiff_t(i));
        serials_.erase(serials_.begin() + std::ptrdiff_t(i));
        std::erase(order_, id);
        return;
    }
}

bool PartialsWindows::bag_right_click(std::uint16_t index, const WindowContext& ctx) {
    const auto* item = ctx.item_at(index);
    if (!item) return false;
    item_right_click(*item, true);
    return true;
}

bool PartialsWindows::item_right_click(const ro::protocol::InventoryItem& item, bool in_bag) {
    const bool open = info_.toggle(item, in_bag);
    if (open) raise(info_id);
    return open;
}

std::optional<item_tooltip::Source> PartialsWindows::item_at(float x, float y) const {
    if (slot_.contains(x, y, screen_w_, screen_h_) || prompt_.panel.contains(x, y)) return std::nullopt;
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        if (const auto* p = panel(*it); p && p->contains(x, y)) return p->item_at(x, y);
    }
    return std::nullopt;
}

bool PartialsWindows::toggle_item_info(std::uint32_t item_id) {
    ro::protocol::InventoryItem item;
    item.item_id = item_id;
    item.identified = true; // NpcBox.js: ItemInfo.setItem({ITID, IsIdentified: true})
    const bool open = info_.toggle(item);
    if (open) raise(info_id);
    return open;
}

bool PartialsWindows::bag_double_click(std::uint16_t index, const WindowContext& ctx) {
    if (!forge_.panel.place.visible) return false;
    const auto* item = ctx.item_at(index);
    if (item && !item->wear_state) forge_.add(*item);
    return true; // the bag is the material source while the step is open
}

bool PartialsWindows::command(const std::string& line, const std::string& navi_map, std::string& reply) {
    if (!confirmed_.empty() && line == confirmed_) {
        confirmed_.clear();
        return false; // the confirmed command runs (main.cpp)
    }
    if (line.starts_with("/w ") && line.find(' ', 3) == std::string::npos && line.size() > 3) {
        // PartyFriends / nickname links open a box with WhisperBox.show(name).
        focus(&open_box(line.substr(3)));
        return true;
    }
    if (line == "/wbox") {
        if (last_ctx_ && last_ctx_->partials) {
            auto& on = last_ctx_->partials->whisper_boxes;
            on = !on;
            reply = on ? "悄悄話視窗：開" : "悄悄話視窗：關（悄悄話回到聊天框）";
        }
        return true;
    }
    if (line == "/airship" || line.starts_with("/airship ")) {
        // Navigation.js onAirshipMove: the navigation target's map.
        const auto map = line.size() > 9 ? line.substr(9) : navi_map;
        if (map.empty()) {
            reply = "用法：/airship 地圖名稱（或先用 /navi 設定導航目標）";
            return true;
        }
        open_airship(map, last_ctx_ ? &*last_ctx_ : nullptr);
        return true;
    }
    if (line.starts_with("/iteminfo ")) {
        ro::protocol::InventoryItem item;
        try {
            item.item_id = std::uint32_t(std::stoul(line.substr(10)));
        } catch (...) {
            return true;
        }
        if (last_ctx_ && last_ctx_->inventory) {
            for (const auto& [index, owned] : *last_ctx_->inventory) {
                if (owned.item_id == item.item_id) {
                    item = owned;
                    break;
                }
            }
        }
        info_.show(item);
        raise(info_id);
        return true;
    }
    // PartyFriendsCommon.js: leaving the party (msg 357) and deleting a
    // friend (msg 356) ask first (UIManager.showPromptBox).
    if (line == "/leave" || line.starts_with("/unfriend ")) {
        const std::string question =
            line == "/leave" ? "確定要退出隊伍嗎？" : "確定要把 " + line.substr(10) + " 從好友名單刪除嗎？";
        prompt_.ask(question, [this, line] {
            confirmed_ = line;
            replay_ = line;
        });
        raise(prompt_id);
        return true;
    }
    return false;
}

void PartialsWindows::open_airship(const std::string& map, const WindowContext* ctx) {
    airship_.target = map_stem_lower(map);
    airship_.notice.clear();
    airship_.enabled = true;
    // PrivateAirship.precheck, in the official client's order.
    const auto& from = map_;
    const bool dead = ctx && ctx->equip_misc && ctx->equip_misc->dead;
    if (!db.airship_start.empty() && !db.airship_start.contains(from)) airship_.notice = "這張地圖不能搭乘私人飛行船";
    else if (!db.airship_end.empty() && !db.airship_end.contains(airship_.target)) airship_.notice = "無法飛往這張地圖";
    else if (airship_.target.empty() || airship_.target == from) airship_.notice = "無法移動到同一張地圖";
    else if (dead) airship_.notice = "角色死亡時無法移動";
    airship_.enabled = airship_.notice.empty();
    airship_.dirty();
    if (!airship_.panel.place.visible) {
        // PrivateAirship.js onAppend: centred (WINDOW_WIDTH 208 x WINDOW_HEIGHT 110).
        airship_.panel.place.x = float(std::max(0, (screen_w_ - 208) / 2));
        airship_.panel.place.y = float(std::max(0, (screen_h_ - 110) / 2));
    }
    airship_.panel.place.visible = true;
    raise(airship_id);
}

void PartialsWindows::airship_pay(std::uint32_t item, const WindowContext& ctx) {
    auto* data = ctx.partials;
    const double now = double(SDL_GetTicks());
    if (!data || data->airship_pending(now) || airship_.target.empty()) return;
    const auto send = [this, item] {
        // review U5: the session's data as of the answer, not a pointer kept
        // from when the question was asked.
        if (!last_ctx_ || !last_ctx_->partials) return;
        last_ctx_->partials->airship(airship_.target, item, double(SDL_GetTicks()));
        airship_.notice.clear();
        airship_.dirty();
    };
    if (item == nyangvine_fruit) {
        // msg 4033: used Nyangvine Fruits cannot be refunded.
        prompt_.ask("使用過的貓草果實無法退還，確定要使用嗎？", send);
        raise(prompt_id);
        return;
    }
    send();
}

void PartialsWindows::forge_answer(bool ok, const WindowContext& ctx) {
    if (ctx.equip_misc) {
        std::array<std::uint32_t, 3> m{};
        for (std::size_t i = 0; i < forge_.materials.size() && i < 3; ++i) m[i] = forge_.materials[i];
        // selectIndex: index -1 (cancel) sends no materials.
        if (ok) ctx.equip_misc->answer_make(forge_.item, m);
        else ctx.equip_misc->answer_make(0xffffffffu);
    }
    forge_.panel.place.visible = false;
}

bool PartialsWindows::typing() const {
    return std::ranges::any_of(boxes_, [](const auto& b) { return b->focused && b->panel.place.visible; });
}

void PartialsWindows::text_input(const std::string& utf8) {
    for (auto& b : boxes_) {
        if (!b->focused) continue;
        // onKeyDown: at most 100 characters.
        for (std::size_t i = 0; i < utf8.size();) {
            const unsigned char c = static_cast<unsigned char>(utf8[i]);
            const std::size_t n = c < 0x80 ? 1 : c < 0xe0 ? 2 : c < 0xf0 ? 3 : 4;
            if (partials_text::count(b->typed) >= 100) break;
            b->typed += utf8.substr(i, n);
            i += n;
        }
        ++b->version;
    }
}

void PartialsWindows::send_typed(WhisperBox& b) {
    std::string msg = b.typed;
    while (!msg.empty() && msg.back() == ' ') msg.pop_back();
    while (!msg.empty() && msg.front() == ' ') msg.erase(0, 1);
    if (msg.empty() || !last_ctx_ || !last_ctx_->partials) return;
    b.history.push_back(msg);
    b.history_at = -1;
    last_ctx_->partials->whisper(b.with, msg); // WhisperBox.onRequestTalk -> CZ_WHISPER
    b.typed.clear();
    ++b.version;
}

void PartialsWindows::enter() {
    for (auto& b : boxes_) {
        if (b->focused) send_typed(*b);
    }
}

void PartialsWindows::backspace() {
    for (auto& b : boxes_) {
        if (b->focused) {
            partials_text::pop(b->typed);
            ++b->version;
        }
    }
}

bool PartialsWindows::key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) {
    (void)mod;
    if (typing()) {
        for (std::size_t i = 0; i < boxes_.size(); ++i) {
            auto& b = *boxes_[i];
            if (!b.focused) continue;
            if (key == SDLK_RETURN || key == SDLK_KP_ENTER) {
                send_typed(b);
            } else if (key == SDLK_ESCAPE) {
                close_box(box_base + serials_[i]); // onKeyDown ESCAPE: this.remove()
            } else if (key == SDLK_BACKSPACE) {
                partials_text::pop(b.typed);
                ++b.version;
            } else if ((key == SDLK_UP || key == SDLK_DOWN) && !b.history.empty()) {
                // History.previous / next.
                int at = b.history_at < 0 ? int(b.history.size()) : b.history_at;
                at += key == SDLK_UP ? -1 : 1;
                if (at >= int(b.history.size())) {
                    b.history_at = -1;
                    b.typed.clear();
                } else {
                    b.history_at = std::max(0, at);
                    b.typed = b.history[std::size_t(b.history_at)];
                }
                ++b.version;
            }
            return true;
        }
    }
    if (key == SDLK_ESCAPE) {
        if (prompt_.panel.place.visible) {
            prompt_.answer(false);
            return true;
        }
        if (slot_.stage() == SlotMachine::Stage::waiting && ctx.companions &&
            ctx.companions->capture == CompanionData::Capture::ready) {
            ctx.companions->cancel_capture();
            slot_.hide();
            return true;
        }
        for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
            auto* p = panel(*it);
            if (!p || !p->place.visible) continue;
            if (*it == forge_id) forge_answer(false, ctx);
            else if (*it >= box_base) close_box(*it);
            else p->place.visible = false;
            return true;
        }
    }
    return false;
}

bool PartialsWindows::contains(float x, float y) const {
    if (slot_.contains(x, y, screen_w_, screen_h_)) return true;
    if (prompt_.panel.contains(x, y)) return true;
    for (const int id : order_) {
        if (const auto* p = panel(id); p && p->contains(x, y)) return true;
    }
    return false;
}

bool PartialsWindows::mouse_down(float x, float y, int clicks, const WindowContext& ctx) {
    // The slot machine (z-index 500): a click while waiting tries the capture.
    if (slot_.contains(x, y, screen_w_, screen_h_)) {
        if (slot_.stage() == SlotMachine::Stage::waiting && ctx.companions &&
            ctx.companions->capture == CompanionData::Capture::ready) {
            ctx.companions->try_capture();
        }
        return true;
    }
    if (prompt_.panel.contains(x, y)) {
        if (const auto hot = prompt_.panel.hot_at(x, y)) on_hot(prompt_id, *hot, clicks, ctx);
        else prompt_.panel.place.start_drag(x, y, prompt_.panel.width());
        return true;
    }
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        const int id = *it;
        auto* p = panel(id);
        if (!p || !p->contains(x, y)) continue;
        raise(id);
        auto* b = id >= box_base ? box(id) : nullptr;
        focus(b); // a click on a whisper box puts the caret in its input
        if (const auto hot = p->hot_at(x, y)) {
            on_hot(id, *hot, clicks, ctx);
        } else {
            p->place.start_drag(x, y, p->width());
        }
        return true;
    }
    focus(nullptr);
    return false;
}

void PartialsWindows::on_hot(int id, const ui::Hot& hot, int clicks, const WindowContext& ctx) {
    (void)clicks;
    if (hot.action == ui::Panel::close) {
        if (id == forge_id) forge_answer(false, ctx);
        else if (id == prompt_id) prompt_.answer(false);
        else if (id >= box_base) close_box(id);
        else if (auto* p = panel(id)) p->place.visible = false;
        return;
    }
    switch (id) {
    case info_id: info_.on_hot(hot); break;
    case airship_id:
        if (hot.action == AirshipWindow::pay) airship_pay(std::uint32_t(hot.arg), ctx);
        break;
    case forge_id:
        if (hot.action == ForgeWindow::ok) forge_answer(true, ctx);
        else if (hot.action == ForgeWindow::cancel) forge_answer(false, ctx);
        else if (hot.action == ForgeWindow::remove && hot.arg < int(forge_.materials.size())) {
            forge_.materials.erase(forge_.materials.begin() + hot.arg);
            forge_.dirty();
        }
        break;
    case prompt_id: prompt_.answer(hot.action == PromptWindow::yes); break;
    default: break; // whisper boxes: the input only takes focus
    }
}

void PartialsWindows::mouse_up() {
    for (const int id : order_) {
        if (auto* p = panel(id)) p->place.dragging = false;
    }
    prompt_.panel.place.dragging = false;
}

void PartialsWindows::mouse_move(float x, float y, int screen_w, int screen_h) {
    screen_w_ = screen_w, screen_h_ = screen_h;
    for (const int id : order_) {
        if (auto* p = panel(id)) p->place.drag_to(x, y, p->width(), p->height(), screen_w, screen_h);
    }
    prompt_.panel.place.drag_to(x, y, prompt_.panel.width(), prompt_.panel.height(), screen_w, screen_h);
}

bool PartialsWindows::wheel(float x, float y, float dy) {
    if (info_.panel.contains(x, y)) {
        info_.scroll(dy > 0 ? -3 : 3);
        return true;
    }
    for (auto& b : boxes_) {
        if (b->panel.contains(x, y)) {
            b->scroll += dy > 0 ? 3 : -3;
            b->scroll = std::max(0, b->scroll);
            ++b->version;
            return true;
        }
    }
    return contains(x, y);
}

void PartialsWindows::follow_server(const WindowContext& ctx, double now_ms) {
    auto* data = ctx.partials;
    if (!data) return;
    for (auto& line : data->take_whisper_lines()) {
        // WhisperBox.addText opens the box when needed with show(name, true),
        // which plays 버튼소리.wav for a new box when alarm1to1 is on -- for a
        // received line and for one's own sent line alike (ui-polish).
        bool known = false;
        for (const auto& b : boxes_) known = known || b->with == line.with;
        if (!known && data->alarm && play_sound) play_sound("버튼소리.wav");
        auto& b = open_box(line.with);
        b.add(std::move(line.text), line.color);
    }
    // ui-polish: getShouldOpenWhisperBox takes a whisper for a box already open.
    data->open_boxes.clear();
    for (const auto& b : boxes_) {
        if (b->panel.place.visible) data->open_boxes.insert(b->with);
    }
    if (data->announce_version != seen_announce_) {
        seen_announce_ = data->announce_version;
        if (data->announce) announce_.set(ctx.text, data->announce->text, data->announce->color, now_ms);
    }
    // Drawn again when the server has told whose name is on it.
    const bool obtained_new = data->obtained_version != seen_obtained_;
    if (obtained_new || (obtain_.visible(now_ms) && ctx.social && ctx.social->names_version != obtained_names_)) {
        seen_obtained_ = data->obtained_version;
        if (data->obtained) {
            const auto& item = data->obtained->item;
            const auto* info = db.item(item.item_id);
            // DB.getItemName(item, { showItemSlots: false }): refine and name.
            std::string name = info ? (item.identified ? info->name : info->unid_name) : std::string{};
            if (name.empty()) name = ctx.name(item.item_id);
            if (item.identified && ctx.social) name = ctx.social->name_on(item.item_id, item.cards, name);
            if (item.identified && item.refine) name = "+" + std::to_string(item.refine) + " " + name;
            obtained_names_ = ctx.social ? ctx.social->names_version : 0;
            obtain_.set(ctx.text, ctx.item_icon ? ctx.item_icon(item.item_id) : nullptr, name, data->obtained->amount,
                        now_ms);
        }
    }
    if (data->airship_version != seen_airship_) {
        seen_airship_ = data->airship_version;
        if (data->airship_result == 0) {
            airship_.panel.place.visible = false;
        } else if (airship_.panel.place.visible) {
            airship_.notice = airship_message(data->airship_result);
            airship_.dirty();
        }
    }
}

void PartialsWindows::draw(const WindowContext& ctx, double now_ms,
                           const std::function<void(const ro::RasterImage&, float, float)>& put) {
    last_ctx_.reset();
    last_ctx_.emplace(ctx);
    if (ctx.equip_misc) {
        screen_w_ = ctx.equip_misc->screen_w > 0 ? ctx.equip_misc->screen_w : screen_w_;
        screen_h_ = ctx.equip_misc->screen_h > 0 ? ctx.equip_misc->screen_h : screen_h_;
        // review U5: a reconnect brings a new EquipMiscData without the hook;
        // install it whenever it is missing. A question asked in the old
        // session (airship payment, /leave) is dropped with it.
        if (!ctx.equip_misc->produce_step) {
            if (hook_installed_ && prompt_.panel.place.visible) prompt_.answer(false);
            hook_installed_ = true;
            ctx.equip_misc->produce_step = [this](std::uint32_t item) {
                // Only items with a metalprocessitemlist entry (forging);
                // roBrowser shows the step for every produce list.
                if (!db.process(item)) return false;
                if (!forge_.panel.place.visible) {
                    // MakeItemSelection.css puts it at top / left 0; this client centres it.
                    forge_.panel.place.x = float(std::max(0, (screen_w_ - 300) / 2));
                    forge_.panel.place.y = float(std::max(0, (screen_h_ - 220) / 2));
                }
                forge_.open(item);
                raise(forge_id);
                return true;
            };
        }
        // A new or closed list ends the step.
        if (forge_.panel.place.visible && ctx.equip_misc->make.kind != MakeList::Kind::produce) {
            forge_.panel.place.visible = false;
        }
    }
    follow_server(ctx, now_ms);
    if (bag_test_ && ctx.inventory) {
        for (const auto& [index, item] : *ctx.inventory) {
            if (item.item_id == bag_test_ && !item.wear_state) {
                bag_double_click(index, ctx);
                break;
            }
        }
        bag_test_ = 0;
    }

    // The slot machine stands in for the capture window's try / result steps.
    if (auto* c = ctx.companions) {
        using Capture = CompanionData::Capture;
        if (c->capture == Capture::ready && slot_.stage() == SlotMachine::Stage::hidden && slot_.load(ctx.read_file)) {
            slot_.show(now_ms);
        }
        if ((c->capture == Capture::success || c->capture == Capture::failure) &&
            slot_.stage() == SlotMachine::Stage::waiting) {
            slot_.set_result(c->capture == Capture::success, now_ms);
        }
        if ((c->capture == Capture::none || c->capture == Capture::picking) &&
            slot_.stage() == SlotMachine::Stage::waiting) {
            slot_.hide(); // cancelled
        }
        if (slot_.update(now_ms)) {
            c->capture = Capture::none;
            ++c->capture_version;
        }
    }

    for (const int id : order_) {
        auto* p = panel(id);
        if (!p || !p->place.visible) continue;
        if (id == info_id) info_.refresh(ctx, db);
        else if (id == airship_id) airship_.refresh(ctx, db.airship_items.empty() ? std::vector<std::uint32_t>{6909, 25464}
                                                                                 : db.airship_items);
        else if (id == forge_id) forge_.refresh(ctx, db);
        else if (auto* b = box(id)) b->refresh(ctx.text);
        if (p->width()) put(p->image(), std::round(p->place.x), std::round(p->place.y));
    }
    if (prompt_.panel.place.visible) {
        prompt_.refresh(ctx.text, screen_w_, screen_h_);
        put(prompt_.panel.image(), std::round(prompt_.panel.place.x), std::round(prompt_.panel.place.y));
    }
    // Notices on top (appended last there). The map name is not: see draw_under.
    const bool announcing = announce_.visible(now_ms);
    if (obtain_.visible(now_ms)) {
        // Both at the top there (40 / 50 px, overlapping); here the box
        // moves below a visible announcement.
        const float y = announcing ? AnnounceBar::y + float(announce_.image().image.height) + 4 : ObtainBox::y;
        put(obtain_.image(), obtain_.x(screen_w_), y);
    }
    if (announcing) put(announce_.image(), announce_.x(screen_w_), AnnounceBar::y);
    if (const auto* frame = slot_.frame(now_ms)) put(*frame, SlotMachine::left(screen_w_), SlotMachine::top(screen_h_));
}

void PartialsWindows::draw_under(const WindowContext& ctx, double now_ms,
                                 const std::function<void(const ro::RasterImage&, float, float)>& put) {
    // final-polish: MapName.js is a GUIComponent with z-index 50 that never
    // takes focus, appended in MapEngine.js onMapLoaded before ChatBox,
    // BasicInfo, Inventory and the rest; a window opened or clicked later
    // gets a higher z-index (GUIComponent.js focus), so the banner stays
    // under the windows.
    if (ctx.equip_misc && ctx.equip_misc->screen_w > 0) screen_w_ = ctx.equip_misc->screen_w;
    if (const auto* banner = map_name_.image(ctx.text, now_ms)) {
        put(*banner, float((screen_w_ - MapNameBanner::width) / 2), MapNameBanner::y);
    }
}

bool PartialsWindows::knows(const std::string& name) const {
    const auto word = name.substr(0, name.find(' '));
    return names().contains(word) || word == "whisper" || word == "slot";
}

std::optional<std::array<float, 2>> PartialsWindows::centre_of(const std::string& name, int action, int arg) const {
    if (name == "slot") {
        if (slot_.stage() == SlotMachine::Stage::hidden) return std::nullopt;
        return std::array<float, 2>{SlotMachine::left(screen_w_) + 135, SlotMachine::top(screen_h_) + 130};
    }
    const ui::Panel* p = nullptr;
    if (name == "whisper") {
        if (boxes_.empty()) return std::nullopt;
        p = &boxes_.back()->panel;
    } else if (const auto found = names().find(name); found != names().end()) {
        p = panel(found->second);
    }
    if (!p || !p->place.visible) return std::nullopt;
    return p->centre_of(action, arg);
}

void PartialsWindows::open(const std::string& what) {
    std::stringstream in(what);
    std::string name, arg;
    in >> name;
    std::getline(in, arg);
    arg.erase(0, arg.find_first_not_of(' '));
    std::string reply;
    if (name == "iteminfo") command("/iteminfo " + arg, "", reply);
    else if (name == "whisper") command("/w " + arg, "", reply);
    else if (name == "airship") command("/airship " + arg, "", reply);
    if (!reply.empty()) std::cerr << "ui-test: " << reply << '\n';
}

bool PartialsWindows::bag_drop(std::uint16_t index, float x, float y, const WindowContext& ctx) {
    if (!contains(x, y)) return false;
    // MakeItemSelection.js onDrop: the material goes in (addMaterial).
    if (forge_.panel.contains(x, y)) bag_double_click(index, ctx);
    return true;
}
