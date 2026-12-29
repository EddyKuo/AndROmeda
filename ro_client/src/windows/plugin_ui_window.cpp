#include "windows/plugin_ui_window.hpp"

#include "plugins/attach_host.hpp"
#include "plugins/plugin_permissions.hpp"
#include "ui/minimap_column.hpp"

#include <algorithm>
#include <cctype>
#include <cmath>
#include <sstream>

using client::control::Json;
using client::game_api::PluginRow;

namespace {

constexpr int manager_w = 460, list_rows = 4, list_h = 24, permission_rows = 9, permission_h = 22;
constexpr int panel_w = 320, panel_body = 380, control_h = 22;
// A question opens by itself and moves what is below it, both when the plugin likes: a click that was meant for
// something else must not become a yes.
constexpr double read_ms = 500;
constexpr std::size_t max_pieces = 512, max_text = 4000, max_columns = 8, max_controls = 64, max_options = 64;
constexpr ro::Rgba stop_face{150, 50, 60, 255}, awaiting_face{84, 66, 28, 255};

struct StateLook {
    const char* name;
    const char* label;
    ro::Rgba color;
};
constexpr StateLook states[]{
    {"Disabled", "未啟動", ui::dim},   {"Spawning", "啟動中", ui::gold},   {"Handshaking", "連線中", ui::gold},
    {"Waiting", "等待連線", ui::gold}, {"Active", "執行中", ui::good},    {"Paused", "已暫停", ui::gold},     {"Quiescing", "停止中", ui::gold},
    {"Stopped", "已停止", ui::dim},    {"Faulted", "發生錯誤", ui::warn},  {"Invalid", "無法載入", ui::warn},
};
std::pair<std::string, ro::Rgba> state_look(const PluginRow& row) {
    for (const auto& look : states) {
        if (row.state == look.name) return {look.label, look.color};
    }
    return {row.state, ui::dim};
}
bool running(const PluginRow& row) { return row.state == "Spawning" || row.state == "Handshaking" || row.state == "Waiting" || row.state == "Active" || row.state == "Paused"; }
bool plays(const PluginRow& row) { return row.state == "Active" && row.mode == "active"; }

ro::Rgba tone_color(const std::string& tone) {
    if (tone == "good") return ui::good;
    if (tone == "warn") return ui::gold;
    if (tone == "bad") return ui::warn;
    if (tone == "dim") return ui::dim;
    return ui::white;
}

// Text of a plugin: one line without control characters, or with its line breaks.
std::string clean(const std::string& text, bool lines = false) {
    std::string out;
    for (const char c : text.substr(0, max_text)) {
        const bool control = static_cast<unsigned char>(c) < 0x20 || c == 0x7f;
        out += lines && c == '\n' ? '\n' : control ? ' ' : c;
    }
    while (!out.empty() && (static_cast<unsigned char>(out.back()) & 0xc0) == 0x80 && text.size() > max_text) out.pop_back();
    return out;
}

std::string shown(const Json& value) {
    if (value.is_string()) return clean(value.as_string());
    if (value.is_null()) return "—"; // unknown is never shown as 0
    if (value.is_bool()) return value.as_bool() ? "是" : "否";
    return clean(value.dump());
}

std::string fit(const TextRenderer& text, const std::string& value, int width, float size = 13) {
    if (text.measure(value, size) <= width) return value;
    std::string out;
    for (std::size_t at = 0; at < value.size();) {
        std::size_t n = 1;
        while (at + n < value.size() && (static_cast<unsigned char>(value[at + n]) & 0xc0) == 0x80) ++n;
        const auto longer = out + value.substr(at, n);
        if (text.measure(longer + "…", size) > width) break;
        out = longer, at += n;
    }
    return out + "…";
}

std::string lower(std::string text) {
    std::ranges::transform(text, text.begin(), [](unsigned char c) { return char(std::tolower(c)); });
    return text;
}

constexpr std::array<const char*, 3> limit_labels{"每次最多花費", "全部最多花費", "至少保留"};

// "/agent" belongs to "ro-agent" (inference: a plugin's command is only known once it has registered it).
bool named(const PluginRow& row, const std::string& command) {
    const auto dash = row.id.rfind('-');
    return command == row.id || (dash != std::string::npos && command == row.id.substr(dash + 1));
}

} // namespace

const PluginRow* PluginUi::row(const std::string& id) const {
    const auto found = std::ranges::find(rows_, id, &PluginRow::id);
    return found == rows_.end() ? nullptr : &*found;
}

// --- the host ----------------------------------------------------------------

