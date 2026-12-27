#include "ui/game_windows.hpp"
#include "ui/window_stack.hpp" // ui-finish

#include "world/emotions.hpp"

#include <SDL3/SDL_events.h>
#include <SDL3/SDL_timer.h>

#include <algorithm>
#include <cmath>
#include <ctime>
#include <iostream>
#include <map>
#include <sstream>

namespace {

const std::map<std::string, int>& window_names() {
    static const std::map<std::string, int> names{{"quest", 0},  {"pet", 1},     {"homun", 2},   {"merc", 3},
                                                  {"pick", 4},   {"option", 5},  {"emotion", 6}, {"help", 7},
                                                  {"shortcut", 8}, {"homskill", 9}, {"merskill", 10}, {"capture", 11}, {"evolve", 12},
                                                  {"macro", 13}}; // hotkeys
    return names;
}

} // namespace

void GameWindows::load_quest_db(const std::filesystem::path& file) { quest_db.load(file); }

ui::Panel& GameWindows::panel(int id) {
    switch (id) {
    case quest_id: return quest_.panel;
    case pet_id: return pet_.panel;
    case homun_id: return homun_.panel;
    case merc_id: return merc_.panel;
    case pick_id: return pick_.panel;
    case options_id: return options_.panel;
    case emotion_id: return emotion_.panel;
    case shortcut_id: return shortcuts_.panel;
    case homun_skill_id: return homun_skill_.panel;
    case merc_skill_id: return merc_skill_.panel;
    case capture_id: return capture_.panel;
    case evolve_id: return evolve_.panel;
    case macro_id: return macro_window.panel; // hotkeys
    default: return help_.panel;
    }
}

void GameWindows::raise(int id) {
    std::erase(order_, id);
    order_.push_back(id);
    ui_stack::stack().raise("game_windows"); // ui-finish: and the group above the other groups
}

void GameWindows::toggle(int id, WindowData* data) {
    auto& p = panel(id);
    p.place.visible = !p.place.visible;
    if (!p.place.visible) {
        if (id == pet_id) pet_.stop_typing();
        if (id == homun_id) homun_.stop_typing();
        if (id == shortcut_id) shortcuts_.discard();
        if (id == macro_id && macro_window.stop_typing()) ++settings.version; // hotkeys: blur saves
        return;
    }
    raise(id);
    // Opening asks for fresh numbers: CZ_COMMAND_PET 0 (pet_menu: clif_send_petstatus),
    // CZ_COMMAND_MER 0 (hom_menu: clif_hominfo).
    if (data && id == pet_id && data->pet.known) data->pet_command(0);
    if (data && id == homun_id && data->homun.known) data->homun_command(0);
}

bool GameWindows::command(const std::string& line, WindowData* data, std::string& reply) {
    // refactor stage C: the modules first (module_order().command: partials,
    // social, mail_refine, equip_misc, shop_enchant, world_info, graphics).
    for (const auto* module : client::module_order().command) {
        if (module->command(*this, line, reply)) return true;
    }
    // Window commands of this client.
    static const std::map<std::string, int> open{{"/quest", quest_id},     {"/pet", pet_id},       {"/homun", homun_id},
                                                 {"/merc", merc_id},       {"/emotion", emotion_id},
                                                 {"/option", options_id},  {"/help", help_id},     {"/h", help_id},
                                                 {"/cmd", help_id},        {"/commands", help_id},
                                                 {"/homskill", homun_skill_id}, {"/merskill", merc_skill_id}};
    if (const auto found = open.find(line); found != open.end()) {
        toggle(found->second, data);
        return true;
    }
    // roBrowserLegacy src/Controls/ProcessCommand.js toggles; it prints
    // msgstringtable lines (27/28, 31/32, 711/712, 2994/2995), replaced by
    // this client's own words (window_data.hpp msg()).
    auto& s = settings;
    if (line == "/bgm") {
        s.bgm = !s.bgm;
        reply = s.bgm ? "背景音樂：開" : "背景音樂：關";
    } else if (line == "/sound") {
        s.sound = !s.sound;
        reply = s.sound ? "效果音：開" : "效果音：關";
    } else if (line == "/aura") {
        // ProcessCommand.js aura: simplified (1) <-> full (2).
        s.aura = s.aura > 1 ? 1 : 2;
        reply = s.aura > 1 ? "99 級光環：完整" : "99 級光環：簡化";
    } else if (line == "/aura2") {
        // aura2: off (0) <-> on (1).
        s.aura = s.aura ? 0 : 1;
        reply = s.aura ? "99 級光環：開" : "99 級光環：關";
    } else if (line == "/homai" || line == "/homai 0" || line == "/homai 1" || line == "/homai 2") {
        // skill-polish: the client-side homunculus AI (homun_ai.hpp); no
        // such command in roBrowserLegacy, which runs the Lua AI instead.
        s.homun_ai = line.size() > 7 ? line[7] - '0' : (std::clamp(s.homun_ai, 0, 2) + 1) % 3;
        static const char* names[]{"生命體自動戰鬥：關閉", "生命體自動戰鬥：協助主人", "生命體自動戰鬥：協助主人並主動攻擊附近魔物"};
        reply = names[s.homun_ai];
    } else if (line == "/mercai" || line == "/mercai 0" || line == "/mercai 1" || line == "/mercai 2") {
        // verify-companions: the same for the mercenary (this project's own command).
        s.merc_ai = line.size() > 8 ? line[8] - '0' : (std::clamp(s.merc_ai, 0, 2) + 1) % 3;
        static const char* names[]{"傭兵自動戰鬥：關閉", "傭兵自動戰鬥：協助主人", "傭兵自動戰鬥：協助主人並主動攻擊附近魔物"};
        reply = names[s.merc_ai];
    } else if (line == "/fog") {
        s.fog = !s.fog;
        reply = s.fog ? "fog on" : "fog off";
    } else {
        return false;
    }
    ++s.version;
    return true;
}

