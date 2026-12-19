#include "ui/ui_polish.hpp"

#include "app/preferences.hpp"

#include <SDL3/SDL_events.h>

#include <algorithm>
#include <array>
#include <iostream>

namespace ui_polish {

std::vector<std::pair<std::size_t, ro::protocol::Hotkey>>
hotkey_drop(const std::vector<ro::protocol::Hotkey>& list, int target, const ro::protocol::Hotkey& value) {
    std::vector<std::pair<std::size_t, ro::protocol::Hotkey>> out;
    if (target < 0 || std::size_t(target) >= list.size() || !value.id) return out;
    // ShortCut.js removeElement: rows of 9, same isSkill and ID, and for
    // skills the same level (count).
    const int row = target / 9;
    for (int i = row * 9; i < std::min<int>(int(list.size()), row * 9 + 9); ++i) {
        const auto& key = list[std::size_t(i)];
        if (i == target || !key.id) continue;
        if (key.skill == value.skill && key.id == value.id && (!value.skill || key.count == value.count)) {
            out.push_back({std::size_t(i), {}});
        }
    }
    if (!(list[std::size_t(target)] == value)) out.push_back({std::size_t(target), value});
    return out;
}

HotkeyRightClick hotkey_right_click(const std::vector<ro::protocol::Hotkey>& list, int slot) {
    if (slot < 0 || std::size_t(slot) >= list.size()) return {};
    const auto& key = list[std::size_t(slot)];
    if (!key.id) return {};
    if (key.skill) return {HotkeyRightClick::Kind::skill_info, std::uint16_t(key.id)};
    return {HotkeyRightClick::Kind::clear, 0};
}

namespace {
// ShortCutControls.js init keys of F2_1..F2_9, F3_1..F3_9, F4_1..F4_9.
constexpr std::array<SDL_Keycode, 9> row2{SDLK_1, SDLK_2, SDLK_3, SDLK_4, SDLK_5, SDLK_6, SDLK_7, SDLK_8, SDLK_9};
constexpr std::array<SDL_Keycode, 9> row3{SDLK_Q, SDLK_W, SDLK_E, SDLK_R, SDLK_T, SDLK_Y, SDLK_U, SDLK_I, SDLK_O};
constexpr std::array<SDL_Keycode, 9> row4{SDLK_A, SDLK_S, SDLK_D, SDLK_F, SDLK_G, SDLK_H, SDLK_J, SDLK_K, SDLK_L};
} // namespace

std::optional<int> hotkey_index_of_key(SDL_Keycode key, SDL_Keymod mod) {
    if (mod & (SDL_KMOD_ALT | SDL_KMOD_CTRL | SDL_KMOD_SHIFT | SDL_KMOD_GUI)) return std::nullopt;
    if (key >= SDLK_F1 && key <= SDLK_F9) return int(key - SDLK_F1);
    for (int i = 0; i < 9; ++i) {
        if (row2[std::size_t(i)] == key) return 9 + i;
        if (row3[std::size_t(i)] == key) return 18 + i;
        if (row4[std::size_t(i)] == key) return 27 + i;
    }
    return std::nullopt;
}

std::string hotkey_control_name(int index) {
    return "F" + std::to_string(index / 9 + 1) + "_" + std::to_string(index % 9 + 1);
}

std::string translate_hint(const std::string& hint, const KeyBindings& bindings) {
    const auto& defs = KeyBindings::defs();
    for (std::size_t i = 0; i < defs.size(); ++i) {
        const std::string init = defs[i].init.text();
        if (init.empty() || !hint.starts_with(init)) continue;
        if (hint.size() > init.size() && hint[init.size()] != ' ') continue;
        const auto now = bindings.current(i);
        if (now == defs[i].init) return hint;
        std::string rest = hint.substr(init.size());
        if (!now.key) return rest.empty() ? rest : rest.substr(1); // cleared (N/A): no combination
        return now.text() + rest;
    }
    return hint;
}

void push_key(const KeyCombo& combo) {
    if (!combo.key) return;
    SDL_Event e{};
    e.type = SDL_EVENT_KEY_DOWN;
    e.key.down = true;
    e.key.key = combo.key;
    e.key.mod = SDL_Keymod((combo.alt ? SDL_KMOD_LALT : 0) | (combo.ctrl ? SDL_KMOD_LCTRL : 0) |
                           (combo.shift ? SDL_KMOD_LSHIFT : 0));
    SDL_PushEvent(&e);
}

void push_untranslated_key(const KeyCombo& combo) {
    if (!combo.key) return;
    SDL_Event e{};
    e.type = SDL_EVENT_KEY_DOWN;
    e.key.down = true;
    e.key.which = untranslated_keyboard;
    e.key.key = combo.key;
    e.key.mod = SDL_Keymod((combo.alt ? SDL_KMOD_LALT : 0) | (combo.ctrl ? SDL_KMOD_LCTRL : 0) |
                           (combo.shift ? SDL_KMOD_LSHIFT : 0));
    SDL_PushEvent(&e);
}

void restore_shown(const Preferences& prefs, const std::vector<ShownWindow>& windows) {
    for (const auto& w : windows) {
        if (w.visible && prefs.get_bool("Window." + w.name + ".show", false)) *w.visible = true;
    }
}

void store_shown(Preferences& prefs, const std::vector<ShownWindow>& windows) {
    for (const auto& w : windows) {
        if (w.visible) prefs.set("Window." + w.name + ".show", *w.visible ? "true" : "false");
    }
}

SavedLogin load_login(const Preferences& prefs) {
    SavedLogin out;
    out.save_id = prefs.get_bool("WinLogin.saveID", true);
    out.id = out.save_id ? prefs.get("WinLogin.ID").value_or("") : "";
    return out;
}

void store_login(Preferences& prefs, const SavedLogin& login) {
    // WinLoginCommon.js onConnect: ID kept only while saveID is on.
    prefs.set("WinLogin.saveID", login.save_id ? "true" : "false");
    prefs.set("WinLogin.ID", login.save_id ? login.id : "");
}

bool whisper_to_box(bool box_open, bool is_friend, bool open_friend, bool open_stranger) {
    if (box_open) return true;
    return is_friend ? open_friend : open_stranger;
}

double refine_animation_ms(bool success) {
    // Refine.js images: processa / processb 14 pictures, success 9, fail 15,
    // each shown 50 ms (controlPhase(..., false, 50, ...)).
    return 50.0 * (14 + (success ? 9 : 15));
}

double refine_progress(double ms_since, bool success) {
    return std::clamp(ms_since / refine_animation_ms(success), 0.0, 1.0);
}

} // namespace ui_polish

