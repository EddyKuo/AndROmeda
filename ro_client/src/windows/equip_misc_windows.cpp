#include "windows/equip_misc_windows.hpp"

#include "ui/chat_tabs.hpp"
#include "windows/social_data.hpp"
#include "windows/standing_resurrection.hpp"
#include "windows/world_info_data.hpp"

#include "ro/appearance.hpp"
#include "ro/grf.hpp"
#include "ro/sprite_raster.hpp"

#include <algorithm>
#include <cmath>
#include <map>

using namespace equip_misc;

namespace {

const std::map<std::string, int>& names() {
    static const std::map<std::string, int> out{{"escape", 0}, {"equipbar", 1}, {"viewequip", 2}, {"switchequip", 3},
                                                {"compare", 4}, {"preview", 5}, {"skilldesc", 6}, {"chatset", 7},
                                                {"make", 8},    {"book", 9}};
    return out;
}

} // namespace

ui::Panel& EquipMiscWindows::panel(int id) {
    switch (id) {
    case escape_id: return escape_.panel;
    case bar_id: return bar_.panel;
    case view_id: return view_.panel;
    case switch_id: return switch_.panel;
    case compare_id: return compare_.panel;
    case preview_id: return preview_.panel;
    case skill_id: return skill_.panel;
    case chat_id: return chat_.panel;
    case make_id: return make_.panel;
    default: return book_.panel;
    }
}

void EquipMiscWindows::raise(int id) {
    std::erase(order_, id);
    order_.push_back(id);
}

void EquipMiscWindows::toggle_escape() {
    auto& p = escape_.panel;
    p.place.visible = !p.place.visible;
    if (!p.place.visible) return;
    raise(escape_id);
    escape_placed_ = false; // placed on the next draw, when its size is known
}

bool EquipMiscWindows::command(const std::string& line, const WindowContext& ctx) {
    auto* data = ctx.equip_misc;
    if (line == "/call") {
        // ProcessCommand.js call: CZ_CONFIG 1 with !call_flag.
        if (data) data->set_call(!data->call_flag.value_or(false));
        return true;
    }
    if (line == "/switchequip") {
        switch_.panel.place.visible = !switch_.panel.place.visible;
        if (switch_.panel.place.visible) raise(switch_id);
        return true;
    }
    if (line == "/viewequip" || line.starts_with("/viewequip ")) {
        if (!data) return true;
        const std::string name = line.size() > 11 ? line.substr(11) : std::string{};
        if (name.empty()) {
            data->view_equip(data->self_aid);
        } else if (const auto aid = data->find_player ? data->find_player(name) : std::nullopt) {
            data->view_equip(*aid);
        } else {
            data->notice("附近沒有叫 " + name + " 的玩家", {255, 120, 120, 255});
        }
        return true;
    }
    return false;
}

bool EquipMiscWindows::key(SDL_Keycode key, SDL_Keymod, const WindowContext& ctx) {
    if (key != SDLK_ESCAPE) return false;
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        if (*it == bar_id || !panel(*it).place.visible) continue;
        // MakeArrowSelection / MakeItemSelection onKeyDown: Esc removes the
        // window (no answer is sent; rathena clears the menu on the next one).
        if (*it == make_id && ctx.equip_misc) {
            ctx.equip_misc->make = {};
            ++ctx.equip_misc->make_version;
        }
        panel(*it).place.visible = false;
        return true;
    }
    return false;
}

bool EquipMiscWindows::contains(float x, float y) const {
    for (int id = 0; id < count; ++id) {
        if (panel(id).contains(x, y)) return true;
    }
    return false;
}

bool EquipMiscWindows::wheel(float x, float y, float dy) {
    if (!contains(x, y)) return false;
    if (book_.panel.contains(x, y)) book_.on_hot({{}, dy > 0 ? BookWindow::prev : BookWindow::next, 0});
    return true;
}

