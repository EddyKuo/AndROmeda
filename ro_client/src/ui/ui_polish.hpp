#pragma once

#include "app/key_bindings.hpp"
#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include "ro/protocol.hpp"

#include <SDL3/SDL_keycode.h>

#include <cstddef>
#include <cstdint>
#include <optional>
#include <string>
#include <utility>
#include <vector>

class Preferences;

// ui-polish (docs/9-archive/94-client-features/ui-polish.md): small interface pieces
// after roBrowserLegacy that the earlier rounds left out. GameWindows owns
// the BasicInfo menu; main.cpp calls the free functions at its hooks.
namespace ui_polish {

// --- hotkey bar (ShortCut.js) ----------------------------------------------
// onDrop on slot `target`: removeElement(isSkill, ID, row[, level]) clears
// the same item / skill (and level) in the target's row, then addElement puts
// it at target. Dropping a slot of the bar onto another slot in the same row
// therefore moves it; onto another row copies it. Returns the slots to send
// (CZ_SHORTCUT_KEY_CHANGE2), target last; nothing when the drop changes nothing.
[[nodiscard]] std::vector<std::pair<std::size_t, ro::protocol::Hotkey>>
hotkey_drop(const std::vector<ro::protocol::Hotkey>& list, int target, const ro::protocol::Hotkey& value);

// A right click on slot `slot` of the bar. ShortCut.js onElementInfo: a skill
// toggles its SkillDescription (skill_info with the skill ID). An item slot
// keeps this project's earlier right click, clearing the slot (clear); an
// empty or unknown slot does nothing (none).
struct HotkeyRightClick {
    enum class Kind { none, skill_info, clear } kind = Kind::none;
    std::uint16_t skill = 0;
};
[[nodiscard]] HotkeyRightClick hotkey_right_click(const std::vector<ro::protocol::Hotkey>& list, int slot);

// A key pressed outside text input, after KeyBindings::translate (so the
// initial combinations): the bar slot of ShortCutControls.js F1_1..F4_9
// (cmd EXECUTE0..35; F1..F9, 1..9, Q..O, A..L without modifiers), or nothing.
[[nodiscard]] std::optional<int> hotkey_index_of_key(SDL_Keycode key, SDL_Keymod mod);
// ShortCutControls.js name of a slot's key: "F1_1".."F4_9".
[[nodiscard]] std::string hotkey_control_name(int index);

// --- window title hints ------------------------------------------------------
// A title hint that starts with the initial combination of a customisable
// shortcut ("Alt+E", "Ctrl+R 跟隨／待命") gets that shortcut's current
// combination instead (ShortCut.js updateAllTooltips does the same for the
// bar; the windows' own hints are this client's). A cleared shortcut drops
// the combination. Other hints are kept.
[[nodiscard]] std::string translate_hint(const std::string& hint, const KeyBindings& bindings);
// Makes ui::window / ui::Panel::begin call translate_hint with these bindings
// (null: hints as written).
void install_hint_filter(const KeyBindings* bindings);
// Installs the filter for one game run and clears it again when the run ends
// (live-verify2: Escape "char select" ends run() and the character screen of
// the next run must not reach the old GameWindows' bindings).
class ScopedHintFilter {
public:
    explicit ScopedHintFilter(const KeyBindings* bindings) { install_hint_filter(bindings); }
    ~ScopedHintFilter() { install_hint_filter(nullptr); }
    ScopedHintFilter(const ScopedHintFilter&) = delete;
    ScopedHintFilter& operator=(const ScopedHintFilter&) = delete;
};
// Pushes a key press with this combination (SDL_PushEvent), so it goes
// through main.cpp's key handling like a real one.
void push_key(const KeyCombo& combo);
// review full U7: the keyboard ID (SDL_KeyboardEvent::which) of a press that
// skips KeyBindings::translate: the BasicInfo menu buttons push the initial
// combination of a shortcut whose binding was cleared (N/A), which translate
// would drop. Real keyboards have other IDs; --ui-test keys have 0.
inline constexpr std::uint32_t untranslated_keyboard = 0x7ffffffe;
// push_key(), but the initial combination and not translated.
void push_untranslated_key(const KeyCombo& combo);

// --- preferences ---------------------------------------------------------------
// Window.<name>.show (roBrowserLegacy _preferences.show of each component).
// Restoring only opens: a window a command-line flag opened stays open.
struct ShownWindow {
    std::string name;
    bool* visible = nullptr;
};
void restore_shown(const Preferences& prefs, const std::vector<ShownWindow>& windows);
void store_shown(Preferences& prefs, const std::vector<ShownWindow>& windows);

// WinLogin (WinLoginCommon.js Preferences.get('WinLogin', {saveID: true, ID: ''})).
struct SavedLogin {
    bool save_id = true;
    std::string id;
};
[[nodiscard]] SavedLogin load_login(const Preferences& prefs);
void store_login(Preferences& prefs, const SavedLogin& login);

// --- whisper boxes -------------------------------------------------------------
// PrivateMessage.js getShouldOpenWhisperBox: a box already open for the name,
// else open1to1Friend for friends and open1to1Stranger for the others.
[[nodiscard]] bool whisper_to_box(bool box_open, bool is_friend, bool open_friend, bool open_stranger);

// --- refine animation (Refine.js controlPhase / onAnimateResult) --------------
// The phases after ZC_ACK_REFINING: "process" (14 pictures, 50 ms each), then
// "success" (9) or "fail" (15) at 50 ms, then the result. ms_since is the time
// since the answer arrived; returns 0..1 through the whole animation, 1 when done.
[[nodiscard]] double refine_progress(double ms_since, bool success);
[[nodiscard]] double refine_animation_ms(bool success);

} // namespace ui_polish

// BasicInfo's menu buttons (roBrowserLegacy BasicInfoV5.html .buttons, shown
// for PACKETVER >= 20200520; BasicInfoCommon.js dispatchButton), with the
// open / close switch (btn_open / btn_close, _preferences.buttons). Placed
// under this client's basic information box. Buttons hidden in V5 (battle,
// replay, tipbox, shortcut, agency) are left out. The look is this
// project's own.
class BasicInfoMenu {
public:
    enum Button { info, equip, item, skill, party, guild, quest, map, navigation, option, bank, mail, achievement,
                  attendance, repute, count };
    enum Action { press = 1, fold };
    ui::Panel panel;
    bool open = true; // _preferences.buttons
    BasicInfoMenu() { panel.place = {false, 8, 128}; }
    // Under the box at (x, y, w, h) on screen.
    void refresh(const TextRenderer& text, float x, float y, int w, int h);
    // The button's name and the ShortCutControls.js entry that toggles the
    // same window (empty: GameWindows opens it directly).
    [[nodiscard]] static const char* label(int button);
    [[nodiscard]] static const char* control(int button);

private:
    bool drawn_open_ = false;
    int drawn_w_ = 0;
};