bool GameWindows::key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) {
    // review full U2: the box that takes typed text takes the keys first,
    // the same one text_input() picks (a module's box, then the macro, pet
    // and homunculus boxes); then the shortcut being recorded; only then the
    // modules' shortcuts (Alt+C, Ctrl+B, Esc, ...).
    for (const auto* module : client::module_order().text_input) {
        if (module->typing(*this)) {
            module->key(*this, key, mod, ctx);
            return true;
        }
    }
    if (macro_window.typing()) {
        // hotkeys: ShortCuts.js onKeyDown, Escape leaves the box (blur saves
        // it); Enter does the same here (inference: a one-line box).
        if (key == SDLK_RETURN || key == SDLK_KP_ENTER || key == SDLK_ESCAPE) {
            if (macro_window.stop_typing()) ++settings.version;
        } else if (key == SDLK_BACKSPACE) {
            macro_window.backspace();
        }
        return true;
    }
    if (typing()) {
        if (key == SDLK_RETURN || key == SDLK_KP_ENTER) {
            if (pet_.typing()) pet_.submit(ctx);
            else homun_.submit(ctx);
        } else if (key == SDLK_ESCAPE) {
            pet_.stop_typing();
            homun_.stop_typing();
        } else if (key == SDLK_BACKSPACE) {
            if (pet_.typing()) pet_.backspace();
            else homun_.backspace();
        }
        return true;
    }
    if (shortcuts_.capturing()) {
        shortcuts_.capture(key, mod, bindings);
        return true;
    }
    // refactor stage C: module_order().key (partials, shops_inv, social,
    // mail_refine, shop_enchant, world_info, equip_misc when nothing types).
    for (const auto* module : client::module_order().key) {
        if (module->key(*this, key, mod, ctx)) return true;
    }
    const bool alt = (mod & SDL_KMOD_ALT) != 0, ctrl = (mod & SDL_KMOD_CTRL) != 0;
    if (key == SDLK_ESCAPE && aiming(ctx)) {
        cancel_aim(ctx);
        return true;
    }
    // ShortCutControls.js HomunState Alt+T, MercState Ctrl+T ("AGGRESSIVE"):
    // HomunInformations.js / MercenaryInformations.js toggleAggressive flip
    // AIDriver.HOM_AGGRESSIVE / MER_AGGRESSIVE (AIDriver.js GetActors: also
    // attack the nearest monster). Here: the client AI (homun_ai.hpp) between
    // 2 (assist + attack nearby) and 1 (assist only); from 0 (off) it goes to
    // 2. The chat line is this project's own (roBrowser shows nothing).
    // Follow / standby stay on the skill window's buttons. verify-companions.md.
    if ((alt || ctrl) && key == SDLK_T) {
        toggle_companion_ai(alt, ctx);
        return true;
    }
    // roBrowserLegacy src/Preferences/ShortCutControls.js: Quest Alt+U,
    // PetInfo Alt+J, HomunInfo Alt+R, MercInfo Ctrl+R, Emotions Alt+L.
    // Alt+O (settings) and Alt+/ (commands) are this client's own.
    int id = -1;
    if (alt && key == SDLK_U) id = quest_id;
    else if (alt && key == SDLK_J) id = pet_id;
    else if (alt && key == SDLK_R) id = homun_id;
    else if (ctrl && key == SDLK_R) id = merc_id;
    else if (alt && key == SDLK_L) id = emotion_id;
    else if (alt && key == SDLK_O) id = options_id;
    else if (alt && key == SDLK_SLASH) id = help_id;
    if (id >= 0) {
        toggle(id, ctx.data);
        return true;
    }
    if (key == SDLK_ESCAPE) {
        for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
            if (!panel(*it).place.visible) continue;
            if (*it == pick_id) pick_.cancel_pick(ctx);
            else if (*it == shortcut_id) toggle(shortcut_id, ctx.data);
            else panel(*it).place.visible = false;
            return true;
        }
    }
    return false;
}

bool GameWindows::translate_key(SDL_Keycode& key, SDL_Keymod& mod, std::optional<std::size_t>* matched) const {
    if (matched) matched->reset();
    if (typing() || shortcuts_.capturing()) return true;
    return bindings.translate(key, mod, matched);
}

std::vector<std::pair<std::string, ui::Placement*>> GameWindows::placements() {
    // roBrowserLegacy component names where there is one.
    return {{"Quest", &quest_.panel.place},           {"PetInformations", &pet_.panel.place},
            {"HomunInformations", &homun_.panel.place}, {"MercenaryInformations", &merc_.panel.place},
            {"Option", &options_.panel.place},        {"Emoticons", &emotion_.panel.place},
            {"CommandHelp", &help_.panel.place},      {"ShortCutOption", &shortcuts_.panel.place},
            {"ShortCuts", &macro_window.panel.place}, // hotkeys
            {"Plugins", &plugin_ui.place()}};
}

bool GameWindows::typing() const {
    if (pet_.typing() || homun_.typing() || macro_window.typing()) return true;
    for (const auto* module : client::module_order().typing) {
        if (module->typing(*this)) return true;
    }
    return false;
}

void GameWindows::text_input(const std::string& utf8) {
    // refactor stage C: module_order().text_input (partials, social,
    // mail_refine, shop_enchant, world_info): the first one typing takes it.
    for (const auto* module : client::module_order().text_input) {
        if (module->text_input(*this, utf8)) return;
    }
    if (pet_.typing()) pet_.type(utf8);
    else if (homun_.typing()) homun_.type(utf8);
    else if (macro_window.typing()) macro_window.type(utf8); // hotkeys
}