void PluginUi::read_host(double now_ms) {
    if (now_ms < next_read_ms_ && next_read_ms_ - now_ms <= 100) return;
    next_read_ms_ = now_ms + 100;
    rows_ = host_->plugins();
    limits_ = host_->limits();
    source_ = clean(host_->settings_source());
    if (!selected() && !rows_.empty()) selected_ = rows_.front().id, list_scroll_ = 0;
    if (!typed_edited_) typed_ = {std::to_string(limits_.max_per_purchase), std::to_string(limits_.max_total), std::to_string(limits_.min_zeny_left)};
    dirty_ = true;
    marks_ = client::plugins::read_marks(host_->overlay());

    // A plugin asks to play by itself: the window comes up once for each question. Closed by mistake, it comes back
    // when the player starts the plugin again, which asks the same under another ID.
    std::map<std::string, std::pair<std::string, std::string>> awaiting;
    for (const auto& row : rows_) {
        if (row.awaiting.empty()) continue;
        const std::pair question{row.asked_id, row.awaiting};
        awaiting[row.id] = question;
        if (const auto seen = awaiting_seen_.find(row.id); seen == awaiting_seen_.end() || seen->second != question) {
            selected_ = row.id, manager_.place.visible = true;
            raise({});
        }
    }
    awaiting_seen_ = std::move(awaiting);
    if (panel_only() && awaiting_seen_.empty()) manager_.place.visible = false; // there is only the question

    for (auto& [key, window] : panels_) window.live = false;
    auto shown_now = host_->panels();
    if (panel_only()) {
        for (const auto& row : rows_) {
            if (std::ranges::find(shown_now, row.id, &client::game_api::Panel::plugin_id) != shown_now.end()) continue;
            client::game_api::Panel stand_in;
            stand_in.plugin_id = row.id, stand_in.title = row.name;
            shown_now.push_back(std::move(stand_in));
        }
    }
    for (auto& data : shown_now) {
        const PanelKey key{data.plugin_id, data.panel_id};
        const bool fresh = !panels_.contains(key);
        auto& window = panels_[key];
        window.live = true;
        if (fresh) {
            const float step = float((panels_.size() - 1) % 6 * 26);
            window.panel.place = {true, 24 + step, 150 + step};
            for (const auto& [old, gone] : panels_) { // the panel and what stands in for it take each other's place
                if (panel_only() && old.first == key.first && old != key && !gone.live) window.panel.place = gone.panel.place;
            }
            order_.insert(order_.begin(), key); // under the 外掛 window
        } else if (window.data.revision == data.revision && window.data.title == data.title &&
                   window.data.controls.dump() == data.controls.dump()) {
            continue;
        }
        std::map<std::string, std::string> chosen;
        for (const auto& control : window.controls) chosen[control.id] = control.value;
        window.controls.clear();
        for (const auto& item : data.controls.as_array()) {
            if (window.controls.size() >= max_controls) break;
            PanelControl control{item["id"].as_string(), item["type"].as_string(), clean(item["label"].as_string()), {}, {}};
            for (const auto& option : item["options"].as_array()) {
                if (control.options.size() < max_options) control.options.push_back(clean(option.as_string()));
            }
            if (item.has("value")) control.value = item["value"].is_bool() ? (item["value"].as_bool() ? "true" : "false") : item["value"].as_string();
            else control.value = chosen[control.id];
            window.controls.push_back(std::move(control));
        }
        if (window.expanded >= int(window.controls.size())) window.expanded = -1;
        window.data = std::move(data);
        window.pieces.clear();
        window.dirty = true;
    }
    std::erase_if(panels_, [](const auto& entry) { return !entry.second.live; });
    for (auto& [key, window] : panels_) {
        const auto* owner = row(key.first);
        auto strip = panel_only() && owner ? strip_of(*owner, key.second.empty()) : Strip{};
        if (strip != window.strip) window.strip = std::move(strip), window.strip_ms = now_ms, window.dirty = true;
        // Something went wrong: said once, also when the player had put the panel away.
        if (panel_only() && owner && !owner->last_error.empty() && owner->last_error != told_error_) window.panel.place.visible = true;
    }
    if (panel_only() && selected()) told_error_ = selected()->last_error;
    std::erase_if(order_, [&](const PanelKey& key) { return !key.first.empty() && !panels_.contains(key); });
}

// --- chat commands and keys -----------------------------------------------------

bool PluginUi::command(const std::string& line, std::string& reply) {
    if (line.size() < 2 || line[0] != '/') return false;
    std::istringstream words(line.substr(1));
    std::string name, verb, id, extra;
    words >> name >> verb >> id >> extra;
    name = lower(name), verb = lower(verb);
    if (name != "plugin") {
        if (!host_) return false;
        const auto rows = host_->plugins();
        const auto owner = std::ranges::find_if(rows, [&](const PluginRow& row) { return named(row, name); });
        const bool known = owner != rows.end();
        if (known && verb == "start") resume_for(&*owner);
        // Nobody would hear it: said here, and not left to the player to wonder.
        const bool deaf = known && panel_only() && owner->state != "Active" && owner->state != "Paused";
        if (!deaf && host_->local_command(line)) return true;
        if (!known) return false;
        // A command of an installed plugin that is not running must not be said aloud in the chat.
        if (panel_only()) show_panels_of(owner->id);
        reply = "外掛「" + owner->name + "」沒有在執行，" + (panel_only() ? "原因在它的面板上。" : "輸入 /plugin 開啟外掛視窗。");
        return true;
    }
    if (!host_) {
        reply = "沒有外掛。外掛放在遊戲程式旁的 plugins 資料夾，重新開啟遊戲後才會出現。";
        return true;
    }
    rows_ = host_->plugins();
    source_ = clean(host_->settings_source());
    if (panel_only() && (verb.empty() || verb == "panel")) {
        toggle();
    } else if (verb.empty()) {
        manager_.place.visible = !manager_.place.visible;
        if (manager_.place.visible) raise({});
        else field_ = -1;
        dirty_ = true;
    } else if (verb == "list") {
        reply = rows_.empty() ? "沒有安裝外掛。" : "外掛：";
        for (std::size_t i = 0; i < rows_.size(); ++i) reply += (i ? "、" : "") + rows_[i].id + "（" + state_look(rows_[i]).first + "）";
    } else if (verb == "stop" && id.empty()) {
        host_->emergency_stop();
        reply = "已停止所有外掛的操作。";
    } else if (verb == "panel") {
        for (const auto& row : rows_) show_panels_of(row.id);
    } else if (verb == "start" || verb == "stop" || verb == "pause" || verb == "restart" || verb == "attach") {
        if (id.empty() && rows_.size() == 1) id = rows_.front().id;
        const auto* target = row(id);
        if (!extra.empty() || !target) {
            reply = id.empty() ? "請寫外掛名稱：/plugin " + verb + " 名稱" : "沒有「" + id + "」這個外掛。";
        } else if (target->state == "Invalid") {
            reply = "外掛「" + target->name + "」無法載入：" + target->last_error;
        } else if ((verb == "stop" || verb == "restart") && held_from_program(id)) {
            // The pause would be gone with it, and the next start undo it. /plugin stop alone stays open to everybody.
            reply = std::exchange(warning_, {});
        } else {
            if (verb == "pause") host_->pause(id);
            if (verb == "stop" || verb == "restart") host_->stop(id);
            if (verb == "start" && !start_plugin(id)) reply = std::exchange(warning_, {});
            if (auto* host = dynamic_cast<client::plugins::AttachHost*>(host_); verb == "attach" && host) host->offer_attach(id);
            if (verb == "restart") host_->start(id);
        }
    } else {
        reply = "用法：/plugin list 列出｜start 名稱 啟動｜pause 名稱 暫停｜restart 名稱 重新啟動｜stop 名稱 停止｜attach 名稱 等它接上｜panel 面板";
    }
    changed();
    return true;
}

