#include "windows/social_windows.hpp"

#include "locale/map_titles.hpp"
#include "windows/guild_window.hpp"
#include "windows/party_window.hpp"
#include "windows/partials_data.hpp"
#include "windows/social_data.hpp"
#include "windows/status_window.hpp" // job_name
#include "ui/ui.hpp"
#include "windows/world_info_data.hpp"

#include <algorithm>
#include <cmath>
#include <cstdio>

using namespace ui;

namespace {
constexpr int menu_w = 210, row_h = 22, mini_w = 190, mini_h = title_h + 34;
const ro::Rgba red{255, 120, 120, 255};

std::string with_name(std::string text, const std::string& name) {
    if (const auto at = text.find("%s"); at != std::string::npos) text.replace(at, 2, name);
    return text;
}

// The chosen one of a pair of buttons (this client's own mark).
std::string mark(bool on) { return on ? "● " : ""; }

} // namespace

// --- context menus ---------------------------------------------------------------

void SocialWindows::menu_add(const std::string& label, Entry entry) { menu_entries_.push_back({label, entry}); }

void SocialWindows::open_unit_menu(const Target& target, float x, float y, const WindowContext& ctx) {
    auto* s = ctx.social;
    if (!s) return;
    menu_entries_.clear();
    target_ = target;
    member_ = 0;
    if (target.companion >= 0) {
        // companion-menu: EntityControl.js onContextMenu TYPE_HOM / TYPE_MERC
        // (own one only): 'View Status', 'Feed' (homunculus), then 'Assist'
        // when HOM_AGGRESSIVE / MER_AGGRESSIVE is 0, else 'Stand By'; both
        // call toggleAggressive. roBrowserLegacy writes these labels in
        // English; the Chinese ones are this client's own.
        const bool homun = target.companion == 0;
        menu_title_ = target.name.empty() ? (homun ? "生命體" : "傭兵") : target.name;
        menu_add("觀看狀態", e_comp_info);
        if (homun) menu_add("餵食", e_comp_feed);
        menu_add(target.aggressive ? "待命（停止主動攻擊）" : "協助（主動攻擊）", e_comp_ai);
    } else if (target.pet) {
        // EntityControl.js TYPE_PET (own pet only): msg 596, 592, 593, 595, 594.
        menu_title_ = target.name.empty() ? "寵物" : target.name;
        menu_add(s->msg(596, "觀看寵物狀態"), e_pet_info);
        menu_add(s->msg(592, "餵食飼料"), e_pet_feed);
        menu_add(s->msg(593, "表現狀態"), e_pet_perform);
        menu_add(s->msg(595, "移除裝飾品"), e_pet_unequip);
        menu_add(s->msg(594, "回復蛋的狀態"), e_pet_egg);
    } else {
        // TYPE_PC: equipment (1360), trade (87), guild invite (382) for a
        // player without a guild when the menu flags allow it (& 0x01),
        // alliance / hostility (399 / 403) for a guild master, 1:1 chat
        // (360), add friend (358) and party invite (88) for the leader.
        // msgstringtable 87 / 88 of this client are the incoming requests'
        // texts, so those two labels are this client's own.
        menu_title_ = target.name;
        menu_add(with_name(s->msg(1360, "查看(%s)的裝備視窗"), target.name), e_view_equip);
        menu_add("與 " + target.name + " 交易", e_trade);
        const auto* guild = s->guild;
        if (guild && guild->id) {
            if (s->guild_menu && (*s->guild_menu & 0x01) && !target.guild_id) {
                menu_add(with_name(s->msg(382, "邀請(%s)加入公會"), target.name), e_guild_invite);
            }
            if (guild->is_master && target.guild_id && target.guild_id != guild->id) {
                menu_add(s->msg(399, "邀請公會同盟"), e_ally);
                menu_add(s->msg(403, "公會戰爭"), e_hostile);
            }
        }
        menu_add(s->msg(360, "開啟1：1視窗"), e_whisper);
        const bool friend_ = ctx.partials && ctx.partials->is_friend && ctx.partials->is_friend(target.name);
        if (!friend_) menu_add(s->msg(358, "登錄成朋友名單"), e_friend);
        if (s->party && s->party->joined() && s->party_leader()) menu_add("邀請 " + target.name + " 加入隊伍", e_party_invite);
        // fx-family: MSG_REQ_JOIN_BABY (887) when adopting can be asked (family_data.hpp).
        if (s->can_adopt && s->can_adopt(target.id)) {
            menu_add(with_name(s->msg(887, "邀請領養(%s)先生/小姐，做為您的小孩"), target.name), e_adopt);
        }
    }
    menu_.place = {true, x, y};
    menu_dirty_ = true;
}