bool GameWindows::contains(float x, float y) const {
    if (basic_menu.panel.contains(x, y)) return true; // ui-polish
    // refactor stage C: module_order().contains (shop_enchant includes the
    // cash shop / roulette buttons).
    for (const auto* module : client::module_order().contains) {
        if (module->contains(*this, x, y)) return true;
    }
    for (int id = 0; id < count; ++id) {
        if (const_cast<GameWindows*>(this)->panel(id).contains(x, y)) return true;
    }
    return false;
}

void GameWindows::toggle_companion_ai(bool homun, const WindowContext& ctx) {
    int& mode = homun ? settings.homun_ai : settings.merc_ai;
    mode = mode == 2 ? 1 : 2;
    ++settings.version;
    const std::string text = std::string(homun ? "生命體" : "傭兵") +
                             (mode == 2 ? "主動攻擊：開（協助主人並攻擊附近魔物）" : "主動攻擊：關（只協助主人）");
    if (ctx.companions) ctx.companions->say(text, {255, 220, 120, 255});
    std::cerr << "hotkeys: " << (homun ? "HomunState" : "MercState") << " ai " << mode << '\n';
}

void GameWindows::after_social_click(const WindowContext& ctx) {
    // social: menu entries that open other windows.
    const auto request = social.take_request();
    using Kind = SocialWindows::Request::Kind;
    if (request.kind == Kind::whisper) partials.open("whisper " + request.name);
    if (request.kind == Kind::pet_window && !pet_.panel.place.visible) toggle(pet_id, ctx.data);
    // companion-menu: View Status opens (not toggles) the window, Feed sends
    // CZ_COMMAND_MER 1 like the window's button, Assist / Stand By as Alt+T.
    if (request.kind == Kind::homun_window && !panel(homun_id).place.visible) toggle(homun_id, ctx.data);
    if (request.kind == Kind::merc_window && !panel(merc_id).place.visible) toggle(merc_id, ctx.data);
    if (request.kind == Kind::homun_feed && ctx.data) ctx.data->homun_command(1);
    if (request.kind == Kind::homun_ai || request.kind == Kind::merc_ai) {
        toggle_companion_ai(request.kind == Kind::homun_ai, ctx);
    }
}

void GameWindows::after_equip_misc_click(const WindowContext& ctx) {
    // equip_misc: Escape's settings / shortcut buttons open these windows.
    const auto request = equip_misc.take_request();
    if (request == EquipMiscWindows::Request::settings && !options_.panel.place.visible) toggle(options_id, ctx.data);
    if (request == EquipMiscWindows::Request::hotkeys && !shortcuts_.panel.place.visible) toggle(shortcut_id, ctx.data);
}

bool GameWindows::mouse_down(float x, float y, int clicks, const WindowContext& ctx) {
    // ui-finish: the top window of every group under the mouse takes the
    // click (window_stack.hpp).
    const auto top = top_window ? top_window(x, y) : std::nullopt;
    if (top && !owns_layer(*top)) {
        // One of ClientApp's windows is on top. BasicInfo's menu buttons are
        // drawn with BasicInfo; the modules still get a click elsewhere, as
        // before (ContextMenu.js closes the menu, a whisper box loses the caret).
        if (*top == "basic_info" && polish_mouse_down(x, y, ctx)) return true;
        constexpr float away = -1e9f;
        for (const auto* module : client::module_order().mouse_down) module->mouse_down(*this, away, away, clicks, ctx);
        return false;
    }
    // refactor stage C: module_order().mouse_down; bugfix 2: the reverse of
    // draw, top first (partials, social, shops_inv, shop_enchant, equip_misc,
    // mail_refine, graphics, world_info); ui-finish: in the stack's order,
    // with GameWindows' own panels as one group among them.
    for (const auto& key : layers_top_first()) {
        if (key == "game_windows") {
            if (panels_mouse_down(x, y, clicks, ctx)) return true;
            continue;
        }
        for (const auto* module : client::module_order().mouse_down) {
            if (module->name() == key && module->mouse_down(*this, x, y, clicks, ctx)) return true;
        }
    }
    if (polish_mouse_down(x, y, ctx)) return true; // ui-polish: BasicInfo menu, under the windows
    // partials: the cash shop / roulette buttons last, and not where
    // main.cpp's windows cover them.
    if (!top && !(covered_by_main && covered_by_main(x, y)) && shop_enchant.icons_mouse_down(x, y, ctx)) return true;
    // gps: the GPS / 取消 / 指令 buttons, also under every window.
    if (!top && !(covered_by_main && covered_by_main(x, y)) && world_info.buttons_mouse_down(x, y, ctx)) {
        if (world_info.take_npc_click()) { // minimap-markers: the NPC button
            settings.minimap_npcs = !settings.minimap_npcs;
            ++settings.version;
        }
        return true;
    }
    if (!top && !(covered_by_main && covered_by_main(x, y)) && plugin_ui.buttons_mouse_down(x, y)) return true; // plugins
    return false;
}

bool GameWindows::panels_mouse_down(float x, float y, int clicks, const WindowContext& ctx) {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        const int id = *it;
        auto& p = panel(id);
        if (!p.contains(x, y)) continue;
        raise(id);
        // hotkeys: a click anywhere but the emoticon list or another macro box blurs the macro box.
        const auto hot = p.hot_at(x, y);
        if (id != emotion_id && !(id == macro_id && hot && hot->action == hotkeys::MacroWindow::field) &&
            macro_window.stop_typing()) {
            ++settings.version;
        }
        if (hot) {
            on_hot(id, *hot, clicks, ctx);
        } else {
            // A click elsewhere ends name editing.
            if (id == pet_id) pet_.stop_typing();
            if (id == homun_id) homun_.stop_typing();
            p.place.start_drag(x, y, p.width());
        }
        return true;
    }
    return false;
}