bool EquipMiscWindows::mouse_down(float x, float y, int clicks, const WindowContext& ctx, double now_ms) {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        const int id = *it;
        auto& p = panel(id);
        if (!p.contains(x, y)) continue;
        if (id != bar_id) raise(id);
        if (const auto hot = p.hot_at(x, y)) {
            on_hot(id, *hot, clicks, ctx, now_ms);
        } else if (id != bar_id) {
            p.place.start_drag(x, y, p.width());
        }
        return true;
    }
    return false;
}

void EquipMiscWindows::on_hot(int id, const ui::Hot& hot, int clicks, const WindowContext& ctx, double now_ms) {
    auto* data = ctx.equip_misc;
    if (hot.action == ui::Panel::close) {
        if (id == bar_id) return;
        if (id == make_id && data) {
            data->answer_make(0xffffffffu); // the close box acts as Cancel
        }
        panel(id).place.visible = false;
        return;
    }
    switch (id) {
    case escape_id:
        switch (hot.action) {
        case EscapeMenu::savepoint:
            // Escape.onReturnSavePointRequest: CZ_RESTART 0 (as the death notice's button).
            if (data && data->dead) data->restart(0);
            break;
        case EscapeMenu::charselect:
            // onRestartRequest: CZ_RESTART 1; ZC_RESTART_ACK decides.
            if (data) data->restart(1);
            break;
        case EscapeMenu::resurrect: // social: MapEngine.js onResurectionRequest
            if (ctx.social) ctx.social->standing_resurrection();
            break;
        case EscapeMenu::settings: request_ = Request::settings; break;
        case EscapeMenu::hotkeys: request_ = Request::hotkeys; break;
        case EscapeMenu::exit:
            if (data) data->quit(now_ms);
            break;
        default: break;
        }
        escape_.panel.place.visible = false;
        break;
    case bar_id:
        if (hot.action == EquipBar::show_equip && data) data->set_show_equip(!data->show_equip.value_or(false));
        // EquipmentCommon.js show_costume: CZ_CONFIG 5 with the opposite of _hideCostume.
        if (hot.action == EquipBar::hide_costumes && data) data->set_hide_costumes(!data->hide_costumes.value_or(false));
        if (hot.action == EquipBar::open_switch) {
            // EquipmentCommon.js onSwtichEquip: toggles SwitchEquip beside the window.
            auto& place = switch_.panel.place;
            place.visible = !place.visible;
            if (place.visible && data) {
                place.x = std::min(data->equip_x + float(data->equip_w) + 4, float(std::max(0, data->screen_w - 330)));
                place.y = data->equip_y;
                raise(switch_id);
            }
        }
        break;
    case view_id: view_.on_hot(hot); break;
    case switch_id: switch_.on_hot(hot, clicks, ctx, now_ms); break;
    case compare_id:
        if (hot.action == ItemCompareWindow::preview && compare_.item()) {
            // ItemInfo.js toggleItemPreview: the same item again closes it.
            if (preview_.panel.place.visible && preview_.item_id() == compare_.item()->item_id) {
                preview_.panel.place.visible = false;
            } else {
                preview_.show(compare_.item()->item_id, compare_.item()->location);
                preview_.panel.place.x = compare_.panel.place.x + float(compare_.panel.width()) + 4;
                preview_.panel.place.y = compare_.panel.place.y;
                raise(preview_id);
            }
        }
        break;
    case preview_id: preview_.on_hot(hot); break;
    case chat_id:
        if (data && data->chat_tabs) chat_.on_hot(hot, *data->chat_tabs);
        break;
    case make_id: make_.on_hot(hot, clicks, ctx); break;
    case book_id: book_.on_hot(hot); break;
    default: break;
    }
}

void EquipMiscWindows::mouse_up() {
    for (int id = 0; id < count; ++id) panel(id).place.dragging = false;
}