void SocialWindows::open_party_menu(std::uint32_t aid, float x, float y, const WindowContext& ctx) {
    auto* s = ctx.social;
    if (!s || !s->party) return;
    menu_entries_.clear();
    target_ = {};
    member_ = 0;
    const auto& party = *s->party;
    const auto found = party.members.find(aid);
    if (found != party.members.end()) {
        // PartyFriendsCommon.js party context menu: mail (98); leave (2055)
        // for oneself, else 1:1 chat (360) and for the leader expel (97) and
        // delegate (1532); add / remove the small window (3101 / 3102)
        // for an online member.
        member_ = aid;
        member_name_ = found->second.info.name;
        menu_title_ = member_name_;
        const bool me = aid == s->self_aid;
        menu_add(s->msg(98, "寄出一封信"), e_mail);
        if (me) {
            menu_add(s->msg(2055, "退出隊伍"), e_leave);
        } else {
            menu_add(s->msg(360, "開啟1：1視窗"), e_whisper);
            if (s->party_leader()) {
                menu_add(s->msg(97, "刪除姓名"), e_expel);
                menu_add(s->msg(1532, "隊伍長委任"), e_leader);
            }
        }
        if (found->second.info.online) {
            if (!minis_.contains(aid)) menu_add(s->msg(3101, "新增小隊伍視窗"), e_detach);
            else menu_add(s->msg(3102, "刪除小隊伍視窗"), e_attach);
        }
    } else {
        menu_title_ = party.joined() ? party.name : s->msg(2054, "組隊");
    }
    // The setup / create / invite buttons of PartyFriends.html, here in the menu.
    if (party.joined()) {
        menu_add(s->msg(291, "隊伍設定"), e_party_setup);
        if (s->party_leader()) menu_add(s->msg(2056, "邀請加入隊伍"), e_party_invite_name);
    } else {
        menu_add(s->msg(2054, "組隊"), e_party_create);
    }
    menu_.place = {true, x, y};
    menu_dirty_ = true;
}

void SocialWindows::confirm(const std::string& text, Entry entry) {
    confirm_text_ = text;
    confirm_entry_ = entry;
    confirm_.place.visible = true;
    if (confirm_.place.x == 0 && confirm_.place.y == 0) confirm_.place.x = 480, confirm_.place.y = 300;
    confirm_dirty_ = true;
}

void SocialWindows::run(Entry entry, const WindowContext& ctx) {
    auto* s = ctx.social;
    if (!s) return;
    const std::string name = member_ ? member_name_ : target_.name;
    auto* pet = ctx.data;
    switch (entry) {
    case e_view_equip: s->command("/viewequip " + name); break; // Equipment.onCheckPlayerEquipment
    case e_trade: s->command("/trade " + name); break;          // Trade.reqExchange
    case e_guild_invite: s->invite_to_guild(target_.id, name); break; // Guild.requestPlayerInvitation
    case e_ally: s->command("/gally " + name); break;            // Guild.requestAlliance
    case e_hostile: s->command("/genemy " + name); break;        // Guild.requestHostility
    case e_whisper: request_ = {Request::Kind::whisper, name}; break; // onOpenChat1to1
    case e_friend: s->command("/friend " + name); break;         // Friends.addFriend
    case e_party_invite: s->command("/invite " + name); break;   // Group.onRequestInvitation
    case e_adopt:
        if (s->adopt) s->adopt(target_.id, name); // fx-family: CZ_REQ_JOIN_BABY
        break;
    // PetInformations.js: CZ_COMMAND_PET 1 feed, 2 performance, 3 egg, 4 accessory.
    case e_pet_info: request_ = {Request::Kind::pet_window, {}}; break;
    case e_pet_feed:
        if (pet) pet->pet_command(1);
        break;
    case e_pet_perform:
        if (pet) pet->pet_command(2);
        break;
    case e_pet_unequip:
        if (pet) pet->pet_command(4);
        break;
    case e_comp_info:
        request_ = {target_.companion == 0 ? Request::Kind::homun_window : Request::Kind::merc_window, {}};
        break;
    case e_comp_feed: request_ = {Request::Kind::homun_feed, {}}; break; // HomunInformations.reqHomunFeed
    case e_comp_ai:
        request_ = {target_.companion == 0 ? Request::Kind::homun_ai : Request::Kind::merc_ai, {}};
        break;
    case e_pet_egg:
        if (pet) pet->pet_command(3);
        break;
    case e_mail:
        if (ctx.mail) ctx.mail->open_write(name); // onOpenMailCreationWindow
        break;
    case e_leave: confirm(s->msg(357, "確認真的要退出嗎？"), e_leave); return;
    case e_expel:
        if (s->party_leader()) s->send_party_expel(member_, name);
        break;
    case e_leader: confirm(s->msg(1532, "隊伍長委任") + "：" + name + "？", e_leader); return;
    case e_detach: {
        // detachMember: the next free slot, stacked down the left side.
        auto& mini = minis_[member_];
        mini.place.visible = true;
        mini.place.x = 8;
        mini.place.y = 190 + float(minis_.size() - 1) * float(mini_h + 4); // under BasicInfo
        break;
    }
    case e_attach: minis_.erase(member_); break;
    case e_party_setup: open_setup(Mode::setup, ctx); break;
    case e_party_create: open_setup(Mode::create, ctx); break;
    case e_party_invite_name: open_setup(Mode::invite, ctx); break;
    default: break;
    }
}