void GameWindows::on_hot(int id, const ui::Hot& hot, int clicks, const WindowContext& ctx) {
    if (hot.action == ui::Panel::close && id != pick_id) {
        if (id == capture_id) {
            if (ctx.companions && ctx.companions->capture == CompanionData::Capture::none) toggle(id, ctx.data);
            else capture_.on_hot({{}, CaptureWindow::cancel, 0}, ctx);
            return;
        }
        toggle(id, ctx.data);
        return;
    }
    switch (id) {
    case quest_id: quest_.on_hot(hot, ctx); break;
    case pet_id:
        if (hot.action == PetWindow::evolve) {
            // PetInformations.js reqEvolution: below 1000 intimacy only msg 2576.
            if (ctx.data && ctx.data->pet.intimacy < 1000 && ctx.companions) {
                ctx.companions->say("親密度要「忠誠」才能進化", {255, 120, 120, 255});
            } else if (!evolve_.panel.place.visible) {
                toggle(evolve_id, ctx.data);
            }
            break;
        }
        pet_.on_hot(hot, ctx);
        break;
    case homun_id:
        if (hot.action == HomunWindow::skills) toggle(homun_skill_id, ctx.data);
        else homun_.on_hot(hot, ctx);
        break;
    case merc_id:
        if (hot.action == MercWindow::skills) toggle(merc_skill_id, ctx.data);
        else merc_.on_hot(hot, ctx);
        break;
    case homun_skill_id:
    case merc_skill_id: {
        auto& window = id == homun_skill_id ? homun_skill_ : merc_skill_;
        if (auto aim = window.on_hot(hot, ctx)) aim_ = std::move(aim);
        break;
    }
    case capture_id: capture_.on_hot(hot, ctx); break;
    case evolve_id: evolve_.on_hot(hot, ctx); break;
    case pick_id: pick_.on_hot(hot, ctx, clicks); break;
    case options_id:
        if (hot.action == SettingsWindow::shortcuts) toggle(shortcut_id, ctx.data);
        else options_.on_hot(hot, settings);
        break;
    case shortcut_id:
        if (shortcuts_.on_hot(hot, bindings)) ++settings.version; // main.cpp saves the preferences
        break;
    case emotion_id:
        // Emoticons.js: a click sends the emotion; onSelectEmoticon puts
        // "/command" into the focused macro box instead (hotkeys).
        if (hot.action == EmotionMenu::emote && macro_window.typing()) {
            for (const auto& emotion : emotions) {
                if (emotion.type == hot.arg && !emotion.commands[0].empty()) {
                    macro_window.set_focused_text("/" + std::string(emotion.commands[0]));
                    break;
                }
            }
        } else if (hot.action == EmotionMenu::emote && ctx.data) {
            ctx.data->emote(std::uint8_t(hot.arg));
        } else {
            emotion_.on_hot(hot);
        }
        break;
    case macro_id: // hotkeys: ShortCuts.js footer button -> Emoticons.onShortCut TOGGLE
        if (macro_window.on_hot(hot) == hotkeys::MacroWindow::emoticons) toggle(emotion_id, ctx.data);
        break;
    case help_id: help_.on_hot(hot); break;
    default: break;
    }
}

void GameWindows::mouse_up() {
    for (const auto* module : client::module_order().mouse_up) module->mouse_up(*this); // refactor stage C
    for (int id = 0; id < count; ++id) panel(id).place.dragging = false;
}

void GameWindows::set_screen_size(int screen_w, int) {
    shop_enchant.set_screen_width(screen_w);
    mail_refine.set_screen_width(screen_w);
    world_info.set_screen_width(screen_w); // gps: the button column
    plugin_ui.set_screen_width(screen_w);
}

void GameWindows::mouse_move(float x, float y, int screen_w, int screen_h) {
    // refactor stage C: module_order().mouse_move.
    for (const auto* module : client::module_order().mouse_move) module->mouse_move(*this, x, y, screen_w, screen_h);
    for (int id = 0; id < count; ++id) {
        auto& p = panel(id);
        p.place.drag_to(x, y, p.width(), p.height(), screen_w, screen_h);
    }
}

bool GameWindows::wheel(float x, float y, float dy) {
    // ui-finish: only when the top window under the mouse is one of these.
    const auto top = top_window ? top_window(x, y) : std::nullopt;
    if (top && !owns_layer(*top)) return false;
    // refactor stage C: module_order().wheel (social, mail_refine and
    // shop_enchant only swallow it over their windows); ui-finish: in the
    // stack's order, the panels as one group.
    for (const auto& key : layers_top_first()) {
        if (key == "game_windows") {
            // review full A6: the top panel under the mouse (order_, last on
            // top, as draw() and panels_mouse_down()); only the quest and
            // command windows scroll, the others take the wheel and keep it.
            for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
                if (!panel(*it).contains(x, y)) continue;
                if (*it == quest_id) quest_.scroll(dy > 0 ? 1 : -1);
                else if (*it == help_id) help_.scroll(dy > 0 ? 1 : -1);
                return true;
            }
            continue;
        }
        for (const auto* module : client::module_order().wheel) {
            if (module->name() == key && module->wheel(*this, x, y, dy)) return true;
        }
    }
    return contains(x, y);
}

