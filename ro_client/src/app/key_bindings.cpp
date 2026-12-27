#include "app/key_bindings.hpp"

#include "app/preferences.hpp"

#include <SDL3/SDL_keyboard.h>

#include <cstring>

namespace {

KeyCombo plain(SDL_Keycode key) { return {key, false, false, false}; }
KeyCombo alt(SDL_Keycode key) { return {key, true, false, false}; }
KeyCombo ctrl(SDL_Keycode key) { return {key, false, true, false}; }

bool is_modifier(SDL_Keycode key) {
    switch (key) {
    case SDLK_LALT:
    case SDLK_RALT:
    case SDLK_LCTRL:
    case SDLK_RCTRL:
    case SDLK_LSHIFT:
    case SDLK_RSHIFT:
    case SDLK_LGUI:
    case SDLK_RGUI: return true;
    default: return false;
    }
}

} // namespace

std::string KeyCombo::label() const {
    if (!key) return "N/A";
    std::string out;
    if (alt) out += "Alt + ";
    if (ctrl) out += "Ctrl + ";
    if (shift) out += "Shift + ";
    const char* name = SDL_GetKeyName(key);
    out += name && *name ? name : "?";
    return out;
}

std::string KeyCombo::text() const {
    if (!key) return {};
    std::string out;
    if (alt) out += "Alt+";
    if (ctrl) out += "Ctrl+";
    if (shift) out += "Shift+";
    const char* name = SDL_GetKeyName(key);
    out += name ? name : "";
    return out;
}

std::optional<KeyCombo> KeyCombo::parse(const std::string& text) {
    KeyCombo combo;
    if (text.empty()) return combo; // cleared
    std::string rest = text;
    for (bool more = true; more;) {
        more = false;
        for (const auto& [prefix, flag] : {std::pair{"Alt+", &combo.alt}, std::pair{"Ctrl+", &combo.ctrl},
                                           std::pair{"Shift+", &combo.shift}}) {
            if (rest.starts_with(prefix) && rest.size() > std::strlen(prefix)) {
                *flag = true;
                rest = rest.substr(std::strlen(prefix));
                more = true;
            }
        }
    }
    combo.key = SDL_GetKeyFromName(rest.c_str());
    if (combo.key == SDLK_UNKNOWN) return std::nullopt;
    return combo;
}