// --- PartyHelper -----------------------------------------------------------------

void SocialWindows::open_setup(Mode mode, const WindowContext& ctx) {
    mode_ = mode;
    party_name_.value.clear();
    if (ctx.social && ctx.social->party_options.known) {
        exp_ = ctx.social->party_options.exp > 1 ? 0 : ctx.social->party_options.exp;
        pickup_ = ctx.social->party_options.pickup;
        division_ = ctx.social->party_options.division;
    }
    setup_.place.visible = true;
    if (setup_.place.x == 0 && setup_.place.y == 0) setup_.place.x = 300, setup_.place.y = 200;
    focus_ = mode == Mode::setup ? Field::none : Field::party_name;
    ++state_;
}

void SocialWindows::submit_setup(const WindowContext& ctx) {
    auto* s = ctx.social;
    if (!s) return;
    // PartyHelper.js onValidate.
    switch (mode_) {
    case Mode::create:
        if (party_name_.value.empty()) return;
        s->create_party(party_name_.value, pickup_, division_);
        break;
    case Mode::invite:
        if (party_name_.value.empty()) return;
        s->command("/invite " + party_name_.value);
        break;
    case Mode::setup: s->set_party_options(exp_, pickup_, division_); break;
    }
    setup_.place.visible = false;
    focus_ = Field::none;
}

// --- ChatRoomCreate --------------------------------------------------------------

void SocialWindows::submit_room(const WindowContext& ctx) {
    // ChatRoomCreate.js parseChatSetup: an empty title shows msg 13.
    if (room_title_.value.empty()) {
        room_error_ = ctx.social ? ctx.social->msg(13, "請輸入聊天室的名稱") : "請輸入聊天室的名稱";
        ++state_;
        return;
    }
    if (ctx.social && ctx.social->create_room) {
        ctx.social->create_room(room_title_.value, std::uint16_t(limit_), public_, public_ ? std::string{} : room_pass_.value);
    }
    room_.place.visible = false;
    focus_ = Field::none;
    room_error_.clear();
}

// --- input ------------------------------------------------------------------------

bool SocialWindows::command(const std::string& line, const WindowContext* ctx, std::string& reply) {
    if (line == "/chat") {
        // ProcessCommand.js chat: ChatRoomCreate.show().
        open("chatroom", ctx);
        return true;
    }
    if (line == "/title") {
        open("title", ctx);
        return true;
    }
    if (line == "/partysetting") {
        if (ctx) open_setup(Mode::setup, *ctx);
        return true;
    }
    if (line == "/guildinfo") {
        open("guildinfo", ctx);
        return true;
    }
    if (line.starts_with("/emblemweb ")) {
        if (ctx && ctx->social) ctx->social->upload_emblem(line.substr(11));
        else reply = "離線";
        return true;
    }
    if (line == "/resurrect") {
        // Escape.js .resurection (Token of Siegfried): CZ_STANDING_RESURRECTION.
        if (ctx && ctx->social) ctx->social->standing_resurrection();
        return true;
    }
    return false;
}