void GameWindows::draw(const WindowContext& ctx, std::uint32_t now_s,
                       const std::function<void(const ro::RasterImage&, float, float)>& put) {
    last_ctx_.emplace(ctx); // equip_misc: commands have no context
    ui_stack::tag("basic_info"); // ui-finish: the menu goes up and down with BasicInfo
    polish_draw(ctx, put); // ui-polish: BasicInfo menu, under the windows
    ui_stack::tag("game_windows"); // ui-finish: the panels below as one group
    if (!emotion_.icon) emotion_.icon = [this](int action) { return equip_misc.emotion_icon(action); }; // equip_misc
    pick_.refresh(ctx);
    // ZC_START_CAPTURE opens the capture window (Pet.js onStartCapture).
    if (ctx.companions && ctx.companions->capture_version != capture_seen_) {
        capture_seen_ = ctx.companions->capture_version;
        if (ctx.companions->capture != CompanionData::Capture::none && !capture_.panel.place.visible) {
            toggle(capture_id, ctx.data);
        }
    }
    if (pick_.open() && order_.back() != pick_id) raise(pick_id);
    // partials: the slot machine stands in for the capture window's later steps.
    if (partials.slot_machine_shown()) capture_.panel.place.visible = false;
    for (const int id : order_) {
        auto& p = panel(id);
        if (!p.place.visible) continue;
        switch (id) {
        case quest_id: quest_.refresh(ctx, quest_db, now_s); break;
        case pet_id: pet_.refresh(ctx); break;
        case homun_id: homun_.refresh(ctx); break;
        case merc_id: merc_.refresh(ctx, now_s); break;
        case options_id: options_.refresh(ctx.text, settings); break;
        case emotion_id: emotion_.refresh(ctx.text); break;
        case help_id: help_.refresh(ctx.text); break;
        case shortcut_id: shortcuts_.refresh(ctx.text, bindings); break;
        case homun_skill_id: homun_skill_.refresh(ctx); break;
        case merc_skill_id: merc_skill_.refresh(ctx); break;
        case capture_id: capture_.refresh(ctx); break;
        case evolve_id: evolve_.refresh(ctx); break;
        case macro_id: macro_window.refresh(ctx.text); break; // hotkeys
        default: break;
        }
        put(p.image(), std::round(p.place.x), std::round(p.place.y));
    }
    // refactor stage C: module_order().draw, later ones on top (world_info,
    // graphics, mail_refine, equip_misc, shop_enchant, shops_inv, social:
    // menus above the windows they came from, partials).
    for (const auto* module : client::module_order().draw) {
        ui_stack::tag(module->name()); // ui-finish: each module is a group of its own
        module->draw(*this, ctx, now_s, put);
    }
}

void GameWindows::draw_under(const WindowContext& ctx,
                             const std::function<void(const ro::RasterImage&, float, float)>& put) {
    // refactor stage C: module_order().draw_under (partials: the map name;
    // shop_enchant: CashShopIcon).
    world_info.npcs_shown = settings.minimap_npcs; // minimap-markers: the NPC button's light
    for (const auto* module : client::module_order().draw_under) module->draw_under(*this, ctx, put);
}

std::optional<CompanionAim> GameWindows::aiming(const WindowContext& ctx) const {
    if (ctx.companions && ctx.companions->capture == CompanionData::Capture::picking) {
        return CompanionAim{CompanionAim::Kind::capture, CompanionData::homun, 0, false, "捕捉寵物"};
    }
    return aim_;
}

void GameWindows::aim_unit(std::uint32_t gid, const WindowContext& ctx) {
    const auto aim = aiming(ctx);
    if (!aim || !ctx.companions) return;
    auto& data = *ctx.companions;
    switch (aim->kind) {
    case CompanionAim::Kind::capture: data.pick_capture_target(gid); break;
    case CompanionAim::Kind::attack: data.attack(aim->who, gid); break;
    case CompanionAim::Kind::skill:
        if (!aim->ground) data.use_skill(aim->who, aim->skill, gid);
        break;
    default: break;
    }
    aim_.reset();
}

void GameWindows::aim_cell(ro::GridPoint cell, const WindowContext& ctx) {
    const auto aim = aiming(ctx);
    if (!aim || !ctx.companions) return;
    if (aim->kind == CompanionAim::Kind::move) ctx.companions->move(aim->who, cell);
    if (aim->kind == CompanionAim::Kind::skill && aim->ground) ctx.companions->use_skill_ground(aim->who, aim->skill, cell);
    // A capture needs a monster: a click on the ground keeps waiting.
    if (aim->kind != CompanionAim::Kind::capture) aim_.reset();
}

void GameWindows::cancel_aim(const WindowContext& ctx) {
    if (ctx.companions && ctx.companions->capture == CompanionData::Capture::picking) ctx.companions->cancel_capture();
    aim_.reset();
}