const std::vector<ShortcutDef>& KeyBindings::defs() {
    // Every entry of ShortCutControls.js, in its order (BattleMode.js
    // getKeyTable: when two entries end up on one combination, the later one
    // wins; WorldMap / Macro10 would both be Alt+0, see Macro10 below), then this client's
    // own ones. F1_1..F4_9: ShortCut EXECUTE0..35 (the hotkey bar's four rows).
    static const std::vector<ShortcutDef> list{
        {"F1_1", "快捷列 1", plain(SDLK_F1)},
        {"F1_2", "快捷列 2", plain(SDLK_F2)},
        {"F1_3", "快捷列 3", plain(SDLK_F3)},
        {"F1_4", "快捷列 4", plain(SDLK_F4)},
        {"F1_5", "快捷列 5", plain(SDLK_F5)},
        {"F1_6", "快捷列 6", plain(SDLK_F6)},
        {"F1_7", "快捷列 7", plain(SDLK_F7)},
        {"F1_8", "快捷列 8", plain(SDLK_F8)},
        {"F1_9", "快捷列 9", plain(SDLK_F9)},
        // ui-polish: rows 2..4 of the bar (EXECUTE9..35).
        {"F2_1", "快捷列 2-1", plain(SDLK_1)},
        {"F2_2", "快捷列 2-2", plain(SDLK_2)},
        {"F2_3", "快捷列 2-3", plain(SDLK_3)},
        {"F2_4", "快捷列 2-4", plain(SDLK_4)},
        {"F2_5", "快捷列 2-5", plain(SDLK_5)},
        {"F2_6", "快捷列 2-6", plain(SDLK_6)},
        {"F2_7", "快捷列 2-7", plain(SDLK_7)},
        {"F2_8", "快捷列 2-8", plain(SDLK_8)},
        {"F2_9", "快捷列 2-9", plain(SDLK_9)},
        {"F3_1", "快捷列 3-1", plain(SDLK_Q)},
        {"F3_2", "快捷列 3-2", plain(SDLK_W)},
        {"F3_3", "快捷列 3-3", plain(SDLK_E)},
        {"F3_4", "快捷列 3-4", plain(SDLK_R)},
        {"F3_5", "快捷列 3-5", plain(SDLK_T)},
        {"F3_6", "快捷列 3-6", plain(SDLK_Y)},
        {"F3_7", "快捷列 3-7", plain(SDLK_U)},
        {"F3_8", "快捷列 3-8", plain(SDLK_I)},
        {"F3_9", "快捷列 3-9", plain(SDLK_O)},
        {"F4_1", "快捷列 4-1", plain(SDLK_A)},
        {"F4_2", "快捷列 4-2", plain(SDLK_S)},
        {"F4_3", "快捷列 4-3", plain(SDLK_D)},
        {"F4_4", "快捷列 4-4", plain(SDLK_F)},
        {"F4_5", "快捷列 4-5", plain(SDLK_G)},
        {"F4_6", "快捷列 4-6", plain(SDLK_H)},
        {"F4_7", "快捷列 4-7", plain(SDLK_J)},
        {"F4_8", "快捷列 4-8", plain(SDLK_K)},
        {"F4_9", "快捷列 4-9", plain(SDLK_L)},
        {"ChatRoom", "建立聊天室", alt(SDLK_C)},
        {"Inventory", "背包", alt(SDLK_E)},
        {"PushCart", "手推車", alt(SDLK_W)},
        {"Guild", "公會", alt(SDLK_G)},
        {"PetInfo", "寵物", alt(SDLK_J)},
        {"Emotions", "表情", alt(SDLK_L)},
        {"WorldMap", "世界地圖", alt(SDLK_0)},
        {"Equipment", "裝備", alt(SDLK_Q)},
        {"WinStats", "能力值", alt(SDLK_A)},
        {"ShortCuts", "巨集視窗", alt(SDLK_M)},
        {"SkillList", "技能", alt(SDLK_S)},
        {"BasicInfo", "基本資訊大小", alt(SDLK_V)},
        {"Friends", "好友", alt(SDLK_H)},
        {"Party", "隊伍", alt(SDLK_Z)},
        {"HomunInfo", "生命體", alt(SDLK_R)},
        {"HomunState", "生命體主動攻擊", alt(SDLK_T)},
        {"MercInfo", "傭兵", ctrl(SDLK_R)},
        {"MercState", "傭兵主動攻擊", ctrl(SDLK_T)},
        {"Quest", "任務", alt(SDLK_U)},
        {"Sit", "坐下／站起", plain(SDLK_INSERT)},
        {"ChatSize", "聊天框高度", plain(SDLK_F10)},
        {"SkillBarSize", "快捷列列數", plain(SDLK_F12)},
        {"Bank", "銀行", ctrl(SDLK_B)},
        {"ClanChat", "氏族", ctrl(SDLK_G)},
        {"Achievement", "成就", alt(SDLK_K)},
        // ShortCuts.js EXECUTE_MACRO_1..0: the chat lines of the macro window.
        {"Macro1", "巨集 1", alt(SDLK_1)},
        {"Macro2", "巨集 2", alt(SDLK_2)},
        {"Macro3", "巨集 3", alt(SDLK_3)},
        {"Macro4", "巨集 4", alt(SDLK_4)},
        {"Macro5", "巨集 5", alt(SDLK_5)},
        {"Macro6", "巨集 6", alt(SDLK_6)},
        {"Macro7", "巨集 7", alt(SDLK_7)},
        {"Macro8", "巨集 8", alt(SDLK_8)},
        {"Macro9", "巨集 9", alt(SDLK_9)},
        // ShortCutControls.js puts Macro10 on Alt+0 too, which would take Alt+0
        // from WorldMap (later entry wins). User decision 2026-12-06: Alt+0 stays
        // the world map, Macro10 starts unbound (docs/3-features/35-movement/354-hotkeys.md).
        {"Macro10", "巨集 0", {}},
        // ShortCuts.js EXECUTE_FLAG_1..9: fixed flag emotions.
        {"Flag1", "旗幟 1", ctrl(SDLK_1)},
        {"Flag2", "旗幟 2", ctrl(SDLK_2)},
        {"Flag3", "旗幟 3", ctrl(SDLK_3)},
        {"Flag4", "旗幟 4", ctrl(SDLK_4)},
        {"Flag5", "旗幟 5", ctrl(SDLK_5)},
        {"Flag6", "旗幟 6", ctrl(SDLK_6)},
        {"Flag7", "旗幟 7", ctrl(SDLK_7)},
        {"Flag8", "旗幟 8", ctrl(SDLK_8)},
        {"Flag9", "旗幟 9", ctrl(SDLK_9)},
        // src/Controls/ScreenShot.js: Alt+P, a key listener of its own (not
        // in ShortCutControls.js); listed here so it can be moved too.
        {"ScreenShot", "截圖", alt(SDLK_P)},
        // This client's own shortcuts (not in roBrowserLegacy).
        {"Option", "設定（本專案）", alt(SDLK_O)},
        {"CommandHelp", "指令說明（本專案）", alt(SDLK_SLASH)},
        {"Minimap", "小地圖（本專案）", ctrl(SDLK_TAB)},
        // hd2d: the HD-2D preset on / off (graphics_option::set_hd2d).
        {"HD2D", "HD-2D 畫面切換（本專案）", alt(SDLK_F11)},
        // smooth58: unit sprite smoothing on / off (graphics_option::toggle_smooth_sprites);
        // Alt+F10 is in neither ShortCutControls.js nor ScreenShot.js.
        {"SmoothSprites", "人物平滑切換（本專案）", alt(SDLK_F10)},
        // Element icons over monsters (graphics_option::toggle_mob_elements); free in the same two files.
        {"MobElements", "魔物屬性圖示切換（本專案）", alt(SDLK_F9)},
        // plugins/plugin_keys.hpp; own choice: nothing here or in Windows uses it, and one hand reaches it.
        {"PluginEmergencyStop", "緊急停止所有外掛（本專案）", {SDLK_F12, false, true, true}},
    };
    return list;
}