bool SocialWindows::key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) {
    if (typing()) {
        if (key == SDLK_RETURN || key == SDLK_KP_ENTER) {
            enter(ctx);
        } else if (key == SDLK_ESCAPE) {
            focus_ = Field::none;
            ++state_;
        } else if (key == SDLK_BACKSPACE) {
            backspace();
        } else if (key == SDLK_TAB && room_.place.visible) {
            focus_ = focus_ == Field::room_title && !public_ ? Field::room_pass : Field::room_title;
            ++state_;
        }
        return true;
    }
    const bool alt = (mod & SDL_KMOD_ALT) != 0;
    // ShortCutControls.js ChatRoom: Alt+C toggles ChatRoomCreate.
    if (alt && key == SDLK_C) {
        if (room_.place.visible) room_.place.visible = false;
        else open("chatroom", &ctx);
        return true;
    }
    if (key == SDLK_ESCAPE) {
        if (menu_.place.visible) return close_menu(), true;
        if (confirm_.place.visible) return confirm_.place.visible = false, true;
        for (auto* p : {&room_, &setup_, &titles_, &guild_}) {
            if (p->place.visible) {
                p->place.visible = false;
                return true;
            }
        }
    }
    return false;
}

void SocialWindows::text_input(const std::string& utf8) {
    switch (focus_) {
    case Field::party_name: party_name_.type(utf8); break;
    case Field::room_title: room_title_.type(utf8); break;
    case Field::room_pass: room_pass_.type(utf8); break;
    default: return;
    }
    ++state_;
}

void SocialWindows::enter(const WindowContext& ctx) {
    if (focus_ == Field::party_name) submit_setup(ctx);
    else if (focus_ == Field::room_title || focus_ == Field::room_pass) submit_room(ctx);
    ++state_;
}

void SocialWindows::backspace() {
    switch (focus_) {
    case Field::party_name: party_name_.backspace(); break;
    case Field::room_title: room_title_.backspace(); break;
    case Field::room_pass: room_pass_.backspace(); break;
    default: return;
    }
    ++state_;
}

std::vector<Panel*> SocialWindows::panels() {
    std::vector<Panel*> out;
    for (auto& [aid, mini] : minis_) out.push_back(&mini);
    for (auto* p : {&setup_, &room_, &titles_, &guild_, &confirm_, &menu_}) out.push_back(p);
    return out;
}

bool SocialWindows::contains(float x, float y) const {
    for (auto* p : const_cast<SocialWindows*>(this)->panels()) {
        if (p->contains(x, y)) return true;
    }
    return false;
}

bool SocialWindows::mouse_down(float x, float y, int, const WindowContext& ctx) {
    const auto list = panels();
    for (auto it = list.rbegin(); it != list.rend(); ++it) {
        auto* p = *it;
        if (!p->contains(x, y)) continue;
        if (const auto hot = p->hot_at(x, y)) on_hot(*p, *hot, ctx);
        else if (p != &menu_) p->place.start_drag(x, y, p->width());
        return true;
    }
    // ContextMenu.js: a click elsewhere closes the menu.
    if (menu_.place.visible) close_menu();
    if (focus_ != Field::none) {
        focus_ = Field::none;
        ++state_;
    }
    return false;
}

bool SocialWindows::right_down(float x, float y, const WindowContext& ctx) {
    for (auto& [aid, mini] : minis_) {
        if (!mini.contains(x, y)) continue;
        // PartyMemberExternal.js contextmenu: the member's party menu.
        open_party_menu(aid, x, y, ctx);
        return true;
    }
    return contains(x, y);
}

void SocialWindows::mouse_up() {
    for (auto* p : panels()) p->place.dragging = false;
}

void SocialWindows::mouse_move(float x, float y, int screen_w, int screen_h) {
    screen_w_ = screen_w, screen_h_ = screen_h;
    for (auto* p : panels()) p->place.drag_to(x, y, p->width(), p->height(), screen_w, screen_h);
}