bool PluginUi::key(SDL_Keycode key) {
    if (!host_) return false;
    if (field_ >= 0) {
        auto& value = typed_[std::size_t(field_)];
        if (key == SDLK_BACKSPACE) {
            if (!value.empty()) value.pop_back(), typed_edited_ = true;
        } else if (key == SDLK_TAB) {
            field_ = (field_ + 1) % int(typed_.size());
        } else if (key == SDLK_RETURN || key == SDLK_KP_ENTER) {
            save_limits();
        } else if (key == SDLK_ESCAPE) {
            field_ = -1, typed_edited_ = false;
            changed();
        }
        dirty_ = true;
        return true;
    }
    // A plugin's panel stays: Escape is pressed all the time while playing, and the panel shows what the plugin does.
    if (key != SDLK_ESCAPE || !manager_.place.visible) return false;
    manager_.place.visible = false;
    return true;
}

void PluginUi::text_input(const std::string& utf8) {
    if (field_ < 0) return;
    auto& value = typed_[std::size_t(field_)];
    for (const char c : utf8) {
        if (c < '0' || c > '9' || value.size() >= 13) continue;
        if (value == "0") value.clear();
        value += c, typed_edited_ = true;
    }
    dirty_ = true;
}

bool PluginUi::held_from_program(const std::string& id) {
    const auto* target = row(id);
    if (!panel_only() || !scripted_ || !target || target->state != "Paused") return false;
    warning_ = "這一步要玩家自己按";
    return true;
}

bool PluginUi::start_plugin(const std::string& id) {
    if (held_from_program(id)) return false;
    if (auto* host = dynamic_cast<client::plugins::AttachHost*>(host_)) host->start_own(id);
    else host_->start(id);
    return true;
}

void PluginUi::resume_for(const PluginRow* row) {
    if (row && row->state == "Paused" && !scripted_) start_plugin(std::string(row->id));
}

void PluginUi::toggle() {
    const bool question = !awaiting_seen_.empty();
    const bool all = (!question || manager_.place.visible) && std::ranges::all_of(panels_, [](const auto& entry) { return entry.second.panel.place.visible; });
    for (auto& [key, window] : panels_) window.panel.place.visible = !all, window.dirty = true;
    manager_.place.visible = question && !all;
    if (question) raise({});
    dirty_ = true;
}

bool PluginUi::may_grant() {
    if (scripted_) {
        warning_ = "這一步要玩家自己按";
        return false;
    }
    if (now_ms_ - asked_ms_ < read_ms) {
        warning_ = "畫面剛更新，請看過再按一次";
        return false;
    }
    return true;
}

void PluginUi::save_limits() {
    if (!may_grant()) return changed();
    const auto number = [&](int i) { return typed_[std::size_t(i)].empty() ? 0 : std::stoll(typed_[std::size_t(i)]); };
    if (host_) host_->set_limits({number(0), number(1), number(2)});
    field_ = -1, typed_edited_ = false, note_ = "已儲存，花費重新計算。";
    changed();
}

// --- mouse ---------------------------------------------------------------------

bool PluginUi::windows_contain(float x, float y) const {
    if (!host_) return false;
    return manager_.contains(x, y) ||
           std::ranges::any_of(panels_, [&](const auto& entry) { return entry.second.panel.contains(x, y); });
}

void PluginUi::raise(const PanelKey& key) {
    if (std::erase(order_, key)) order_.push_back(key);
    // No panel, which holds what a plugin likes, covers the question whether it may play.
    if (!key.first.empty() && !awaiting_seen_.empty() && std::erase(order_, PanelKey{})) order_.push_back({});
}

bool PluginUi::mouse_down(float x, float y, const WindowContext&) {
    if (!host_) return false;
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        const auto key = *it;
        const bool manager = key.first.empty();
        auto& panel = manager ? manager_ : panels_.at(key).panel;
        if (!panel.contains(x, y)) continue;
        raise(key);
        const auto hot = panel.hot_at(x, y);
        if (field_ >= 0 && !(manager && hot && hot->action == limit_field)) field_ = -1, dirty_ = true;
        if (!hot) {
            panel.place.start_drag(x, y, panel.width());
        } else if (hot->action == ui::Panel::close) {
            panel.place.visible = false;
        } else if (manager) {
            on_hot(*hot);
        } else {
            on_panel_hot(key, *hot);
        }
        return true;
    }
    if (field_ >= 0) field_ = -1, dirty_ = true;
    return false;
}

bool PluginUi::buttons_mouse_down(float x, float y) {
    if (!host_ || !button_.hot_at(x, y)) return false;
    if (panel_only()) return toggle(), true;
    manager_.place.visible = !manager_.place.visible;
    if (manager_.place.visible) raise({});
    dirty_ = true;
    return true;
}

void PluginUi::mouse_up() {
    manager_.place.dragging = false;
    for (auto& [key, window] : panels_) window.panel.place.dragging = false;
}

