#pragma once

#include "ui/chat_tabs.hpp"
#include "ui/hotkeys.hpp"
#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/texture.hpp"

#include <deque>
#include <string>
#include <string_view>
#include <vector>

// The chat box in the bottom-left corner: the last lines received, and the
// input line while typing (Enter starts and sends, Esc cancels). The look
// is this project's own.
class ChatBox {
public:
    float x = 8, y = 0; // top-left; the caller keeps it at the bottom of the screen
    bool typing = false;
    // Tabs and their filters (chat_tabs.hpp, ui-equip-misc): only lines
    // whose filter the active tab has are shown.
    ChatTabs tabs;
    // hotkeys: Up / Down in the input line (ChatBox.js _historyMessage).
    hotkeys::ChatHistory history;

    // hotkeys: F10 (ShortCutControls.js ChatSize -> ChatBox.js updateHeight):
    // hidden, input line only, or 3 / 6 / 9 / 12 / 15 lines
    // (hotkeys::chat_height_lines). Kept as ChatBox.height in the preferences.
    void update_height(bool always_visible);
    void set_height_index(int index);
    [[nodiscard]] int height_index() const { return height_index_; }
    // Index 0 and not typing: nothing drawn, no clicks taken.
    [[nodiscard]] bool hidden() const { return height_index_ == 0 && !typing; }
    // Replaces the input line (history).
    void set_input(std::string text);

    // filter: chat_filter::* (ChatBox.FILTER); 0 = public log.
    void add(std::string line, ro::Rgba color, int filter = 0);
    // A click on the tab strip: the tab index, add_tab for "+", settings for
    // the settings button, or none.
    static constexpr int none = -1, add_tab = -2, settings = -3;
    [[nodiscard]] int tab_at(float mx, float my) const;
    void scroll(int lines);
    [[nodiscard]] int width() const;
    [[nodiscard]] int height() const;
    [[nodiscard]] bool contains(float mx, float my) const;
    // The text of the last n lines received, oldest first (control state "chat").
    [[nodiscard]] std::vector<std::string> last_lines(std::size_t n) const {
        std::vector<std::string> out;
        for (auto i = lines_.size() > n ? lines_.size() - n : 0; i < lines_.size(); ++i) out.push_back(lines_[i].text);
        return out;
    }

    // Typing: UTF-8 text from SDL_EVENT_TEXT_INPUT, Backspace, and the line
    // taken when Enter is pressed.
    void type(std::string_view utf8);
    void backspace();
    [[nodiscard]] std::string take_input();
    [[nodiscard]] const std::string& input() const { return input_; }
    void cancel_input();

    const ro::RasterImage& image(const TextRenderer& text);

private:
    struct Line {
        std::string text;
        ro::Rgba color;
        int filter = 0;
        std::vector<std::string> pieces; // as the box is wide; filled when the line is first shown
    };
    std::deque<Line> lines_;
    unsigned tabs_seen_ = ~0u;
    struct TabHit {
        int x, w, id;
    };
    std::vector<TabHit> tab_hits_;
    std::string input_;
    int back_ = 0; // lines scrolled back from the newest
    int height_index_ = hotkeys::chat_height_default;
    bool drawn_typing_ = false; // hotkeys: typing is set from outside; redraw when it changes
    [[nodiscard]] int lines_shown() const;
    [[nodiscard]] bool input_only() const { return height_index_ < 2; }
    bool dirty_ = true;
    ro::RasterImage image_;
};

// Rows of data/msgstringtable.csv: "<base64 key>,<base64 UTF-8 text>" per
// line, the row number being the message ID of ZC_MSG (roBrowserLegacy
// src/DB/Bootstrap/DBLoadPlan.js reads this file from PACKETVER 20230302).
[[nodiscard]] std::vector<std::string> read_message_table(std::string_view csv);