void SocialWindows::on_hot(Panel& panel, const Hot& hot, const WindowContext& ctx) {
    auto* s = ctx.social;
    if (&panel == &menu_) {
        close_menu();
        if (hot.action == a_entry) run(Entry(hot.arg), ctx);
        return;
    }
    if (hot.action == Panel::close) {
        panel.place.visible = false;
        for (auto it = minis_.begin(); it != minis_.end(); ++it) {
            if (&it->second == &panel) {
                minis_.erase(it); // PartyMemberExternal .close: back into the party window
                break;
            }
        }
        if (&panel == &setup_ || &panel == &room_) focus_ = Field::none;
        return;
    }
    if (&panel == &confirm_) {
        confirm_.place.visible = false;
        if (hot.action != a_yes || !s) return;
        if (confirm_entry_ == e_leave) s->command("/leave");
        if (confirm_entry_ == e_leader) s->change_leader(member_);
        return;
    }
    if (&panel == &setup_) {
        const bool editable = mode_ != Mode::setup || (s && s->party_leader());
        switch (hot.action) {
        case a_exp:
            if (editable) exp_ = std::uint32_t(hot.arg);
            break;
        case a_pickup:
            if (editable) pickup_ = hot.arg != 0;
            break;
        case a_division:
            if (editable) division_ = hot.arg != 0;
            break;
        case a_field: focus_ = Field::party_name; break;
        case a_ok: submit_setup(ctx); break;
        case a_cancel:
            setup_.place.visible = false;
            focus_ = Field::none;
            break;
        default: break;
        }
        ++state_;
        return;
    }
    if (&panel == &room_) {
        switch (hot.action) {
        case a_field: focus_ = hot.arg == 0 ? Field::room_title : Field::room_pass; break;
        case a_limit: limit_ = hot.arg; break;
        case a_public:
            public_ = hot.arg != 0;
            if (public_ && focus_ == Field::room_pass) focus_ = Field::room_title;
            break;
        case a_ok: submit_room(ctx); break;
        case a_cancel:
            room_.place.visible = false;
            focus_ = Field::none;
            break;
        default: break;
        }
        ++state_;
        return;
    }
    if (&panel == &titles_) {
        if (hot.action == a_title && s) s->change_title(std::uint32_t(hot.arg)); // selectTitle
        return;
    }
    if (&panel == &guild_ && s) {
        // CZ_REQ_GUILD_MENU 4 (expulsion list) / 0 (basic info and castles).
        if (hot.action == a_refresh_bans) s->request_guild_info(4);
        if (hot.action == a_refresh_info) s->request_guild_info(0);
    }
}

// --- drawing ----------------------------------------------------------------------

void SocialWindows::refresh_mini(std::uint32_t aid, Panel& panel, const WindowContext& ctx) {
    // PartyMemberExternal.html: crown for the leader, name, level / job,
    // map, HP bar and text, the dead state.
    const PartyState::Member* m = nullptr;
    if (ctx.social && ctx.social->party) {
        if (const auto it = ctx.social->party->members.find(aid); it != ctx.social->party->members.end()) m = &it->second;
    }
    const std::string title = m ? (m->info.leader ? "★ " : "") + m->info.name : "?";
    // review U6: rebuilt only when what it shows changed (it used to be
    // redrawn every frame); the stale check covers a new interface scale.
    std::string key = title;
    if (m) {
        const auto& i = m->info;
        key += "/" + std::to_string(i.level) + "/" + std::to_string(i.job) + "/" + std::to_string(int(i.online)) + "/" +
               i.map + "/" + std::to_string(m->hp) + "/" + std::to_string(m->max_hp) + "/" + std::to_string(int(m->dead));
    }
    auto& drawn = mini_drawn_[aid];
    if (key == drawn && panel.width()) return;
    drawn = key;
    auto& out = panel.begin(ctx.text, mini_w, mini_h, title, "");
    if (!m) return;
    const auto& info = m->info;
    const int y = title_h + 3;
    const auto who = "Lv" + std::to_string(info.level) + " " + job_name(info.job);
    panel.label(ctx.text, pad, y, who, info.online ? white : dim, 11);
    const int room = mini_w - 2 * pad - 8 - ctx.text.measure(who, 11);
    const auto place = info.online ? map_titles::end_of(map_titles::of(info.map), [&](const std::string& s) {
                                         return ctx.text.measure(s, 11) <= room;
                                     })
                                   : std::string("離線");
    panel.label_right(ctx.text, mini_w - pad, y, place, dim, 11);
    if (info.online && m->max_hp > 0) {
        bar(out, pad, y + 17, 100, 7, double(m->hp) / double(m->max_hp), m->dead ? ro::Rgba{120, 120, 120, 255} : hp_fill);
        panel.label_right(ctx.text, mini_w - pad, y + 14, std::to_string(m->hp) + "/" + std::to_string(m->max_hp), dim, 10);
    }
    if (m->dead) panel.label(ctx.text, pad + 104, y + 14, "死亡", red, 11);
}

