// hotkeys.hpp and the shortcut table without a window (docs/3-features/35-movement/354-hotkeys.md).
#include "ui/hotkeys.hpp"
#include "app/key_bindings.hpp"
#include "app/preferences.hpp"
#include "ui/shortcut_window.hpp"

#include <iostream>
#include <set>
#include <stdexcept>
#include <string>

namespace {

void require(bool condition, const std::string& message) {
    if (!condition) throw std::runtime_error(message);
}

void test_clipboard() {
    using enum hotkeys::ClipboardKey;
    require(hotkeys::clipboard_key(SDLK_V, SDL_KMOD_LCTRL) == paste, "ctrl+v");
    require(hotkeys::clipboard_key(SDLK_INSERT, SDL_KMOD_RSHIFT) == paste, "shift+insert");
    require(hotkeys::clipboard_key(SDLK_C, SDL_KMOD_LCTRL) == copy, "ctrl+c");
    require(hotkeys::clipboard_key(SDLK_X, SDL_KMOD_LCTRL | SDL_KMOD_NUM) == cut, "ctrl+x with num lock");
    require(hotkeys::clipboard_key(SDLK_V, SDL_KMOD_NONE) == none, "v is a letter");
    require(hotkeys::clipboard_key(SDLK_V, SDL_KMOD_LCTRL | SDL_KMOD_RALT) == none, "AltGr is typing");

    const auto pasted = [](std::string_view clip) {
        std::string out;
        for (const auto& one : hotkeys::pasted_characters(clip)) out += one;
        return out;
    };
    require(pasted("@item 2607:4040") == "@item 2607:4040", "a command");
    require(pasted("\r\n  \n @item 601\t100  \r\n@item 2") == "@item 601 100", "first line that is not blank");
    require(hotkeys::pasted_characters("普隆德拉").size() == 4 && pasted("普隆德拉") == "普隆德拉", "whole characters");
    require(pasted("a\x01\x7f\xff" "b\xe5\xb0") == "ab", "control characters and broken UTF-8");
    require(pasted("").empty() && pasted(" \n ").empty(), "nothing to paste");
    require(hotkeys::pasted_characters(std::string(5000, 'a')).size() == 200, "not without end");
}

void test_history() {
    // History.js: push, previous stops at the oldest, next goes past the newest to "".
    hotkeys::ChatHistory h;
    require(h.previous().empty() && h.next().empty(), "empty history");
    h.push("a");
    h.push("b");
    h.push("b"); // same as the newest: not added
    require(h.lines().size() == 2, "duplicate newest skipped");
    require(h.previous() == "b" && h.previous() == "a" && h.previous() == "a", "previous");
    require(h.next() == "b" && h.next().empty() && h.next().empty(), "next");
    h.push("a"); // not the newest: added again (only the nick history is unique)
    require(h.lines().size() == 3, "older copy kept");
    hotkeys::ChatHistory nick(true);
    nick.push("x");
    nick.push("y");
    nick.push("x");
    require(nick.lines().size() == 2 && nick.lines().back() == "x", "unique history");
    hotkeys::ChatHistory many;
    for (int i = 0; i < 60; ++i) many.push(std::to_string(i));
    require(many.lines().size() == 50 && many.lines().front() == "10", "CACHE_SIZE 50");
}

void test_chat_height() {
    // ChatBox.js HeightList [0, 0, 42, 84, 126, 168, 210] / 14 px lines.
    require(hotkeys::chat_height_lines(0) == 0 && hotkeys::chat_height_lines(1) == 0, "hidden / input only");
    require(hotkeys::chat_height_lines(2) == 3 && hotkeys::chat_height_lines(6) == 15, "3..15 lines");
    require(hotkeys::next_chat_height(2, false) == 3 && hotkeys::next_chat_height(6, false) == 0, "F10 cycle");
    require(hotkeys::next_chat_height(6, true) == 1, "size button skips hidden");
    require(hotkeys::next_chat_height(0, false) == 1, "hidden -> input only");
}

void test_chat_passes() {
    require(hotkeys::chat_passes_shortcut(SDLK_F10, SDL_KMOD_NONE), "F10 while typing");
    require(hotkeys::chat_passes_shortcut(SDLK_F1, SDL_KMOD_NONE), "F1 while typing");
    require(!hotkeys::chat_passes_shortcut(SDLK_F12, SDL_KMOD_NONE), "F12 not");
    require(hotkeys::chat_passes_shortcut(SDLK_E, SDL_KMOD_LALT), "Alt+E while typing");
    require(!hotkeys::chat_passes_shortcut(SDLK_UP, SDL_KMOD_LALT), "Alt+Up edits");
    require(hotkeys::chat_passes_shortcut(SDLK_1, SDL_KMOD_LCTRL), "Ctrl+1 while typing");
    require(!hotkeys::chat_passes_shortcut(SDLK_V, SDL_KMOD_LCTRL), "Ctrl+V edits");
    require(!hotkeys::chat_passes_shortcut(SDLK_E, SDL_KMOD_NONE), "plain letters type");
    require(!hotkeys::chat_passes_shortcut(SDLK_UP, SDL_KMOD_NONE), "Up is history");
}

void test_macros() {
    require(!hotkeys::macro_line("/hide") && !hotkeys::macro_line(""), "nothing to submit");
    require(hotkeys::macro_line("/ho") == "/ho" && hotkeys::macro_line("hello") == "hello", "sent as typed");
    require(hotkeys::default_macros()[0] == "/..." && hotkeys::default_macros()[1] == "/hide" &&
                hotkeys::default_macros()[9] == "/$",
            "_MACRO_INIT");
    require(hotkeys::flag_emotions[0] == 13 && hotkeys::flag_emotions[8] == 67, "_FLAG_INIT");

    hotkeys::MacroWindow w;
    w.on_hot({{}, hotkeys::MacroWindow::field, 3});
    require(w.typing() && w.focus() == 3, "box focused");
    w.type("x");
    w.backspace();
    require(!w.stop_typing(), "unchanged");
    w.on_hot({{}, hotkeys::MacroWindow::field, 3});
    w.type("2");
    require(w.stop_typing() && w.macros[3] == "/ho2" && w.take_changed() && !w.take_changed(), "edited");
    Preferences prefs;
    w.store(prefs);
    require(prefs.get("_MACRO_CMD.Num_3") == "/ho2", "stored");
    hotkeys::MacroWindow loaded;
    loaded.load(prefs);
    require(loaded.macros[3] == "/ho2" && loaded.macros[0] == "/...", "loaded");
}

void test_screenshot_names() {
    // 2026-12-06 06:07:08 UTC; the stamp is local time, so only its form is checked.
    const auto stamp = hotkeys::screenshot_stamp(1796537228, 9, 480);
    require(stamp.size() == 23 + 9 && stamp.substr(19, 4) == ".009" && stamp.ends_with(" (GMT +8)"), "stamp " + stamp);
    require(hotkeys::screenshot_stamp(0, 0, -300).ends_with("(GMT -5)"), "west of UTC");
    require(hotkeys::screenshot_stamp(0, 0, 330).ends_with("(GMT +5.5)"), "half hours");
    require(hotkeys::screenshot_file_name("2026-12-06 14:07:08.009 (GMT +8)") ==
                "ScreenShot (2026-12-06 14-07-08.009 (GMT +8)).png",
            "file name");
    require(hotkeys::screenshot_folder("C:/x").generic_string() == "C:/x", "folder option");
}

void test_bindings() {
    const auto& defs = KeyBindings::defs();
    // Every ShortCutControls.js entry is listed.
    std::set<std::string> names;
    for (const auto& d : defs) require(names.insert(d.name).second, std::string("duplicate ") + d.name);
    for (const char* name : {"ChatRoom", "WorldMap", "ShortCuts", "BasicInfo", "HomunState", "MercState", "ChatSize",
                             "Bank", "ClanChat", "Achievement", "Macro1", "Macro10", "Flag1", "Flag9", "ScreenShot"}) {
        require(names.contains(name), std::string("missing ") + name);
    }
    KeyBindings b;
    // Alt+0 stays WorldMap; Macro10 starts unbound (user decision 2026-12-06).
    const auto alt0 = b.match(KeyCombo{SDLK_0, true, false, false});
    require(alt0 && std::string(defs[*alt0].name) == "WorldMap", "Alt+0 is WorldMap");
    require(b.current(*KeyBindings::find("Macro10")).key == 0, "Macro10 unbound");
    // Bound by the user, Macro10 takes its own key.
    b.set_custom(*KeyBindings::find("Macro10"), KeyCombo{SDLK_0, true, false, true});
    SDL_Keycode key = SDLK_0;
    SDL_Keymod mod = SDL_Keymod(SDL_KMOD_LALT | SDL_KMOD_LSHIFT);
    std::optional<std::size_t> matched;
    require(b.translate(key, mod, &matched) && matched && std::string(defs[*matched].name) == "Macro10",
            "Alt+Shift+0 -> Macro10");
    key = SDLK_0, mod = SDL_KMOD_LALT;
    require(b.translate(key, mod, &matched) && matched && std::string(defs[*matched].name) == "WorldMap",
            "Alt+0 -> WorldMap");
    // Alt / Ctrl combinations with no shortcut are dropped (getKeyName includes every modifier).
    key = SDLK_E, mod = SDL_Keymod(SDL_KMOD_LALT | SDL_KMOD_LSHIFT);
    require(!b.translate(key, mod, &matched) && !matched, "Alt+Shift+E dropped");
    key = SDLK_E, mod = SDL_KMOD_LALT;
    require(b.translate(key, mod, &matched) && matched && std::string(defs[*matched].name) == "Inventory", "Alt+E");
    key = SDLK_RETURN, mod = SDL_KMOD_NONE;
    require(b.translate(key, mod, &matched) && !matched, "Enter passes");
    key = SDLK_R, mod = SDL_KMOD_NONE;
    require(b.translate(key, mod, &matched) && matched && std::string(defs[*matched].name) == "F3_4", "R is F3_4");
}

// review client#23 / refactor-review P2: one owner for typed text and the
// editing keys, in the order SDL_EVENT_TEXT_INPUT always used.
void test_text_focus() {
    using hotkeys::TextFocus;
    using hotkeys::text_focus;
    require(text_focus(false, false, false, false) == TextFocus::none, "nothing typing");
    require(text_focus(true, true, true, true) == TextFocus::game_windows, "a GameWindows box first (newer than the chat line)");
    require(text_focus(false, true, true, true) == TextFocus::chat, "then the chat line");
    require(text_focus(false, false, true, true) == TextFocus::amount, "then the amount prompt");
    require(text_focus(false, false, false, true) == TextFocus::npc, "then the NPC text / number input");
}

// review client#37: the Windows / Command key alone is not captured.
void test_shortcut_capture() {
    KeyBindings b;
    const auto inventory = *KeyBindings::find("Inventory");
    ShortcutWindow w;
    w.on_hot(ui::Hot{{}, ShortcutWindow::pick, int(inventory)}, b);
    require(w.capturing(), "capturing after a pick");
    for (const SDL_Keycode key : {SDLK_LGUI, SDLK_RGUI, SDLK_LALT, SDLK_LSHIFT}) {
        w.capture(key, SDL_KMOD_NONE, b);
        require(w.capturing(), "a modifier alone keeps waiting");
    }
    w.capture(SDLK_I, SDL_KMOD_LALT, b);
    require(!w.capturing(), "a key ends the capture");
    require(w.on_hot(ui::Hot{{}, ShortcutWindow::apply, 0}, b), "apply changes the bindings");
    require(b.current(inventory) == (KeyCombo{SDLK_I, true, false, false}), "Inventory -> Alt+I");
}

} // namespace

int main() {
    try {
        test_history();
        test_chat_height();
        test_chat_passes();
        test_macros();
        test_screenshot_names();
        test_bindings();
        test_text_focus();
        test_shortcut_capture();
        test_clipboard();
    } catch (const std::exception& error) {
        std::cerr << "FAIL: " << error.what() << '\n';
        return 1;
    }
    std::cout << "hotkeys tests passed\n";
    return 0;
}
