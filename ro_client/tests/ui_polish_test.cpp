// ui_polish.hpp helpers without a window (docs/9-archive/94-client-features/ui-polish.md).
#include "app/preferences.hpp"
#include "ui/ui_polish.hpp"

#include <iostream>
#include <stdexcept>

namespace {

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

using ro::protocol::Hotkey;

void test_hotkey_drop() {
    std::vector<Hotkey> list(38);
    list[2] = {false, 501, 0};   // Red Potion on F3
    list[11] = {false, 501, 0};  // and on row 2
    list[4] = {true, 28, 10};    // Heal Lv 10 on F5
    // Red Potion dragged from F3 to F7: moved within the row (row 2 keeps its copy).
    auto changes = ui_polish::hotkey_drop(list, 6, list[2]);
    require(changes.size() == 2 && changes[0].first == 2 && !changes[0].second.id && changes[1].first == 6 &&
                changes[1].second.id == 501,
            "same row: moved");
    // Heal Lv 10 onto row 2: copied (nothing cleared in row 2).
    changes = ui_polish::hotkey_drop(list, 9, list[4]);
    require(changes.size() == 1 && changes[0].first == 9, "other row: copied");
    // Heal at another level is a different element (removeElement compares the level).
    changes = ui_polish::hotkey_drop(list, 7, Hotkey{true, 28, 5});
    require(changes.size() == 1 && changes[0].first == 7, "skill level differs: kept");
    // Onto itself: nothing.
    require(ui_polish::hotkey_drop(list, 2, list[2]).empty(), "same slot: nothing");
    require(ui_polish::hotkey_drop(list, 40, list[2]).empty(), "out of range: nothing");
}

void test_hotkey_right_click() {
    using Kind = ui_polish::HotkeyRightClick::Kind;
    std::vector<Hotkey> list(38);
    list[0] = {true, 28, 10};   // Heal Lv 10 on F1
    list[1] = {false, 501, 0};  // Red Potion on F2
    list[30] = {true, 5, 3};    // Bash on row 4
    auto click = ui_polish::hotkey_right_click(list, 0);
    require(click.kind == Kind::skill_info && click.skill == 28, "skill slot: its description");
    click = ui_polish::hotkey_right_click(list, 30);
    require(click.kind == Kind::skill_info && click.skill == 5, "skill on row 4: its description");
    require(ui_polish::hotkey_right_click(list, 1).kind == Kind::clear, "item slot: cleared as before");
    require(ui_polish::hotkey_right_click(list, 2).kind == Kind::none, "empty slot: nothing");
    require(ui_polish::hotkey_right_click(list, -1).kind == Kind::none, "before the bar: nothing");
    require(ui_polish::hotkey_right_click(list, 38).kind == Kind::none, "past the list: nothing");
    require(ui_polish::hotkey_right_click({}, 0).kind == Kind::none, "no list yet: nothing");
}

void test_hotkey_keys() {
    require(ui_polish::hotkey_index_of_key(SDLK_F1, SDL_KMOD_NONE) == 0, "F1 -> 0");
    require(ui_polish::hotkey_index_of_key(SDLK_9, SDL_KMOD_NONE) == 17, "9 -> 17 (F2_9)");
    require(ui_polish::hotkey_index_of_key(SDLK_Q, SDL_KMOD_NONE) == 18, "Q -> 18 (F3_1)");
    require(ui_polish::hotkey_index_of_key(SDLK_L, SDL_KMOD_NONE) == 35, "L -> 35 (F4_9)");
    require(!ui_polish::hotkey_index_of_key(SDLK_Q, SDL_KMOD_LALT), "Alt+Q is the equipment window");
    require(!ui_polish::hotkey_index_of_key(SDLK_Z, SDL_KMOD_NONE), "Z: no slot");
    require(ui_polish::hotkey_control_name(27) == "F4_1", "control name");
}

void test_hints() {
    KeyBindings b;
    require(ui_polish::translate_hint("Alt+E", b) == "Alt+E", "default kept");
    const auto inv = KeyBindings::find("Inventory");
    require(inv.has_value(), "Inventory listed");
    b.set_custom(*inv, KeyCombo{SDLK_I, true, false, false});
    require(ui_polish::translate_hint("Alt+E", b) == "Alt+I", "custom shown");
    const auto merc = KeyBindings::find("MercInfo");
    b.set_custom(*merc, KeyCombo{});
    require(ui_polish::translate_hint("Ctrl+R 跟隨／待命", b) == "跟隨／待命", "cleared: combination dropped");
    require(ui_polish::translate_hint("Alt+EX", b) == "Alt+EX", "not a combination");
    require(ui_polish::translate_hint("@refineui", b) == "@refineui", "other hints kept");
    require(KeyBindings::find("F4_9").has_value() && KeyBindings::find("SkillBarSize").has_value(), "new rows listed");
}

void test_prefs() {
    Preferences prefs;
    prefs.parse("Window.Inventory.show=true\nWindow.Quest.show=false\nWinLogin.saveID=true\nWinLogin.ID=tester4\n");
    bool inventory = false, quest = true, skills = false;
    ui_polish::restore_shown(prefs, {{"Inventory", &inventory}, {"Quest", &quest}, {"SkillList", &skills}});
    require(inventory && quest && !skills, "show: restoring only opens");
    ui_polish::store_shown(prefs, {{"SkillList", &skills}});
    require(prefs.get("Window.SkillList.show") == "false", "show stored");
    auto login = ui_polish::load_login(prefs);
    require(login.save_id && login.id == "tester4", "login read");
    login.save_id = false;
    ui_polish::store_login(prefs, login);
    require(prefs.get("WinLogin.ID") == "" && ui_polish::load_login(prefs).id.empty(), "saveID off forgets the ID");
}

void test_whisper_and_refine() {
    using ui_polish::whisper_to_box;
    require(whisper_to_box(true, false, false, false), "open box always takes it");
    require(!whisper_to_box(false, false, true, false), "stranger off");
    require(whisper_to_box(false, true, true, false), "friend on");
    require(ui_polish::refine_animation_ms(true) == 1150 && ui_polish::refine_animation_ms(false) == 1450,
            "14 + 9 / 15 pictures at 50 ms");
    require(ui_polish::refine_progress(575, true) == 0.5 && ui_polish::refine_progress(5000, false) == 1, "progress");
}

} // namespace

int main() {
    try {
        test_hotkey_drop();
        test_hotkey_right_click();
        test_hotkey_keys();
        test_hints();
        test_prefs();
        test_whisper_and_refine();
    } catch (const std::exception& e) {
        std::cerr << "FAILED: " << e.what() << '\n';
        return 1;
    }
    std::cout << "ui_polish tests passed\n";
    return 0;
}