void PluginUi::mouse_move(float x, float y, int screen_w, int screen_h) {
    const auto drag = [&](ui::Panel& panel) { panel.place.drag_to(x, y, panel.width(), panel.height(), screen_w, screen_h); };
    if (manager_.place.dragging) drag(manager_);
    for (auto& [key, window] : panels_) {
        if (window.panel.place.dragging) drag(window.panel);
    }
}

bool PluginUi::wheel(float x, float y, float dy) {
    if (!host_) return false;
    const int step = dy > 0 ? -1 : 1;
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        if (it->first.empty()) {
            if (!manager_.contains(x, y)) continue;
            if (y < manager_.place.y + float(ui::title_h + 8 + list_rows * list_h)) list_scroll_ += step;
            else if (tab_ == permission_tab) permission_scroll_ += step;
            dirty_ = true;
            return true;
        }
        auto& window = panels_.at(*it);
        if (!window.panel.contains(x, y)) continue;
        window.scroll += 2 * step, window.dirty = true;
        return true;
    }
    return false;
}

void PluginUi::show_panels_of(const std::string& id) {
    for (auto& [key, window] : panels_) {
        if (key.first == id) window.panel.place.visible = window.dirty = true, raise(key);
    }
}

void PluginUi::on_hot(const ui::Hot& hot) {
    const auto id = selected_;
    warning_.clear();
    if (hot.action != limit_field && hot.action != limit_save) note_.clear();
    if (hot.action != permission) risk_ = hot.action == risk_yes ? risk_ : std::string{};
    switch (hot.action) {
    case select:
        if (hot.arg >= 0 && hot.arg < int(rows_.size())) selected_ = rows_[std::size_t(hot.arg)].id, permission_scroll_ = 0;
        break;
    case tab: tab_ = hot.arg; break;
    case start: start_plugin(id); break;
    case stop:
        if (!held_from_program(id)) host_->stop(id);
        break;
    case pause: host_->pause(id); break;
    case show_panels: show_panels_of(id); break;
    case attach:
        if (auto* host = dynamic_cast<client::plugins::AttachHost*>(host_)) host->offer_attach(id);
        break;
    case emergency: host_->emergency_stop(); break;
    case allow:
        if (!may_grant()) break;
        rows_ = host_->plugins();
        // The plugin may have changed its question since the picture was drawn.
        if (const auto* target = selected(); target && std::array{id, target->asked_id, target->awaiting} == asked_) host_->confirm_active(id, true);
        break;
    case refuse: host_->confirm_active(id, false); break;
    case permission: {
        const auto* target = selected();
        if (!target || hot.arg < 0 || hot.arg >= int(target->wanted_permissions.size())) break;
        const auto& name = target->wanted_permissions[std::size_t(hot.arg)];
        const bool on = std::ranges::find(target->permissions, name) != target->permissions.end();
        risk_.clear();
        if (!on && client::plugins::high_risk(name)) risk_ = name; // asked once more
        else if (on || may_grant()) host_->set_permission(id, name, !on);
        break;
    }
    case risk_yes:
        if (!risk_.empty() && may_grant()) host_->set_permission(id, std::exchange(risk_, {}), true);
        break;
    case read_all:
        if (const auto* target = selected(); target && may_grant()) {
            for (const auto& name : target->wanted_permissions) {
                if (client::plugins::read_only(name)) host_->set_permission(id, name, true);
            }
        }
        break;
    case limit_field:
        if (hot.arg >= 0 && hot.arg < int(typed_.size())) field_ = hot.arg, note_.clear();
        break;
    case limit_save: save_limits(); break;
    case scroll_up: permission_scroll_ -= permission_rows; break;
    case scroll_down: permission_scroll_ += permission_rows; break;
    default: break;
    }
    changed();
}

void PluginUi::on_panel_hot(const PanelKey& key, const ui::Hot& hot) {
    auto& window = panels_.at(key);
    window.dirty = true;
    warning_.clear();
    if (hot.action == start) {
        // The strip pushes the plugin's own buttons down: not what was under the finger before.
        if (window.strip.button == "繼續" && now_ms_ - window.strip_ms < read_ms) warning_ = "畫面剛更新，請看過再按一次";
        else start_plugin(key.first);
        return changed();
    }
    if (hot.action == scroll_up || hot.action == scroll_down) {
        window.scroll += hot.action == scroll_up ? -8 : 8;
        return;
    }
    const auto send = [&](const PanelControl& control, const std::string& value) {
        host_->panel_control(key.first, key.second, control.id, window.data.revision, value);
    };
    if (hot.action == control && hot.arg >= 0 && hot.arg < int(window.controls.size())) {
        auto& pressed = window.controls[std::size_t(hot.arg)];
        if (pressed.type == "select") {
            window.expanded = window.expanded == hot.arg ? -1 : hot.arg;
            window.pieces.clear();
        } else if (pressed.type == "toggle") {
            pressed.value = pressed.value == "true" ? "false" : "true";
            send(pressed, pressed.value);
        } else {
            if (pressed.id == "start") resume_for(row(key.first));
            send(pressed, {});
        }
    } else if (hot.action == option && window.expanded >= 0) {
        auto& chosen = window.controls[std::size_t(window.expanded)];
        if (hot.arg < 0 || hot.arg >= int(chosen.options.size())) return;
        chosen.value = chosen.options[std::size_t(hot.arg)];
        window.expanded = -1;
        window.pieces.clear();
        send(chosen, chosen.value);
    }
}

// --- drawing -------------------------------------------------------------------