void EquipMiscWindows::mouse_move(float x, float y, int screen_w, int screen_h) {
    screen_w_ = screen_w;
    screen_h_ = screen_h;
    for (int id = 0; id < count; ++id) {
        if (id == bar_id) continue;
        auto& p = panel(id);
        p.place.drag_to(x, y, p.width(), p.height(), screen_w, screen_h);
    }
}

bool EquipMiscWindows::bag_double_click(std::uint16_t index, const WindowContext& ctx) {
    if (!switch_.panel.place.visible || !ctx.equip_misc) return false;
    const auto* item = ctx.item_at(index);
    if (!item) return false;
    using namespace ro::protocol;
    // SwitchEquip onDrop: weapons, armour and ammo, identified, not damaged
    // (shadow gear is armour-like in rathena: allowed too).
    if (item->type != it_weapon && item->type != it_armor && item->type != it_ammo && item->type != it_shadowgear) {
        return false;
    }
    if (!item->identified || item->wear_state) return true;
    ctx.equip_misc->switch_add(item->index, item->location ? item->location : item->wear_state);
    return true;
}

bool EquipMiscWindows::bag_drop(std::uint16_t index, float x, float y, const WindowContext& ctx) {
    if (!contains(x, y)) return false;
    if (switch_.panel.contains(x, y)) bag_double_click(index, ctx);
    return true;
}

bool EquipMiscWindows::can_preview(const ro::protocol::InventoryItem& item, const WindowContext& ctx) {
    // ItemInfo.js canPreviewItem: head bottom / mid / top, their costumes and
    // the costume garment, with a view sprite (ClassNum).
    using namespace equip_misc;
    const std::uint32_t where = item.location ? item.location : item.wear_state;
    constexpr std::uint32_t shown = eqp_head_low | eqp_head_mid | eqp_head_top | eqp_costume_head_low |
                                    eqp_costume_head_mid | eqp_costume_head_top | eqp_costume_garment;
    if (!(where & shown) || !ctx.equip_misc || !ctx.equip_misc->db) return false;
    const auto view = ctx.equip_misc->db->item_appearance(item.item_id);
    return view && view->view_id > 0;
}

void EquipMiscWindows::toggle_preview(const ro::protocol::InventoryItem& item, float x, float y) {
    if (preview_.panel.place.visible && preview_.item_id() == item.item_id) {
        preview_.panel.place.visible = false;
        return;
    }
    preview_.show(item.item_id, item.location ? item.location : item.wear_state);
    preview_.panel.place.x = x;
    preview_.panel.place.y = y;
    raise(preview_id);
}

void EquipMiscWindows::open_book(std::uint32_t item_id, const WindowContext& ctx) {
    if (!ctx.equip_misc || !ctx.equip_misc->files) return;
    if (book_.open(*ctx.equip_misc->files, item_id, ctx.name(item_id))) raise(book_id);
}

bool EquipMiscWindows::bag_right_click(std::uint16_t index, const WindowContext& ctx, const ui::Panel& info) {
    const auto* item = ctx.item_at(index);
    return item && item_right_click(*item, true, ctx, info);
}

std::optional<item_tooltip::Source> EquipMiscWindows::item_at(float x, float y) const {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        if (panel(*it).contains(x, y)) return panel(*it).item_at(x, y);
    }
    return std::nullopt;
}

