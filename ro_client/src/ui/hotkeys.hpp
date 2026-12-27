#pragma once

// hotkeys (docs/3-features/35-movement/354-hotkeys.md): the pieces of
// roBrowserLegacy's keyboard shortcuts that had no home yet. The look of the
// macro window is this project's own.
//   - ChatHistory: src/UI/Components/ChatBox/History.js (Up / Down in the
//     chat line, ChatBox.js onKeyDown KEYS.UP / KEYS.DOWN).
//   - chat_height: ChatBox.js updateHeight (F10, ShortCutControls.js ChatSize).
//   - MacroWindow: src/UI/Components/ShortCuts/ShortCuts.js (Alt+M), its
//     macros (Alt+1..Alt+0, EXECUTE_MACRO_*) and flags (Ctrl+1..9,
//     EXECUTE_FLAG_*).
//   - screenshot_*: src/Controls/ScreenShot.js (Alt+P).

#include "render/text.hpp"
#include "ui/ui_panel.hpp"

#include <SDL3/SDL_keycode.h>

#include <array>
#include <cstdint>
#include <ctime>
#include <filesystem>
#include <optional>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

class Preferences;

namespace hotkeys {

// History.js: up to 50 lines (CACHE_SIZE); a line equal to the newest one is
// not added again; unique drops an older copy first (the nick-name history).
class ChatHistory {
public:
    explicit ChatHistory(bool unique = false) : unique_(unique) {}
    void push(const std::string& line);
    // previous(): one step back (stops at the oldest); next(): one step
    // forward, "" past the newest.
    std::string previous();
    std::string next();
    void clear() { list_.clear(), index_ = 0; }
    [[nodiscard]] const std::vector<std::string>& lines() const { return list_; }

private:
    std::vector<std::string> list_;
    std::size_t index_ = 0;
    bool unique_ = false;
};

// ChatBox.js onKeyDown with the chat input focused: F1..F24 but F11 / F12,
// Ctrl + anything but C / V / X / A / Z / Y, and Alt + anything but the
// arrows, Backspace, Delete, Home and End still go to BattleMode.process
// (the shortcuts); the rest is typing.
[[nodiscard]] bool chat_passes_shortcut(SDL_Keycode key, SDL_Keymod mod);

// review client#23 / refactor-review P2: the one box that owns typed text
// (SDL_EVENT_TEXT_INPUT) also owns the editing keys (Enter, Esc, Backspace),
// so both events go to the same place. A box of GameWindows comes first:
// it can only start typing (a click, a packet) after the chat line did, so
// it is the newer focus and the chat line loses it. Then the chat line, the
// amount prompt and the NPC dialog's text / number input.
enum class TextFocus { none, game_windows, chat, amount, npc };
[[nodiscard]] TextFocus text_focus(bool game_windows_typing, bool chat_typing, bool amount_open, bool npc_input);

// The clipboard keys of a text box: Ctrl+V / Shift+Insert, Ctrl+C / Ctrl+Insert, Ctrl+X. Only asked while a box waits
// for text, so the shortcuts on the same keys stay as they are otherwise.
enum class ClipboardKey { none, paste, copy, cut };
[[nodiscard]] ClipboardKey clipboard_key(SDL_Keycode key, SDL_Keymod mod);
// What a paste types: the first line of the clipboard that is not blank, one UTF-8 character each, so that every box
// keeps its own limits (digits only, length). No control characters: a paste never sends the line by itself.
[[nodiscard]] std::vector<std::string> pasted_characters(std::string_view clipboard);

// ChatBox.js updateHeight: HeightList = [0, 0, 42, 84, 126, 168, 210] px,
// MAGIC_NUMBER = 3 * 14 (three 14 px lines). Index 0 hides the box, 1 keeps
// only the input line, 2..6 show 3..15 lines. The preference default is
// height 2 (ChatBox.js _preferences), which init() turns into index 2.
inline constexpr int chat_height_count = 7;
// ChatBox.js _preferences.height = 2 (3 lines); user decision 2026-12-06: 3 (6 lines).
inline constexpr int chat_height_default = 3;
[[nodiscard]] int chat_height_lines(int index);
// The next index: (index + 1) % 7; always_visible skips 0 (the size button).
[[nodiscard]] int next_chat_height(int index, bool always_visible);

// ShortCuts.js _FLAG_INIT, fixed: Ctrl+1..9 send these emotions
// (CZ_REQ_EMOTION): ET_FLAG, ET_INDONESIA_FLAG, ET_PH_FLAG, ET_MY_FLAG,
// ET_SI_FLAG, ET_BR_FLAG, ET_INDIA_FLAG, ET_FLAG8, ET_FLAG9.
inline constexpr std::array<std::uint8_t, 9> flag_emotions{13, 35, 48, 49, 50, 51, 64, 66, 67};

// ShortCuts.js _MACRO_INIT (Preferences '_MACRO_CMD'), Num_0..Num_9.
[[nodiscard]] const std::array<std::string, 10>& default_macros();
// executeCmd: nothing for an empty macro or "/hide"; otherwise the line to
// send as if typed (a "/command" goes to the command handler, anything else
// is said in the chat).
[[nodiscard]] std::optional<std::string> macro_line(const std::string& macro);

// The ShortCuts window: ten macro lines (Macro 1..9, then 0, as in
// ShortCuts.html), each a text box saved when it loses the focus
// (addValuesAlt: blur -> _MACRO_INIT.save()), and the emoticon button of its
// footer (Emoticons.onShortCut TOGGLE).
class MacroWindow {
public:
    enum Action { field = 1, emoticons };
    ui::Panel panel;
    std::array<std::string, 10> macros = default_macros(); // by number: [1] is Macro 1, [0] Macro 0