void PluginUi::draw_under(const WindowContext& ctx, double now_ms, const Put& put) {
    if (host_ != ctx.plugins) next_read_ms_ = 0;
    host_ = ctx.plugins;
    if (!host_) {
        marks_.clear();
        return;
    }
    now_ms_ = now_ms;
    read_host(now_ms);
    namespace mc = minimap_column;
    const bool lit = std::ranges::any_of(rows_, plays);
    button_.place.x = float(std::max(0, mc::left(screen_w_)));
    button_.place.y = float(mc::slot_y(mc::plugin_slot));
    button_.place.visible = true;
    const std::string label = panel_only() ? "助手" : "外掛";
    if (!button_.width() || lit != button_lit_ || label != button_text_) {
        button_lit_ = lit, button_text_ = label;
        auto& image = button_.begin(ctx.text, mc::button_w, mc::button_h, {}, {});
        ui::fill(image, 0, 0, mc::button_w, mc::button_h, ro::Rgba{0, 0, 0, 0});
        mc::button(button_, ctx.text, 0, 0, label, 1, lit);
    }
    mc::note("plugins", button_.place.x, button_.place.y, lit);
    put(button_.image(), button_.place.x, button_.place.y);
}

void PluginUi::draw(const WindowContext& ctx, const Put& put) {
    if (!host_) return;
    for (const auto& key : order_) {
        if (key.first.empty()) {
            if (!manager_.place.visible) continue;
            if (dirty_ || !manager_.width()) draw_manager(ctx.text), dirty_ = false;
            put(manager_.image(), manager_.place.x, manager_.place.y);
            continue;
        }
        auto& window = panels_.at(key);
        if (!window.panel.place.visible) continue;
        if (window.dirty || !window.panel.width()) draw_panel(ctx.text, window), window.dirty = false;
        put(window.panel.image(), window.panel.place.x, window.panel.place.y);
    }
}

void PluginUi::draw_manager(const TextRenderer& text) {
    const ui::Opaque opaque;
    const auto* now = selected();
    std::array<std::string, 3> asks;
    if (now && !now->awaiting.empty()) asks = {now->id, now->asked_id, now->awaiting};
    if (asks != asked_) asked_ = std::move(asks), asked_ms_ = now_ms_;
    std::vector<std::string> question;
    if (now && !now->awaiting.empty()) {
        question = ui::Panel::wrap(text, clean(now->awaiting, true), manager_w - 40);
        if (question.size() > 10) question.resize(10), question.back() = "…";
    }
    if (panel_only()) return now ? draw_question(text, *now, question) : void();
    const int list_y = ui::title_h + 8, question_y = list_y + list_rows * list_h + 8;
    const int question_h = question.empty() ? 0 : 26 + int(question.size()) * 18 + 36;
    const int tabs_y = question_y + (question_h ? question_h + 8 : 0), body_y = tabs_y + 30;
    const int h = body_y + (permission_rows + 1) * permission_h + 12 + 40;
    manager_.begin(text, manager_w, h, "外掛", "/plugin");
    auto& out = manager_.canvas();

    // The list.
    list_scroll_ = std::clamp(list_scroll_, 0, std::max(0, int(rows_.size()) - list_rows));
    ui::fill(out, ui::pad, list_y, manager_w - 2 * ui::pad, list_rows * list_h, ui::slot_bg);
    if (rows_.empty()) manager_.label(text, ui::pad + 8, list_y + 4, "沒有安裝外掛");
    for (int i = 0; i < list_rows && i + list_scroll_ < int(rows_.size()); ++i) {
        const int index = i + list_scroll_, y = list_y + i * list_h;
        const auto& row = rows_[std::size_t(index)];
        if (row.id == selected_) ui::fill(out, ui::pad, y, manager_w - 2 * ui::pad, list_h, ui::row_on);
        const auto [label, color] = state_look(row);
        manager_.label(text, ui::pad + 8, y + 4, fit(text, clean(row.name) + (row.version.empty() ? "" : "　" + row.version), 280), ui::white);
        manager_.label_right(text, manager_w - ui::pad - 8, y + 4, (row.awaiting.empty() ? "" : "等你回答　") + label, row.awaiting.empty() ? color : ui::gold);
        manager_.area(ui::pad, y, manager_w - 2 * ui::pad, list_h, select, index);
    }

    if (question_h) {
        ui::fill(out, ui::pad, question_y, manager_w - 2 * ui::pad, question_h, awaiting_face);
        ui::frame(out, ui::pad, question_y, manager_w - 2 * ui::pad, question_h, ui::gold);
        manager_.label(text, 20, question_y + 5, fit(text, "「" + clean(now->name) + "」要自動操作你的角色", manager_w - 40), ui::gold, 14);
        for (std::size_t i = 0; i < question.size(); ++i) manager_.label(text, 20, question_y + 26 + int(i) * 18, question[i], ui::white);
        manager_.button(text, manager_w / 2 - 128, question_y + question_h - 32, 120, 24, "允許", allow);
        manager_.button(text, manager_w / 2 + 8, question_y + question_h - 32, 120, 24, "拒絕", refuse);
    }

    constexpr std::array<const char*, 3> tabs{"狀態", "權限", "花費上限"};
    for (int i = 0; i < int(tabs.size()); ++i) manager_.button(text, ui::pad + i * 94, tabs_y, 90, 22, tabs[std::size_t(i)], tab, i, true, i == tab_);
    if (tab_ == limit_tab) draw_limits(text, body_y);
    else if (now && tab_ == permission_tab) draw_permissions(text, *now, body_y);
    else if (now) draw_status(text, *now, body_y);

    // Always in reach, whatever the tab.
    const int stop_y = h - 36;
    ui::fill(out, ui::pad, stop_y, 140, 26, stop_face);
    ui::frame(out, ui::pad, stop_y, 140, 26, ui::warn);
    ui::text_at(out, text.render("緊急停止", 14, ui::white), ui::pad + 70, stop_y + 22);
    manager_.area(ui::pad, stop_y, 140, 26, emergency);
    if (!warning_.empty()) manager_.label(text, ui::pad + 150, stop_y + 6, warning_, ui::warn);
    else if (const auto hint = ui::filter_hint("Ctrl + Shift + F12"); !hint.empty()) manager_.label(text, ui::pad + 150, stop_y + 6, hint + "　停下所有外掛");
}

