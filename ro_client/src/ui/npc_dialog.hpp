#pragma once

#include "render/text.hpp"
#include "locale/twro_text.hpp"
#include "ui/npc_dialog_rules.hpp"
#include "ui/npc_markup.hpp"
#include "ui/scroll_bar.hpp"
#include "ui/ui.hpp"

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <optional>
#include <string>
#include <vector>

// The NPC conversation window: the lines an NPC script says (with its
// ^RRGGBB colours and <b>/<i>/<font>/<NAVI> markup, npc_markup.hpp), then a "next" or "close" button, a menu, or a number /
// text input. The look is this project's own.
class NpcWindow {
public:
    using Wait = NpcWait; // npc_dialog_rules.hpp
    struct Pick {
        enum class Part { none, frame, title, button, option, cancel, link } part = Part::none;
        int option = 0; // 1-based menu choice; for a link, its index (link())
    };

    ui::Placement place{false, 0, 0};
    bool placed = false; // centred on the screen the first time
    // twRO Chinese for the English the server says (twro_text.hpp); null:
    // shown as sent.
    const TwroText* translate = nullptr;
    // The name of an item, for "^i[501]" in a line (npc_markup::item_icons).
    std::function<std::string(std::uint32_t)> item_name;

    [[nodiscard]] std::uint32_t npc() const { return npc_; }
    [[nodiscard]] Wait wait() const { return wait_; }
    [[nodiscard]] const std::string& input() const { return input_; }
    // Applies a server packet.
    void apply(const ro::protocol::NpcDialog& packet);
    std::function<bool(const std::string&)> is_map; // is this the code of a map? (menu_labels.hpp)
    // A close button without a window: a script that warps first and closes
    // then. apply() ignores it, but the server still waits for the answer.
    [[nodiscard]] static bool orphan_close(const ro::protocol::NpcDialog& packet, bool window_shown) {
        return packet.kind == ro::protocol::NpcDialog::Kind::close && !window_shown;
    }
    // The player answered (next, menu choice or input): hide the buttons
    // until the server says more; after "next" the page is cleared.
    void answered();
    void reset();
    void type(std::string_view utf8);
    void backspace();
    // Keyboard menu selection (1-based, skipping empty options); the list
    // scrolls so the selection stays in view.
    void move_selection(int step);
    // npc-menu-scroll: a menu longer than menu_rows_shown shows that many
    // rows and scrolls (wheel, arrows, the bar). scroll(+1) moves up one row
    // like ShopWindow::scroll; scroll_to sets the first row shown.
    static constexpr int menu_rows_shown = 10;
    void scroll(int rows);
    void scroll_to(int first_row);
    [[nodiscard]] int scroll_first() const { return scroll_; }
    [[nodiscard]] ui::ScrollBar scroll_bar() const;
    [[nodiscard]] int selected() const { return selected_; }
    [[nodiscard]] const std::vector<std::string>& options() const { return options_; } // clientfix E: control state
    // job-path-shots (control state): the lines of the page without markup, and
    // how many prompts (next, close, menu, input) came since the start, so a
    // script can tell a new page from the one it has answered.
    [[nodiscard]] std::string plain_text() const;
    [[nodiscard]] std::uint32_t prompts() const { return prompts_; }

    [[nodiscard]] int width() const;
    [[nodiscard]] int height() const;
    [[nodiscard]] Pick pick(float mx, float my) const;
    // Screen centre of the main button or a menu option (for tests); an
    // option out of view is scrolled into view first.
    [[nodiscard]] std::array<float, 2> button_centre() const;
    [[nodiscard]] std::array<float, 2> option_centre(int option);
    // npc-links: the clickable link labels as last drawn (image()), in window
    // coordinates; a Pick of Part::link names one by index.
    [[nodiscard]] const npc_markup::LinkBox* link(int index) const;
    [[nodiscard]] const std::vector<npc_markup::LinkBox>& links() const { return links_; }
    // Screen centre of the first link whose label contains `label` (tests).
    [[nodiscard]] std::optional<std::array<float, 2>> link_centre(const std::string& label) const;
    const ro::RasterImage& image(const TextRenderer& text);

private:
    [[nodiscard]] int text_rows() const;
    // The 1-based numbers of the non-empty options, in order (the menu rows).
    [[nodiscard]] std::vector<int> menu_rows() const;
    [[nodiscard]] int menu_shown() const;
    void keep_in_view(int option);
    std::uint32_t npc_ = 0;
    Wait wait_ = Wait::none;
    // The lines said since the last next, close or menu are translated as
    // one block when the page waits for the player.
    void translate_block();
    std::vector<std::string> lines_, options_;
    std::vector<std::string> drawn_; // options_ as the player reads them (menu_labels.hpp)
    std::size_t block_start_ = 0;
    std::string input_;
    int selected_ = 0;
    int scroll_ = 0; // first menu row shown
    std::uint32_t prompts_ = 0; // kept by reset()
    bool clear_on_say_ = false;
    bool dirty_ = true;
    ro::RasterImage image_;
    std::vector<npc_markup::LinkBox> links_;
};