    MacroWindow() { panel.place = {false, 0, 172}; } // ShortCuts.js _preferences x 0, y 172

    void refresh(const TextRenderer& text);
    // A click on a button: focuses a box (and returns field), or returns emoticons.
    int on_hot(const ui::Hot& hot);
    [[nodiscard]] bool typing() const { return focus_ >= 0; }
    // The focused box's number, or -1.
    [[nodiscard]] int focus() const { return focus_; }
    void type(const std::string& utf8);
    void backspace();
    // Ends editing; true when a macro changed (to be saved).
    bool stop_typing();
    // Emoticons.js onSelectEmoticon: an emotion picked while a box has the
    // focus fills it with "/command".
    void set_focused_text(const std::string& value);
    // A changed macro since the last call (the preferences are written then).
    bool take_changed() { return std::exchange(changed_, false); }

    // _MACRO_CMD.Num_0..Num_9.
    void load(const Preferences& prefs);
    void store(Preferences& prefs) const;

private:
    int focus_ = -1;
    std::string before_; // the focused box's text when it got the focus
    bool changed_ = false;
    bool dirty_ = true;
};

// ScreenShot.js process: "YYYY-MM-DD HH:MM:SS.mmm (GMT +8)", local time with
// the zone written as getTimezoneOffset() does (sign flipped).
[[nodiscard]] std::string screenshot_stamp(std::time_t seconds, int millis, int utc_offset_minutes);
// ScreenShot.js display: "ScreenShot (<stamp>).png". Windows file names take
// no ':', so ':' becomes '-' here (the JS only replaces the first '/').
[[nodiscard]] std::string screenshot_file_name(const std::string& stamp);
// Where Alt+P writes: dir when given (--screenshot-dir), else
// <Pictures>/ro_client (SDL_GetUserFolder), else <pref path>/ScreenShot.
[[nodiscard]] std::filesystem::path screenshot_folder(const std::string& dir);
// The local time now with its stamp.
[[nodiscard]] std::string screenshot_stamp_now();

// Draws the stamp (bottom-left, x 20, baseline height - 5, white with a dark
// outline as fillText + strokeText) and the logo (bottom-right, 20 px from
// the right edge, 5 px from the bottom) onto top-down RGBA pixels, then writes
// a PNG. logo may be empty (Client.loadFile failure: no logo).
bool write_screenshot(const std::filesystem::path& file, std::vector<std::uint8_t> rgba, int width, int height,
                      const ro::RasterImage& stamp, const ro::TextureImage& logo);

} // namespace hotkeys