void PluginUi::draw_question(const TextRenderer& text, const PluginRow& row, const std::vector<std::string>& question) {
    const int h = ui::title_h + 8 + 24 + int(question.size()) * 18 + (warning_.empty() ? 0 : 20) + 44;
    manager_.begin(text, manager_w, h, fit(text, clean(row.name), 300), {});
    int y = ui::title_h + 8;
    manager_.label(text, 16, y, fit(text, "「" + clean(row.name) + "」要自動操作你的角色", manager_w - 32, 14), ui::gold, 14), y += 24;
    for (const auto& line : question) manager_.label(text, 16, y, line, ui::white), y += 18;
    if (!warning_.empty()) manager_.label(text, 16, y, warning_, ui::warn);
    manager_.button(text, manager_w / 2 - 128, h - 36, 120, 24, "允許", allow);
    manager_.button(text, manager_w / 2 + 8, h - 36, 120, 24, "拒絕", refuse);
}

PluginUi::Strip PluginUi::strip_of(const PluginRow& row, bool stands_in) {
    const bool paused = row.state == "Paused";
    if (!paused && !stands_in) return {};
    Strip out{state_look(row).first, {}};
    if (row.state == "Waiting") out.text += "：請開啟外掛程式";
    if (!row.last_error.empty()) out.text += "\n" + clean(row.last_error, true);
    else if (paused) out.text += "，不會操作角色";
    if (paused) out.button = "繼續";
    else if (!running(row) && row.state != "Quiescing" && row.state != "Invalid") out.button = "開始";
    return out;
}

void PluginUi::draw_status(const TextRenderer& text, const PluginRow& row, int y) {
    const auto line = [&](const char* name, const std::string& value, ro::Rgba color) {
        manager_.label(text, 16, y, name);
        manager_.label(text, 110, y, fit(text, value, manager_w - 126), color);
        y += 22;
    };
    const auto [label, color] = state_look(row);
    line("狀態", row.state == "Waiting" ? label + "：請開啟外掛程式（ro-agent：開 start-agent.cmd，會自己接上）" : label, color);
    if (row.state != "Invalid") {
        line("模式", row.mode == "active" ? "自動操作" : "只觀察，不操作", row.mode == "active" ? ui::gold : ui::white);
        line("角色控制權", row.controls ? "在這個外掛手上" : "在你手上", row.controls ? ui::gold : ui::white);
        line("進行中的動作", std::to_string(row.pending), ui::white);
    }
    if (!row.last_error.empty()) {
        auto lines = ui::Panel::wrap(text, clean(row.last_error, true), manager_w - 32);
        if (lines.size() > 4) lines.resize(4), lines.back() += "…";
        for (const auto& piece : lines) manager_.label(text, 16, y, piece, ui::warn), y += 18;
    }
    if (row.state == "Invalid") return;
    const int buttons_y = manager_.canvas().height ? int(manager_.height()) - 72 : y;
    const bool has_panel = std::ranges::any_of(panels_, [&](const auto& entry) { return entry.first.first == row.id; });
    if (dynamic_cast<const client::plugins::AttachHost*>(host_)) {
        manager_.button(text, ui::pad, buttons_y - 30, 206, 24, "等待另外啟動的外掛程式連線", attach, 0, !running(row));
    }
    manager_.button(text, ui::pad, buttons_y, 100, 24, row.state == "Paused" ? "繼續" : "開始", start, 0, !running(row) || row.state == "Paused");
    manager_.button(text, ui::pad + 106, buttons_y, 100, 24, "暫停", pause, 0, row.state == "Active");
    manager_.button(text, ui::pad + 212, buttons_y, 100, 24, "停止", stop, 0, running(row));
    manager_.button(text, ui::pad + 318, buttons_y, 100, 24, "外掛面板", show_panels, 0, has_panel);
}

void PluginUi::draw_permissions(const TextRenderer& text, const PluginRow& row, int y) {
    const auto& names = row.wanted_permissions;
    if (names.empty()) return manager_.label(text, 16, y, "這個外掛沒有要求權限");
    if (!risk_.empty()) {
        const auto lines = ui::Panel::wrap(text, "「" + client::plugins::permission_label(risk_) + "」是高風險權限，做了無法復原。確定允許？", manager_w - 32);
        for (const auto& piece : lines) manager_.label(text, 16, y, piece, ui::warn), y += 20;
        manager_.button(text, 16, y + 6, 100, 24, "確定允許", risk_yes);
        manager_.button(text, 124, y + 6, 100, 24, "取消", risk_no);
        return;
    }
    permission_scroll_ = std::clamp(permission_scroll_, 0, std::max(0, int(names.size()) - permission_rows));
    auto& out = manager_.canvas();
    for (int i = 0; i < permission_rows && i + permission_scroll_ < int(names.size()); ++i) {
        const int index = i + permission_scroll_, top = y + i * permission_h;
        const auto& name = names[std::size_t(index)];
        const bool on = std::ranges::find(row.permissions, name) != row.permissions.end(), risky = client::plugins::high_risk(name);
        ui::fill(out, 18, top + 5, 13, 13, ui::field_bg);
        ui::frame(out, 18, top + 5, 13, 13, ui::slot_edge);
        if (on) ui::fill(out, 21, top + 8, 7, 7, ui::gold);
        manager_.label(text, 40, top + 2, client::plugins::permission_label(name) + (risky ? "（高風險）" : ""), risky ? ui::warn : ui::white);
        manager_.area(ui::pad, top, manager_w - 48, permission_h, permission, index);
    }
    if (int(names.size()) > permission_rows) {
        manager_.button(text, manager_w - 32, y, 22, 22, "▲", scroll_up, 0, permission_scroll_ > 0);
        manager_.button(text, manager_w - 32, y + (permission_rows - 1) * permission_h, 22, 22, "▼", scroll_down, 0,
                        permission_scroll_ + permission_rows < int(names.size()));
    }
    const bool reads_left = std::ranges::any_of(names, [&](const std::string& name) {
        return client::plugins::read_only(name) && std::ranges::find(row.permissions, name) == row.permissions.end();
    });
    manager_.button(text, 16, y + permission_rows * permission_h + 2, 150, 22, "允許全部讀取權限", read_all, 0, reads_left);
}