// --ui-test steps, separated by ';':
//   wait MS                 pause before the next step
//   say TEXT                type a chat line (also "@..." GM commands and "/..." commands)
//   open NAME               toggle a window: quest pet homun merc option emotion help
//   click NAME ACTION [ARG] click the button with that action number (and arg) in a window
//   dclick NAME ACTION [ARG] the same with a double click
//   use ITEM_ID             double-click that item in the bag (cards open the card dialog)
//   target monster          click the monster nearest to the hero (skill / capture targets)
//   target cell DX DY       click the cell at the hero + (DX, DY)
//   alt monster|cell DX DY  the same with Alt held (left click: mercenary order)
//   altright monster|cell DX DY  Alt + right click (homunculus order)
//   shot FILE               save a screenshot (BMP) of the next frame
//   key COMBO               press a key, e.g. "key Alt+E", "key F2" (KeyCombo::parse names)
//   drag X1 Y1 X2 Y2        drag with the left button from one screen point to another
//   type TEXT               type into the focused mail box field (mail_refine)
//   enter                   press Enter in that field (mail_refine)
//   backspace [N]           press Backspace N times in that field (mail_refine)
//   bag ITEM_ID             double-click that item in the bag for the mail / refine windows
//   (open / click also take mail, mailread, mailwrite, refine, mailicon)
//   (and escape, equipbar, viewequip, switchequip, compare, preview, skilldesc,
//    chatset, make, book: equip_misc_windows.hpp)
//   rskill ID X Y           right click on a skill row (equip_misc: skill description)
//   rbag ITEM_ID            right click on that bag item (equip_misc: compare / book)
//   sbag ITEM_ID            double-click it into the open switch window (equip_misc)
//   (open takes cashshop, roulette, changecart, vendreport, guildcreate, guildbreak;
//    click takes shopicons, cashshop, roulette, enchant, grade, reform, laphine,
//    laphineupg, changecart, cartdeco, vendreport, guildcomp; type / enter /
//    backspace / bag also reach these windows) (shop_enchant)
//   (open / click also take worldmap, navi, achievement, bank, attendance, clan,
//    reputation, sense, goldpc, captcha, captchapreview, captchaselect,
//    questhelp; type / enter / backspace go to their focused box first) (world_info)
//   (open takes iteminfo ITEM_ID, whisper NAME, airship MAP; click takes
//    iteminfo, whisper, airship, forge, prompt, slot; type / enter /
//    backspace go to a focused whisper box first; rbag also opens ItemInfo;
//    bag also feeds the forging step) (partials)
//   (click takes store, expand, materials: shops_inv_windows.hpp) (shops_inv)
//   (open takes chatroom, title, guildinfo, partysetup, partycreate, partyinvite, mini AID; click takes
//    context, confirm, partysetup, mini, chatroom, title, guildinfo; type /
//    enter / backspace go to their focused box) (social)
//   rtarget player [NAME]|pet|party ROW|cell DX DY  right click there (social: context menus)
//   text TEXT               push TEXT as typed text (SDL_EVENT_TEXT_INPUT; e.g. the chat line) (hotkeys)
//   (open / click also take macro: the ShortCuts window, Alt+M; type / enter /
//    backspace go to its focused box first) (hotkeys)
//   quit                    end the program
void GameWindows::set_test_script(const std::string& script) {
    std::stringstream in(script);
    std::string step;
    while (std::getline(in, step, ';')) {
        step.erase(0, step.find_first_not_of(' '));
        if (!step.empty()) script_.push_back(step);
    }
}