bool EquipMiscWindows::item_right_click(const ro::protocol::InventoryItem& item, bool in_bag, const WindowContext& ctx,
                                        const ui::Panel& info) {
    auto* data = ctx.equip_misc;
    if (!data) return false;
    using namespace ro::protocol;
    if (data->files && item.type == it_etc && BookWindow::has_book(*data->files, item.item_id)) {
        // ItemInfo.js addEvent: ETC items with data/book/<id>.txt get the book.
        if (book_.open(*data->files, item.item_id, ctx.name(item.item_id))) raise(book_id);
        return true;
    }
    if (item.type == it_weapon || item.type == it_armor || item.type == it_shadowgear || item.type == it_ammo) {
        // InventoryCommon.js onItemInfo: the comparison closes with the information, and opens only when
        // something else is worn where the item goes.
        compare_.panel.place.visible = false;
        const bool other_worn = ctx.inventory && std::any_of(ctx.inventory->begin(), ctx.inventory->end(), [&](const auto& entry) {
            return !(in_bag && entry.first == item.index) && (entry.second.wear_state & item.location);
        });
        if (!info.place.visible || !other_worn) return true;
        compare_.show(item, in_bag);
        // ItemCompare.js onAppend: beside the information, never over it. Here to its right, or to its left
        // where the screen ends.
        const float info_w = float(info.width() ? info.width() : 280), w = float(ItemCompareWindow::width);
        const float right = info.place.x + info_w + 4;
        compare_.panel.place.x = right + w <= float(screen_w_) ? right : std::max(0.f, info.place.x - w - 4);
        compare_.panel.place.y = info.place.y;
        raise(compare_id);
        return true;
    }
    return false;
}

void EquipMiscWindows::skill_right_click(std::uint16_t skill, float x, float y) {
    if (skill_.skill() == skill) {
        skill_.panel.place.visible = false;
        return;
    }
    skill_.show(skill, x, y);
    raise(skill_id);
}

void EquipMiscWindows::open_chat_settings() {
    auto& place = chat_.panel.place;
    place.visible = !place.visible;
    if (place.visible) raise(chat_id);
}

const ro::TextureImage* EquipMiscWindows::emotion_icon(int action) {
    if (action < 0) return nullptr;
    if (const auto found = emotion_icons_.find(action); found != emotion_icons_.end()) {
        return found->second.width ? &found->second : nullptr;
    }
    if (!emotion_loaded_ && data_ && data_->files) {
        emotion_loaded_ = true;
        const auto spr = data_->files->read("data/sprite/이팩트/emotion.spr");
        const auto act = data_->files->read("data/sprite/이팩트/emotion.act");
        if (spr && act) {
            try {
                emotion_sprite_ = ro::read_spr(*spr);
                emotion_act_ = ro::read_act(*act);
            } catch (const std::exception&) {
                emotion_sprite_.reset();
                emotion_act_.reset();
            }
        }
    }
    if (!emotion_sprite_ || !emotion_act_) return nullptr;
    ro::TextureImage cell;
    if (std::size_t(action) < emotion_act_->actions.size()) {
        const auto& frames = emotion_act_->actions[std::size_t(action)].frames;
        if (!frames.empty()) {
            // Emoticons.js refreshList: animations[floor(length / 5)].
            const auto& frame = frames[frames.size() / 5];
            std::vector<ro::DrawCommand> commands;
            // review U4: each layer at its ACT position (Emoticons.js refreshList
            // renders every layer with renderLayer: offset = layer.pos).
            for (const auto& layer : frame.layers) commands.push_back({0, layer, layer.position.x, layer.position.y});
            const auto image = ro::rasterize(commands, [&](std::uint32_t) { return &*emotion_sprite_; });
            // A 40 x 40 cell (the canvas size there), the picture centred and cut.
            cell.width = 40;
            cell.height = 40;
            cell.pixels.assign(40 * 40, ro::Rgba{0, 0, 0, 0});
            const int ox = (40 - int(image.image.width)) / 2, oy = (40 - int(image.image.height)) / 2;
            for (int y = 0; y < int(image.image.height); ++y) {
                for (int x = 0; x < int(image.image.width); ++x) {
                    const int tx = ox + x, ty = oy + y;
                    if (tx < 0 || ty < 0 || tx >= 40 || ty >= 40) continue;
                    cell.pixels[std::size_t(ty) * 40 + std::size_t(tx)] =
                        image.image.pixels[std::size_t(y) * image.image.width + std::size_t(x)];
                }
            }
        }
    }
    auto& stored = emotion_icons_[action] = std::move(cell);
    return stored.width ? &stored : nullptr;
}