KeyBindings::KeyBindings() : custom_(defs().size()) {}

std::optional<std::size_t> KeyBindings::find(std::string_view name) {
    const auto& list = defs();
    for (std::size_t i = 0; i < list.size(); ++i) {
        if (name == list[i].name) return i;
    }
    return std::nullopt;
}

std::optional<KeyCombo> KeyBindings::current(std::string_view name) const {
    if (const auto i = find(name)) return current(*i);
    return std::nullopt;
}

KeyCombo KeyBindings::current(std::size_t i) const { return custom_[i] ? *custom_[i] : defs()[i].init; }

void KeyBindings::set_custom(std::size_t i, std::optional<KeyCombo> combo) {
    if (combo && *combo == defs()[i].init) combo.reset();
    custom_[i] = combo;
}

std::optional<std::size_t> KeyBindings::match(const KeyCombo& pressed) const {
    // BattleMode.js getKeyTable / process: one table keyed by the current
    // combinations, later entries replacing earlier ones on the same key.
    std::optional<std::size_t> found;
    if (!pressed.key) return found;
    for (std::size_t i = 0; i < defs().size(); ++i) {
        if (current(i) == pressed) found = i;
    }
    return found;
}

bool KeyBindings::translate(SDL_Keycode& key, SDL_Keymod& mod, std::optional<std::size_t>* matched) const {
    if (matched) matched->reset();
    if (is_modifier(key)) return true;
    const KeyCombo pressed{key, (mod & SDL_KMOD_ALT) != 0, (mod & SDL_KMOD_CTRL) != 0, (mod & SDL_KMOD_SHIFT) != 0};
    const auto& list = defs();
    if (const auto i = match(pressed)) {
        if (matched) *matched = *i;
        const auto& init = list[*i].init;
        key = init.key;
        mod = SDL_Keymod((init.alt ? SDL_KMOD_LALT : 0) | (init.ctrl ? SDL_KMOD_LCTRL : 0) |
                         (init.shift ? SDL_KMOD_LSHIFT : 0));
        return true;
    }
    // BattleMode.js getKeyName puts every held modifier in the name, so an
    // Alt / Ctrl combination with no entry does nothing (the handlers test
    // "Alt held", which would also take Alt+Shift+E or Ctrl+Alt+E).
    if (pressed.alt || pressed.ctrl) return false;
    for (std::size_t i = 0; i < list.size(); ++i) {
        // The initial combination of a shortcut that now has another key.
        if (custom_[i] && list[i].init == pressed) return false;
    }
    return true;
}

void KeyBindings::load(const Preferences& prefs) {
    const auto& list = defs();
    for (std::size_t i = 0; i < list.size(); ++i) {
        const auto value = prefs.get(std::string("ShortCutControls.") + list[i].name);
        if (!value) continue;
        if (const auto combo = KeyCombo::parse(*value)) set_custom(i, *combo);
    }
}

void KeyBindings::store(Preferences& prefs) const {
    prefs.erase_prefix("ShortCutControls.");
    const auto& list = defs();
    for (std::size_t i = 0; i < list.size(); ++i) {
        if (custom_[i]) prefs.set(std::string("ShortCutControls.") + list[i].name, custom_[i]->text());
    }
}