std::optional<GameWindows::TestStep> GameWindows::next_test_step(double now_ms) {
    if (script_.empty()) return std::nullopt;
    if (script_at_ < 0) script_at_ = now_ms;
    if (now_ms < script_at_) return std::nullopt;
    const std::string step = script_.front();
    std::stringstream in(step);
    std::string verb;
    in >> verb;
    std::string rest;
    std::getline(in, rest);
    rest.erase(0, rest.find_first_not_of(' '));
    TestStep out;
    const auto done = [&](double delay = 300) {
        script_.pop_front();
        script_at_ = now_ms + delay;
    };
    if (verb == "wait") {
        done(std::stod(rest));
        return std::nullopt;
    }
    if (macro_window.typing() && (verb == "type" || verb == "enter" || verb == "backspace")) { // hotkeys: macro box
        if (verb == "type") macro_window.type(rest);
        else if (verb == "enter" && macro_window.stop_typing()) ++settings.version;
        else if (verb == "backspace") for (int i = rest.empty() ? 1 : std::stoi(rest); i > 0; --i) macro_window.backspace();
        done();
        return std::nullopt;
    }
    if (verb == "open" && partials.knows(rest)) { // partials: iteminfo ID, whisper NAME, airship MAP
        partials.open(rest);
        done();
        return std::nullopt;
    }
    if (verb == "open" && social.knows(rest.substr(0, rest.find(' ')))) { // social: chatroom, title, guildinfo, partysetup, mini AID
        social.open(rest, last_ctx_ ? &*last_ctx_ : nullptr);
        done();
        return std::nullopt;
    }
    if (social.typing() && last_ctx_ && (verb == "type" || verb == "enter" || verb == "backspace")) { // social
        if (verb == "type") social.text_input(rest);
        else if (verb == "enter") social.enter(*last_ctx_);
        else for (int i = rest.empty() ? 1 : std::stoi(rest); i > 0; --i) social.backspace();
        done();
        return std::nullopt;
    }
    if (partials.typing() && (verb == "type" || verb == "enter" || verb == "backspace")) { // partials
        if (verb == "type") partials.text_input(rest);
        else if (verb == "enter") partials.enter();
        else for (int i = rest.empty() ? 1 : std::stoi(rest); i > 0; --i) partials.backspace();
        done();
        return std::nullopt;
    }
    if (graphics.knows(rest) && verb == "open") { // entity-fx
        graphics.open(rest);
        done();
        return std::nullopt;
    }
    if (world_info.knows(rest) && verb == "open") { // world_info
        world_info.open(rest);
        done();
        return std::nullopt;
    }
    if (world_info.typing() && (verb == "type" || verb == "enter" || verb == "backspace")) { // world_info
        if (verb == "type") world_info.text_input(rest);
        else if (verb == "enter") world_info.enter();
        else for (int i = rest.empty() ? 1 : std::stoi(rest); i > 0; --i) world_info.backspace();
        done();
        return std::nullopt;
    }
    if (verb == "open" && (rest == "cashshop" || rest == "roulette" || rest == "changecart" || rest == "vendreport" ||
                           rest == "guildcreate" || rest == "guildbreak")) { // shop_enchant
        shop_enchant.open(rest);
        done();
        return std::nullopt;
    }
    if (equip_misc.knows(rest) && verb == "open") { // equip_misc
        equip_misc.open(rest);
        done();
        return std::nullopt;
    }
    if (verb == "rskill" && last_ctx_) { // equip_misc: right click on a skill (rskill ID X Y)
        std::stringstream args(rest);
        int id = 0;
        float x = 300, y = 200;
        args >> id >> x >> y;
        equip_misc.skill_right_click(std::uint16_t(id), x, y);
        done();
        return std::nullopt;
    }
    if (verb == "rbag" && last_ctx_) { // equip_misc: right click on a bag item (rbag ITEM_ID)
        if (last_ctx_->inventory) {
            for (const auto& [index, item] : *last_ctx_->inventory) {
                if (item.item_id == std::uint32_t(std::stoul(rest))) {
                    partials.bag_right_click(index, *last_ctx_); // partials: ItemInfo
                    equip_misc.bag_right_click(index, *last_ctx_, partials.item_info().panel);
                    break;
                }
            }
        }
        done();
        return std::nullopt;
    }
    if (verb == "sbag" && last_ctx_) { // equip_misc: bag double-click into the open switch window
        if (last_ctx_->inventory) {
            for (const auto& [index, item] : *last_ctx_->inventory) {
                if (item.item_id == std::uint32_t(std::stoul(rest)) && !item.wear_state) {
                    equip_misc.bag_double_click(index, *last_ctx_);
                    break;
                }
            }
        }
        done();
        return std::nullopt;
    }
    if (mail_refine.knows(rest) && verb == "open") { // mail_refine
        mail_refine.open(rest);
        done();
        return std::nullopt;
    }
    if (verb == "type") { // mail_refine: text into the focused box
        if (shop_enchant.typing()) shop_enchant.text_input(rest); // shop_enchant
        else mail_refine.text_input(rest);
        done();
        return std::nullopt;
    }
    if (verb == "enter") { // mail_refine: Enter in the focused box
        if (shop_enchant.typing()) shop_enchant.enter(); // shop_enchant
        else mail_refine.enter();
        done();
        return std::nullopt;
    }
    if (verb == "backspace") { // mail_refine: Backspace N times in the focused box
        for (int i = rest.empty() ? 1 : std::stoi(rest); i > 0; --i) {
            if (shop_enchant.typing()) shop_enchant.backspace(); // shop_enchant
            else mail_refine.backspace();
        }
        done();
        return std::nullopt;
    }
    if (verb == "bag") { // mail_refine: double-click an item in the bag
        mail_refine.bag_item(std::uint32_t(std::stoul(rest)));
        shop_enchant.bag_item(std::uint32_t(std::stoul(rest))); // shop_enchant
        partials.bag_item(std::uint32_t(std::stoul(rest)));     // partials: forging materials
        done();
        return std::nullopt;
    }
    if (verb == "open") {
        if (const auto found = window_names().find(rest); found != window_names().end()) toggle(found->second, nullptr);
        done();
        return std::nullopt;
    }
    if (verb == "key") {
        // Pushed as an SDL event so it goes through main.cpp's key handling
        // (and KeyBindings::translate) like a real press.
        if (const auto combo = KeyCombo::parse(rest)) {
            SDL_Event e{};
            e.type = SDL_EVENT_KEY_DOWN;
            e.key.down = true;
            e.key.key = combo->key;
            e.key.mod = SDL_Keymod((combo->alt ? SDL_KMOD_LALT : 0) | (combo->ctrl ? SDL_KMOD_LCTRL : 0) |
                                   (combo->shift ? SDL_KMOD_LSHIFT : 0));
            SDL_PushEvent(&e);
            std::cerr << "ui-test: key " << combo->label() << '\n';
        } else {
            std::cerr << "ui-test: unknown key '" << rest << "'\n";
        }
        done();
        return std::nullopt;
    }
    if (verb == "text") { // hotkeys: typed text as SDL_EVENT_TEXT_INPUT (the chat line while typing)
        static std::deque<std::string> kept; // the event holds a pointer until it is handled
        kept.push_back(rest);
        if (kept.size() > 16) kept.pop_front();
        SDL_Event e{};
        e.type = SDL_EVENT_TEXT_INPUT;
        e.text.text = kept.back().c_str();
        SDL_PushEvent(&e);
        std::cerr << "ui-test: text " << rest << '\n';
        done();
        return std::nullopt;
    }
    if (verb == "move") { // cursor: the mouse to window coordinates (move X Y), no click
        std::stringstream args(rest);
        SDL_Event m{};
        m.type = SDL_EVENT_MOUSE_MOTION;
        args >> m.motion.x >> m.motion.y;
        SDL_PushEvent(&m);
        std::cerr << "ui-test: move " << m.motion.x << "," << m.motion.y << '\n';
        done();
        return std::nullopt;
    }
    if (verb == "wheel") { // ui-finish: the wheel at window coordinates (wheel X Y DY)
        std::stringstream args(rest);
        SDL_Event e{};
        e.type = SDL_EVENT_MOUSE_WHEEL;
        args >> e.wheel.mouse_x >> e.wheel.mouse_y >> e.wheel.y;
        SDL_PushEvent(&e);
        std::cerr << "ui-test: wheel " << e.wheel.mouse_x << "," << e.wheel.mouse_y << " " << e.wheel.y << '\n';
        done();
        return std::nullopt;
    }
    if (verb == "rpoint") { // ui-finish: a right click at window coordinates (rpoint X Y)
        std::stringstream args(rest);
        SDL_Event e{};
        e.type = SDL_EVENT_MOUSE_BUTTON_DOWN;
        e.button.button = SDL_BUTTON_RIGHT;
        e.button.down = true;
        e.button.clicks = 1;
        args >> e.button.x >> e.button.y;
        SDL_PushEvent(&e);
        SDL_Event u = e;
        u.type = SDL_EVENT_MOUSE_BUTTON_UP;
        u.button.down = false;
        SDL_PushEvent(&u);
        std::cerr << "ui-test: rpoint " << e.button.x << "," << e.button.y << '\n';
        done();
        return std::nullopt;
    }
    if (verb == "drag") {
        std::stringstream args(rest);
        float x1 = 0, y1 = 0, x2 = 0, y2 = 0;
        args >> x1 >> y1 >> x2 >> y2;
        SDL_Event e{};
        e.type = SDL_EVENT_MOUSE_BUTTON_DOWN;
        e.button.button = SDL_BUTTON_LEFT;
        e.button.down = true;
        e.button.clicks = 1;
        e.button.x = x1, e.button.y = y1;
        SDL_PushEvent(&e);
        SDL_Event m{};
        m.type = SDL_EVENT_MOUSE_MOTION;
        m.motion.x = x2, m.motion.y = y2;
        SDL_PushEvent(&m);
        SDL_Event u{};
        u.type = SDL_EVENT_MOUSE_BUTTON_UP;
        u.button.button = SDL_BUTTON_LEFT;
        u.button.x = x2, u.button.y = y2;
        SDL_PushEvent(&u);
        std::cerr << "ui-test: drag " << x1 << "," << y1 << " -> " << x2 << "," << y2 << '\n';
        done();
        return std::nullopt;
    }
    if (verb == "say") {
        out.kind = TestStep::Kind::say;
        out.text = rest;
    } else if (verb == "click" || verb == "dclick") {
        std::stringstream args(rest);
        std::string name;
        int action = 0, arg = -1;
        args >> name >> action;
        if (!(args >> arg)) arg = -1;
        const auto found = window_names().find(name);
        if (mail_refine.knows(name) || equip_misc.knows(name) || shop_enchant.knows(name) ||
            world_info.knows(name) || partials.knows(name) || shops_inv.knows(name) || social.knows(name) || graphics.knows(name)) { // mail_refine, equip_misc, shop_enchant, world_info, partials, shops_inv, social, entity-fx
            const auto at = graphics.knows(name)       ? graphics.centre_of(name, action, arg)
                            : social.knows(name)         ? social.centre_of(name, action, arg)
                            : shops_inv.knows(name)      ? shops_inv.centre_of(name, action, arg) // shops_inv
                            : partials.knows(name)     ? partials.centre_of(name, action, arg)
                            : mail_refine.knows(name)  ? mail_refine.centre_of(name, action, arg)
                            : equip_misc.knows(name)   ? equip_misc.centre_of(name, action, arg)
                            : shop_enchant.knows(name) ? shop_enchant.centre_of(name, action, arg)
                                                       : world_info.centre_of(name, action, arg);
            if (!at) {
                if (click_wait_ < 0) click_wait_ = now_ms;
                if (now_ms - click_wait_ > 5000) {
                    std::cerr << "ui-test: no button for '" << step << "'\n";
                    click_wait_ = -1;
                    done();
                }
                return std::nullopt;
            }
            click_wait_ = -1;
            out.kind = TestStep::Kind::click;
            out.at = *at;
            out.clicks = verb == "dclick" ? 2 : 1;
            done();
            return out;
        }
        if (found == window_names().end()) {
            done();
            return std::nullopt;
        }
        const auto at = panel(found->second).centre_of(action, arg);
        if (!at || !panel(found->second).place.visible) {
            // Not drawn yet: try again next frame, giving up after 5 s.
            if (click_wait_ < 0) click_wait_ = now_ms;
            if (now_ms - click_wait_ > 5000) {
                std::cerr << "ui-test: no button for '" << step << "'\n";
                click_wait_ = -1;
                done();
            }
            return std::nullopt;
        }
        click_wait_ = -1;
        out.kind = TestStep::Kind::click;
        out.at = *at;
        out.clicks = verb == "dclick" ? 2 : 1;
    } else if (verb == "point") { // entity-fx: a click at window coordinates (point X Y)
        std::stringstream args(rest);
        args >> out.at[0] >> out.at[1];
        out.kind = TestStep::Kind::click;
        out.clicks = 1;
    } else if (verb == "move") { // skill-flow: only move the mouse to window coordinates (move X Y)
        std::stringstream args(rest);
        args >> out.at[0] >> out.at[1];
        out.kind = TestStep::Kind::click;
        out.clicks = 0;
    } else if (verb == "use") {
        out.kind = TestStep::Kind::use;
        out.item = std::uint32_t(std::stoul(rest));
    } else if (verb == "target" || verb == "alt" || verb == "altright" || verb == "rtarget" || verb == "hover") {
        // cursor: "hover monster|npc|item|player [NAME]|cell DX DY" only moves the mouse there.
        // social: "rtarget player|pet|party ROW|cell DX DY" right-clicks without Alt.
        std::stringstream args(rest);
        std::string what;
        args >> what;
        out.kind = TestStep::Kind::target;
        out.text = what;
        if (what == "cell") args >> out.offset[0] >> out.offset[1];
        if (what == "party") args >> out.offset[0];
        if (std::string name; what == "player" && args >> name) out.text += " " + name; // social: by name
        out.hover = verb == "hover"; // cursor
        out.alt = verb != "target" && verb != "rtarget" && verb != "hover";
        out.right = verb == "altright" || verb == "rtarget";
    } else if (verb == "cast") { // skill-flow: cast ID self|monster|cell DX DY
        std::stringstream args(rest);
        std::string what = "self";
        args >> out.item >> what;
        out.kind = TestStep::Kind::cast;
        out.text = what;
        if (what == "cell") args >> out.offset[0] >> out.offset[1];
    } else if (verb == "cursor") { // cursor: show cursor type N (Cursor.ACTION) until something changes it
        out.kind = TestStep::Kind::cursor;
        out.item = std::uint32_t(std::stoul(rest));
    } else if (verb == "shot") {
        out.kind = TestStep::Kind::shot;
        out.text = rest;
    } else if (verb == "quit") {
        out.kind = TestStep::Kind::quit;
    }
    done();
    return out;
}