void PluginUi::draw_limits(const TextRenderer& text, int y) {
    for (const auto& line : ui::Panel::wrap(text, "所有外掛共用的花費上限（Zeny），買東西、修理和付費傳送都算在內。0 表示不能花錢。", manager_w - 32)) {
        manager_.label(text, 16, y, line), y += 18;
    }
    y += 8;
    for (int i = 0; i < int(typed_.size()); ++i) {
        manager_.label(text, 16, y + 2, limit_labels[std::size_t(i)], ui::white);
        manager_.field(text, 130, y, 150, typed_[std::size_t(i)], field_ == i, limit_field, i);
        y += 28;
    }
    if (const auto* chosen = selected()) {
        const auto left = std::max<std::int64_t>(0, limits_.max_total - chosen->spent);
        manager_.label(text, 16, y + 62, "這隻角色已花費 " + std::to_string(chosen->spent) + "，還能花 " + std::to_string(left));
    }
    manager_.button(text, 130, y + 4, 100, 24, "儲存", limit_save, 0, typed_edited_);
    manager_.label(text, 16, y + 38, typed_edited_ ? "還沒儲存" : note_, typed_edited_ ? ui::gold : ui::good);
}

int PluginUi::Piece::height() const {
    switch (kind) {
    case Kind::bar: return 30;
    case Kind::controls: return control_h + 6;
    case Kind::options: return control_h;
    default: return 19;
    }
}

void PluginUi::lay_out(const TextRenderer& text, PanelWindow& window) const {
    auto& pieces = window.pieces;
    pieces.clear();
    std::vector<bool> placed(window.controls.size());
    const auto width_of = [&](const PanelControl& c) {
        const auto shown_label = c.type == "select" ? c.label + "：" + (c.value.empty() ? "—" : c.value) : c.label;
        return std::clamp(text.measure(shown_label, 12) + (c.type == "button" ? 20 : 34), 48, panel_w - 40);
    };
    // Controls next to each other as far as they fit; an open list below its select.
    const auto add_controls = [&](const std::vector<int>& list) {
        int used = 0;
        std::optional<std::size_t> line;
        for (const int index : list) {
            placed[std::size_t(index)] = true;
            const int w = width_of(window.controls[std::size_t(index)]);
            if (!line || used + w > panel_w - 40) {
                pieces.push_back({Piece::Kind::controls, {}, {}, {}});
                line = pieces.size() - 1, used = 0;
            }
            pieces[*line].controls.push_back(index);
            used += w + 6;
            if (window.expanded != index) continue;
            const auto& options = window.controls[std::size_t(index)].options;
            for (int i = 0; i < int(options.size()); ++i) {
                Piece piece{Piece::Kind::options, options[std::size_t(i)], {}, {}};
                piece.controls = {i};
                pieces.push_back(std::move(piece));
            }
            line.reset();
        }
    };
    for (const auto& row : window.data.rows.as_array()) {
        if (pieces.size() >= max_pieces) break;
        const auto& type = row["type"].as_string();
        const auto& tone = row["tone"].as_string();
        if (type == "text") {
            for (auto& line : ui::Panel::wrap(text, clean(row["text"].as_string(), true), panel_w - 40)) {
                if (pieces.size() < max_pieces) pieces.push_back({Piece::Kind::text, std::move(line), {}, tone});
            }
        } else if (type == "pair") {
            pieces.push_back({Piece::Kind::pair, clean(row["label"].as_string()), shown(row["value"]), tone});
        } else if (type == "bar") {
            Piece piece{Piece::Kind::bar, clean(row["label"].as_string()), shown(row["value"]) + " / " + shown(row["max"]), tone};
            piece.value = row["value"].as_number(), piece.max = row["max"].as_number();
            pieces.push_back(std::move(piece));
        } else if (type == "table") {
            const auto add = [&](const Json& cells, bool header) {
                Piece piece{Piece::Kind::cells, {}, {}, tone};
                piece.header = header;
                for (const auto& cell : cells.as_array()) {
                    if (piece.cells.size() < max_columns) piece.cells.push_back(shown(cell));
                }
                if (!piece.cells.empty() && pieces.size() < max_pieces) pieces.push_back(std::move(piece));
            };
            add(row["columns"], true);
            for (const auto& cells : row["rows"].as_array()) add(cells, false);
        } else if (type == "controls") {
            std::vector<int> list;
            for (const auto& id : row["ids"].as_array()) {
                const auto found = std::ranges::find(window.controls, id.as_string(), &PanelControl::id);
                if (found != window.controls.end() && !placed[std::size_t(found - window.controls.begin())]) list.push_back(int(found - window.controls.begin()));
            }
            add_controls(list);
        }
    }
    // Controls no row places stand at the end: a registered button is never lost.
    std::vector<int> rest;
    for (int i = 0; i < int(placed.size()); ++i) {
        if (!placed[std::size_t(i)]) rest.push_back(i);
    }
    add_controls(rest);
}