void EquipMiscWindows::draw(const WindowContext& ctx, double now_ms,
                            const std::function<void(const ro::RasterImage&, float, float)>& put) {
    auto* data = ctx.equip_misc;
    data_ = data;
    if (data) {
        screen_w_ = data->screen_w;
        screen_h_ = data->screen_h;
        // ZC_EQUIPWIN_MICROSCOPE opens PlayerViewEquip (Item.js onShowPlayerEquip).
        if (data->viewed_version != viewed_seen_) {
            viewed_seen_ = data->viewed_version;
            view_.opened();
            view_.panel.place.visible = true;
            raise(view_id);
        }
        // A making list opens the selection; answering closes it.
        if (data->make_version != make_seen_) {
            make_seen_ = data->make_version;
            const bool open = !data->make.items.empty();
            make_.panel.place.visible = open;
            if (open) {
                make_.reset();
                raise(make_id);
            }
        }
        // The bar follows the equipment window.
        bar_.panel.place.visible = data->equip_visible;
        bar_.panel.place.x = data->equip_x;
        bar_.panel.place.y = data->equip_y + float(data->equip_h) + 2;
    } else {
        bar_.panel.place.visible = false;
    }
    for (const int id : order_) {
        auto& p = panel(id);
        if (!p.place.visible) continue;
        switch (id) {
        case escape_id:
            // standing_resurrection.hpp: Entity.js haveSiegfriedItem with the
            // PK / siege / event PvP zones, every IG_TOKEN_OF_SIEGFRIED item and
            // SC_LIGHT_OF_REGENE (rathena pc_revive_item).
            escape_.refresh(ctx.text, data && data->dead,
                            ctx.social && data &&
                                standing_resurrection::offered({
                                    .dead = data->dead,
                                    .has_token = ctx.inventory && std::ranges::any_of(*ctx.inventory, [](const auto& entry) {
                                        return standing_resurrection::token(entry.second.item_id) &&
                                               entry.second.amount > 0;
                                    }),
                                    .light_of_regene = data->light_of_regene,
                                    .hell_power = data->hell_power,
                                    .map_property = ctx.world ? ctx.world->map_property : std::uint16_t(0),
                                }));
            if (!escape_placed_) {
                // Escape.init: centred, three quarters down.
                escape_placed_ = true;
                p.place.x = std::round(float(screen_w_ - p.width()) * 0.5f);
                p.place.y = std::round(float(screen_h_ - p.height()) * 0.75f);
            }
            break;
        case bar_id: bar_.refresh(ctx); break;
        case view_id: view_.refresh(ctx); break;
        case switch_id: switch_.refresh(ctx, now_ms); break;
        case compare_id: compare_.refresh(ctx); break;
        case preview_id: preview_.refresh(ctx); break;
        case skill_id: skill_.refresh(ctx, screen_w_, screen_h_); break;
        case chat_id:
            if (data && data->chat_tabs) chat_.refresh(ctx.text, *data->chat_tabs);
            break;
        case make_id: make_.refresh(ctx); break;
        case book_id: book_.refresh(ctx.text); break;
        default: break;
        }
        if (!p.place.visible || !p.width()) continue;
        put(p.image(), std::round(p.place.x), std::round(p.place.y));
    }
}

bool EquipMiscWindows::knows(const std::string& name) const { return names().contains(name); }

std::optional<std::array<float, 2>> EquipMiscWindows::centre_of(const std::string& name, int action, int arg) const {
    const auto found = names().find(name);
    if (found == names().end()) return std::nullopt;
    const auto& p = panel(found->second);
    if (!p.place.visible) return std::nullopt;
    return p.centre_of(action, arg);
}

void EquipMiscWindows::open(const std::string& name) {
    const auto found = names().find(name);
    if (found == names().end()) return;
    if (found->second == escape_id) {
        toggle_escape();
        return;
    }
    if (found->second == chat_id) {
        open_chat_settings();
        return;
    }
    auto& p = panel(found->second);
    p.place.visible = !p.place.visible;
    if (p.place.visible) raise(found->second);
}