void SocialWindows::draw(const WindowContext& ctx, const std::function<void(const ro::RasterImage&, float, float)>& put) {
    auto* s = ctx.social;
    const auto show = [&](Panel& p) {
        if (p.place.visible) put(p.image(), std::round(p.place.x), std::round(p.place.y));
    };
    // Small party windows (only for members still in the party).
    if (s && s->party) std::erase_if(minis_, [&](const auto& m) { return !s->party->members.contains(m.first); });
    std::erase_if(mini_drawn_, [&](const auto& m) { return !minis_.contains(m.first); }); // review U6
    for (auto& [aid, mini] : minis_) {
        refresh_mini(aid, mini, ctx);
        show(mini);
    }
    if (setup_.place.visible && s) {
        const unsigned stamp = state_ * 31u + s->party_version;
        if (stamp != drawn_setup_ || !setup_.width()) {
            drawn_setup_ = stamp;
            const bool editable = mode_ != Mode::setup || s->party_leader();
            const std::string title = mode_ == Mode::setup    ? s->msg(291, "隊伍設定")
                                      : mode_ == Mode::create ? s->msg(2054, "組隊")
                                                              : s->msg(2056, "邀請加入隊伍");
            const int w = 280, h = mode_ == Mode::invite ? title_h + 90 : mode_ == Mode::create ? title_h + 196 : title_h + 186;
            setup_.begin(ctx.text, w, h, title, "");
            int y = title_h + 8;
            if (mode_ != Mode::setup) {
                setup_.label(ctx.text, pad, y, mode_ == Mode::create ? s->msg(2057, "登錄隊名") : s->msg(2058, "被邀請之角色名稱"), dim);
                y += 18;
                setup_.field(ctx.text, pad, y, w - 2 * pad, party_name_.value, focus_ == Field::party_name, a_field);
                y += 30;
            }
            const auto pair = [&](const std::string& head, int action, int value, const std::string& a, const std::string& b) {
                setup_.label(ctx.text, pad, y, head, dim);
                y += 18;
                const int bw = (w - 2 * pad - 8) / 2;
                setup_.button(ctx.text, pad, y, bw, 22, mark(value == 0) + a, action, 0, editable, value == 0);
                setup_.button(ctx.text, pad + bw + 8, y, bw, 22, mark(value == 1) + b, action, 1, editable, value == 1);
                y += 30;
            };
            if (mode_ == Mode::setup) pair(s->msg(292, "經驗值分配方式"), a_exp, int(exp_), s->msg(287, "各自取得"), s->msg(288, "均等分配"));
            if (mode_ != Mode::invite) {
                pair(s->msg(293, "道具蒐集方式"), a_pickup, pickup_, s->msg(289, "各自取得"), s->msg(290, "隊伍隊員全體共有"));
                pair(s->msg(738, "物品分配方式"), a_division, division_, s->msg(739, "各自取得"), s->msg(740, "均等分配"));
            }
            if (mode_ == Mode::setup && !editable) setup_.label(ctx.text, pad, y - 4, "只有隊長能變更", dim, 11);
            setup_.button(ctx.text, w - pad - 128, h - 30, 60, 22, "確定", a_ok, 0, editable);
            setup_.button(ctx.text, w - pad - 62, h - 30, 60, 22, "取消", a_cancel);
        }
    }
    if (room_.place.visible) {
        if (state_ != drawn_room_ || !room_.width()) {
            drawn_room_ = state_;
            constexpr int w = 300, h = title_h + 186;
            room_.begin(ctx.text, w, h, s ? s->msg(125, "做聊天室") : "做聊天室", "Alt+C");
            int y = title_h + 8;
            room_.label(ctx.text, pad, y, "名稱", dim);
            room_.field(ctx.text, pad + 44, y - 3, w - 2 * pad - 44, room_title_.value, focus_ == Field::room_title, a_field, 0);
            y += 28;
            room_.label(ctx.text, pad, y, "人數", dim);
            int x = pad + 44;
            for (const int limit : {20, 12, 8, 4, 2}) { // ChatRoomCreate.html select.limit
                room_.button(ctx.text, x, y - 3, 40, 22, mark(limit_ == limit) + std::to_string(limit), a_limit, limit, true, limit_ == limit);
                x += 44;
            }
            y += 28;
            room_.label(ctx.text, pad, y, "種類", dim);
            room_.label(ctx.text, pad + 44, y, s ? s->msg(130, "聊天室") : "聊天室", white);
            y += 26;
            room_.button(ctx.text, pad, y - 3, 70, 22, mark(public_) + (s ? s->msg(201, "公開") : "公開"), a_public, 1, true, public_);
            room_.button(ctx.text, pad + 76, y - 3, 70, 22, mark(!public_) + (s ? s->msg(200, "未公開") : "未公開"), a_public, 0,
                         true, !public_);
            y += 28;
            if (!public_) {
                room_.label(ctx.text, pad, y, "密碼", dim);
                room_.field(ctx.text, pad + 44, y - 3, w - 2 * pad - 44, std::string(room_pass_.value.size(), '*'),
                            focus_ == Field::room_pass, a_field, 1);
            }
            y += 28;
            if (!room_error_.empty()) room_.label(ctx.text, pad, y - 6, room_error_, red, 12);
            room_.button(ctx.text, w - pad - 128, h - 30, 60, 22, "確定", a_ok);
            room_.button(ctx.text, w - pad - 62, h - 30, 60, 22, "取消", a_cancel);
        }
    }
    if (titles_.place.visible && s) {
        const unsigned stamp = s->title_version * 131u + (ctx.world ? unsigned(ctx.world->achievements.size()) : 0u);
        if (stamp != drawn_titles_ || !titles_.width()) {
            drawn_titles_ = stamp;
            // EquipmentCommon.js loadTitles: "remove" (msg 2686) and the
            // titles; rathena only accepts those of completed achievements
            // (achievement_get_titles), so those are the ones listed, named by
            // their achievement (titletable.lub is not read by this client).
            std::vector<std::pair<std::uint32_t, std::string>> rows{{0, s->msg(2686, "取消稱號")}};
            if (achievements && ctx.world) {
                for (const auto& [id, state] : ctx.world->achievements) {
                    if (!state.completed) continue;
                    const auto found = achievements->achievements.find(id);
                    if (found == achievements->achievements.end() || !found->second.reward_title) continue;
                    rows.push_back({found->second.reward_title, "#" + std::to_string(found->second.reward_title) + " " + found->second.title});
                }
            }
            constexpr int w = 260;
            const int h = title_h + 30 + int(rows.size()) * (row_h + 4) + 6;
            titles_.begin(ctx.text, w, h, "稱號", "/title");
            const std::string now = s->title ? (*s->title ? "#" + std::to_string(*s->title) : "無") : "未知";
            titles_.label(ctx.text, pad, title_h + 6, "目前：" + now, dim, 12);
            int y = title_h + 26;
            for (const auto& [id, label] : rows) {
                titles_.button(ctx.text, pad, y, w - 2 * pad, row_h, label, a_title, int(id), true, s->title && *s->title == id);
                y += row_h + 4;
            }
        }
    }
    if (guild_.place.visible && s) {
        const unsigned stamp = s->guild_version;
        if (stamp != drawn_guild_ || !guild_.width()) {
            drawn_guild_ = stamp;
            constexpr int w = 320;
            const int bans = std::max<int>(1, int(s->ban_list.size()));
            const int h = title_h + 8 + 20 + 20 + 22 + bans * 34 + 22 + 20 + 40;
            guild_.begin(ctx.text, w, h, s->guild && s->guild->id ? "公會：" + s->guild->name : "公會", "/guildinfo");
            int y = title_h + 8;
            // Guild.js updateTabAccess: 0x01 members, 0x02 positions, 0x04 skills,
            // 0x10 expulsion list, 0x40 all guilds, 0x80 notice (clif_guild_masterormember).
            std::string flags = "權限：";
            if (!s->guild_menu) {
                flags += "未知";
            } else {
                static constexpr std::pair<int, const char*> bits[]{{0x01, "成員"}, {0x02, "職位"}, {0x04, "技能"},
                                                                    {0x10, "驅逐名單"}, {0x40, "公會列表"}, {0x80, "公告"}};
                for (const auto& [bit, label] : bits) {
                    if (*s->guild_menu & bit) flags += std::string(label) + " ";
                }
                char hex[16];
                std::snprintf(hex, sizeof hex, "(0x%02x)", unsigned(*s->guild_menu));
                flags += hex;
            }
            guild_.label(ctx.text, pad, y, flags, white, 12);
            y += 22;
            guild_.label(ctx.text, pad, y, "驅逐名單", gold);
            guild_.button(ctx.text, w - pad - 60, y - 3, 60, 20, "更新", a_refresh_bans, 0,
                          s->guild_menu && (*s->guild_menu & 0x10));
            y += 22;
            if (s->ban_list.empty()) {
                guild_.label(ctx.text, pad, y, "（沒有資料）", dim, 12);
                y += 34;
            }
            for (const auto& banned : s->ban_list) {
                guild_.label(ctx.text, pad, y, banned.name.empty() ? s->msg(581, "無名") : banned.name, white, 12);
                guild_.label_right(ctx.text, w - pad, y, "角色編號 " + std::to_string(banned.char_id), dim, 11);
                guild_.label(ctx.text, pad + 12, y + 15, banned.reason, dim, 11);
                y += 34;
            }
            guild_.label(ctx.text, pad, y, "據點", gold);
            guild_.button(ctx.text, w - pad - 60, y - 3, 60, 20, "更新", a_refresh_info);
            y += 22;
            std::string list;
            for (const auto castle : s->castles) list += (list.empty() ? "" : "、") + std::string("#") + std::to_string(int(castle));
            guild_.label(ctx.text, pad, y, list.empty() ? "（沒有據點）" : "據點編號：" + list, list.empty() ? dim : white, 12);
        }
    }
    if (confirm_.place.visible && confirm_dirty_) {
        confirm_dirty_ = false;
        constexpr int w = 260;
        confirm_.begin(ctx.text, w, title_h + 70, "確認", "");
        confirm_.label(ctx.text, pad, title_h + 10, confirm_text_, white);
        confirm_.button(ctx.text, w - pad - 128, title_h + 38, 60, 22, "確定", a_yes);
        confirm_.button(ctx.text, w - pad - 62, title_h + 38, 60, 22, "取消", a_no);
    }
    if (menu_.place.visible && menu_dirty_) {
        menu_dirty_ = false;
        const int h = title_h + 4 + int(menu_entries_.size()) * row_h + 4;
        menu_.begin(ctx.text, menu_w, h, menu_title_, "");
        int y = title_h + 4;
        for (const auto& [label, entry] : menu_entries_) {
            menu_.button(ctx.text, 4, y, menu_w - 8, row_h - 2, label, a_entry, int(entry));
            y += row_h;
        }
        // Keep it on the screen.
        menu_.place.x = std::clamp(menu_.place.x, 0.f, float(std::max(0, screen_w_ - menu_w)));
        menu_.place.y = std::clamp(menu_.place.y, 0.f, float(std::max(0, screen_h_ - h)));
    }
    for (auto* p : {&setup_, &room_, &titles_, &guild_, &confirm_, &menu_}) show(*p);
}