void PluginUi::draw_panel(const TextRenderer& text, PanelWindow& window) const {
    if (window.pieces.empty()) lay_out(text, window);
    const auto& pieces = window.pieces;
    const bool stands_in = window.data.panel_id.empty();
    std::vector<std::string> said;
    if (!window.strip.text.empty()) said = ui::Panel::wrap(text, window.strip.text + (warning_.empty() ? "" : "\n" + warning_), panel_w - 40);
    if (said.size() > 6) said.resize(6), said.back() += "…";
    const int strip_h = said.empty() ? 0 : 12 + int(said.size()) * 18 + (window.strip.button.empty() ? 0 : 30);
    const int top = ui::title_h + 8 + (strip_h && !stands_in ? strip_h + 8 : strip_h);
    int total = 0;
    for (const auto& piece : pieces) total += piece.height();
    const int body = stands_in ? 0 : std::clamp(total, 24, panel_body - strip_h);
    // The last position from which everything below still fills the window.
    int last = int(pieces.size());
    for (int room = body; last > 0 && room >= pieces[std::size_t(last - 1)].height(); --last) room -= pieces[std::size_t(last - 1)].height();
    window.scroll = std::clamp(window.scroll, 0, last);
    auto& panel = window.panel;
    const auto* owner = row(window.data.plugin_id);
    panel.begin(text, panel_w, top + body + 8, fit(text, clean(window.data.title), 170), fit(text, owner ? clean(owner->name) : window.data.plugin_id, 90, 12));
    auto& out = panel.canvas();
    if (strip_h) {
        const int left = ui::pad, y = ui::title_h + 8;
        ui::fill(out, left, y, panel_w - 2 * left, strip_h, awaiting_face);
        ui::frame(out, left, y, panel_w - 2 * left, strip_h, ui::gold);
        for (std::size_t i = 0; i < said.size(); ++i) panel.label(text, left + 8, y + 6 + int(i) * 18, said[i], i ? ui::white : ui::gold);
        if (!window.strip.button.empty()) panel.button(text, left + 8, y + strip_h - 30, 100, 24, window.strip.button, start);
    }
    if (pieces.empty() && !stands_in) panel.label(text, 12, top + 2, "（還沒有內容）");
    const int right = panel_w - 28;
    int y = top;
    for (std::size_t i = std::size_t(window.scroll); i < pieces.size() && y + pieces[i].height() <= top + body; ++i) {
        const auto& piece = pieces[i];
        const auto color = tone_color(piece.tone);
        switch (piece.kind) {
        case Piece::Kind::text: panel.label(text, 12, y, piece.left, color); break;
        case Piece::Kind::pair: {
            const auto value = fit(text, piece.right, 180);
            panel.label(text, 12, y, fit(text, piece.left, right - 24 - text.measure(value, 13)));
            panel.label_right(text, right, y, value, color);
            break;
        }
        case Piece::Kind::bar: {
            panel.label(text, 12, y, fit(text, piece.left, 130), ui::dim, 12);
            panel.label_right(text, right, y, fit(text, piece.right, 130, 12), ui::white, 12);
            const double ratio = piece.max > 0 ? piece.value / piece.max : 0;
            ui::bar(out, 12, y + 17, right - 12, 8, ratio, piece.tone.empty() || piece.tone == "normal" ? ui::sp_fill : color);
            break;
        }
        case Piece::Kind::cells: {
            const int w = (right - 12) / int(piece.cells.size());
            if (piece.header) ui::fill(out, 10, y, right - 8, 18, ui::slot_bg);
            for (std::size_t c = 0; c < piece.cells.size(); ++c) {
                panel.label(text, 12 + int(c) * w, y, fit(text, piece.cells[c], w - 6, 12), piece.header ? ui::gold : color, 12);
            }
            break;
        }
        case Piece::Kind::controls: {
            int x = 12;
            for (const int index : piece.controls) {
                const auto& c = window.controls[std::size_t(index)];
                const bool list = c.type == "select", toggle = c.type == "toggle", on = toggle && c.value == "true";
                const auto label = list ? c.label + "：" + (c.value.empty() ? "—" : c.value) : c.label;
                const int w = std::clamp(text.measure(label, 12) + (list || toggle ? 34 : 20), 48, panel_w - 40);
                panel.button(text, x, y + 3, w, control_h, (toggle ? (on ? "[v] " : "[  ] ") : "") + fit(text, label, w - 30 + (list || toggle ? 0 : 14), 12) + (list ? " ▼" : ""),
                             control, index, true, on || (list && window.expanded == index));
                x += w + 6;
            }
            break;
        }
        case Piece::Kind::options: {
            const bool chosen = window.expanded >= 0 && window.controls[std::size_t(window.expanded)].value == piece.left;
            ui::fill(out, 24, y, right - 24, control_h, chosen ? ui::row_on : ui::field_bg);
            panel.label(text, 32, y + 3, fit(text, piece.left, right - 44), ui::white);
            panel.area(24, y, right - 24, control_h, option, piece.controls.front());
            break;
        }
        }
        y += piece.height();
    }
    if (last > 0) {
        panel.button(text, panel_w - 24, top - 2, 18, 20, "▲", scroll_up, 0, window.scroll > 0);
        panel.button(text, panel_w - 24, top + body - 20, 18, 20, "▼", scroll_down, 0, window.scroll < last);
    }
}

// --- tests ---------------------------------------------------------------------

void PluginUi::open(const std::string& name) {
    if (name == "plugins") {
        manager_.place.visible = true, dirty_ = true;
        raise({});
        return;
    }
    for (auto& [key, window] : panels_) {
        if (key.first + "/" + key.second == name) window.panel.place.visible = window.dirty = true, raise(key);
    }
}

const ui::Panel* PluginUi::find(const std::string& name) const {
    if (name == "plugins") return &manager_;
    for (const auto& [key, window] : panels_) {
        if (key.first + "/" + key.second == name) return &window.panel;
    }
    return nullptr;
}