std::vector<std::pair<std::string, Placement*>> SocialWindows::placements() {
    return {{"PartyHelper", &setup_.place}, {"ChatRoomCreate", &room_.place}, {"Title", &titles_.place},
            {"GuildInfo", &guild_.place}};
}

// --- --ui-test ----------------------------------------------------------------------

bool SocialWindows::knows(const std::string& name) const {
    return name == "context" || name == "confirm" || name == "partysetup" || name == "mini" || name == "chatroom" ||
           name == "title" || name == "guildinfo" || name == "partycreate" || name == "partyinvite";
}

std::optional<std::array<float, 2>> SocialWindows::centre_of(const std::string& name, int action, int arg) const {
    const Panel* p = name == "context"      ? &menu_
                     : name == "confirm"    ? &confirm_
                     : name == "partysetup" ? &setup_
                     : name == "chatroom"   ? &room_
                     : name == "title"      ? &titles_
                     : name == "guildinfo"  ? &guild_
                     : minis_.empty()       ? nullptr
                                            : &minis_.begin()->second;
    if (!p || !p->place.visible) return std::nullopt;
    if (name == "mini") return std::array<float, 2>{p->place.x + 40, p->place.y + 20};
    return p->centre_of(action, arg);
}

void SocialWindows::open(const std::string& what, const WindowContext* ctx) {
    const auto place = [](Panel& p, float x, float y) {
        p.place.visible = true;
        if (p.place.x == 0 && p.place.y == 0) p.place.x = x, p.place.y = y;
    };
    if (what == "chatroom") {
        room_title_.value.clear();
        room_pass_.value.clear();
        room_error_.clear();
        place(room_, 340, 220);
        focus_ = Field::room_title;
    } else if (what == "title") {
        place(titles_, 520, 160);
        // The title in use comes with ZC_ACK_REQNAMEALL2 (clif_name): ask for our own.
        if (ctx && ctx->social && ctx->social->self_aid) ctx->social->ask_own_name();
    } else if (what == "guildinfo") {
        place(guild_, 560, 160);
        if (ctx && ctx->social) ctx->social->request_guild_info(4);
    } else if (what == "partysetup" && ctx) {
        open_setup(Mode::setup, *ctx);
    } else if (what == "partycreate" && ctx) {
        open_setup(Mode::create, *ctx);
    } else if (what == "partyinvite" && ctx) {
        open_setup(Mode::invite, *ctx);
    } else if (what.starts_with("mini ")) {
        const auto aid = std::uint32_t(std::stoul(what.substr(5)));
        auto& mini = minis_[aid];
        mini.place = {true, 8, 190 + float(minis_.size() - 1) * float(mini_h + 4)};
    }
    ++state_;
}
