#include "ui/npc_dialog.hpp"
#include "ui/menu_labels.hpp"
#include "ui/npc_markup.hpp"

#include <algorithm>
#include <cctype>

using namespace ui;
using Kind = ro::protocol::NpcDialog::Kind;

namespace {

constexpr int window_w = 440, line_h = 19, lines_shown = 8, option_h = 22, button_h = 24;
constexpr int body_top = title_h + 6;
constexpr int body_h = lines_shown * line_h + 8;
constexpr int menu_top = body_top + body_h + 8;
constexpr int bar_room = 10; // right of the rows when the menu scrolls
constexpr ro::Rgba text_default{235, 235, 235, 255}, paper{24, 27, 36, 235};

using Piece = npc_markup::Piece;

// One styled piece of a line: its size and colour, then bold / italic
// drawn over the rendered text (npc_markup::embolden / slant).
ro::RasterImage render_piece(const TextRenderer& text, const std::string& s, const Piece& style) {
    auto image = text.render(s, float(style.size), style.color);
    if (style.bold) npc_markup::embolden(image.image);
    if (style.italic) npc_markup::slant(image.image);
    return image;
}

// How far the next piece starts: the glyph advance only. The rendered image
// is wider by its outline room (2 px each side, TextRenderer::render) and an
// italic piece by its lean; using the image width put a gap after every
// styled piece ("來一杯 清涼 的").
int piece_advance(const TextRenderer& text, const std::string& s, const Piece& style) {
    return text.measure(s, float(style.size)) + (style.bold ? 1 : 0);
}

} // namespace

const npc_markup::LinkBox* NpcWindow::link(int index) const {
    return index >= 0 && std::size_t(index) < links_.size() ? &links_[std::size_t(index)] : nullptr;
}

std::optional<std::array<float, 2>> NpcWindow::link_centre(const std::string& label) const {
    for (const auto& box : links_) {
        if (box.label.find(label) == std::string::npos) continue;
        return std::array<float, 2>{place.x + float(box.x) + float(box.w) / 2, place.y + float(box.y) + float(box.h) / 2};
    }
    return std::nullopt;
}

void NpcWindow::reset() {
    npc_ = 0;
    links_.clear();
    wait_ = Wait::none;
    lines_.clear();
    block_start_ = 0;
    options_.clear();
    input_.clear();
    selected_ = 0;
    scroll_ = 0;
    clear_on_say_ = false;
    place.visible = false;
    dirty_ = true;
}

void NpcWindow::apply(const ro::protocol::NpcDialog& packet) {
    if (packet.npc != npc_ || !place.visible) {
        // ZC_CLOSE_DIALOG / ZC_CLEAR_DIALOG for a closed window: nothing to show (npc_dialog_rules.hpp)
        if (!place.visible && !npc_dialog_rules::opens_window(packet.kind)) return;
        reset();
        npc_ = packet.npc;
        place.visible = true;
    }
    switch (packet.kind) {
    case Kind::say:
        if (clear_on_say_) {
            lines_.clear();
            block_start_ = 0;
            clear_on_say_ = false;
        }
        lines_.push_back(packet.message);
        break;
    case Kind::next: translate_block(); wait_ = Wait::next; break;
    case Kind::close: translate_block(); wait_ = Wait::close; break;
    case Kind::clear: lines_.clear(); block_start_ = 0; break;
    case Kind::number: translate_block(); wait_ = Wait::number; input_.clear(); break;
    case Kind::text: translate_block(); wait_ = Wait::text; input_.clear(); break;
    case Kind::menu:
        translate_block();
        wait_ = Wait::menu;
        options_ = packet.options;
        if (translate) {
            for (auto& option : options_) {
                const auto chinese = translate->menu_option(option);
                if (chinese == option) translate->note_missing("menu", option, "npc menu");
                option = chinese;
            }
        }
        drawn_ = menu_labels::as_drawn(options_, is_map);
        selected_ = 0;
        scroll_ = 0;
        move_selection(1);
        break;
    }
    if (wait_ != Wait::none && packet.kind != Kind::say && packet.kind != Kind::clear) ++prompts_;
    dirty_ = true;
}

std::string NpcWindow::plain_text() const {
    std::string out;
    for (const auto& line : lines_) {
        if (!out.empty()) out += '\n';
        out += npc_markup::plain(line);
    }
    return out;
}

void NpcWindow::translate_block() {
    if (!translate || block_start_ >= lines_.size()) {
        block_start_ = lines_.size();
        return;
    }
    const std::vector<std::string> block(lines_.begin() + std::ptrdiff_t(block_start_), lines_.end());
    lines_.resize(block_start_);
    auto out = translate->dialogue(block);
    // A line that comes back as it was is untranslated (twro_text_missing.tsv).
    for (const auto& line : block) {
        if (std::find(out.begin(), out.end(), line) != out.end()) translate->note_missing("say", line, "npc dialogue");
    }
    for (auto& line : out) lines_.push_back(std::move(line));
    block_start_ = lines_.size();
}

void NpcWindow::answered() {
    clear_on_say_ = wait_ == Wait::next;
    wait_ = Wait::none;
    options_.clear();
    scroll_ = 0;
    input_.clear();
    dirty_ = true;
}

void NpcWindow::type(std::string_view utf8) {
    if (wait_ != Wait::number && wait_ != Wait::text) return;
    for (const char c : utf8) {
        if (wait_ == Wait::number && !std::isdigit(static_cast<unsigned char>(c)) && !(c == '-' && input_.empty())) return;
    }
    if (input_.size() + utf8.size() > 70) return;
    input_ += utf8;
    dirty_ = true;
}

void NpcWindow::backspace() {
    if (input_.empty()) return;
    std::size_t at = input_.size() - 1;
    while (at > 0 && (static_cast<unsigned char>(input_[at]) & 0xc0) == 0x80) --at;
    input_.erase(at);
    dirty_ = true;
}

void NpcWindow::move_selection(int step) {
    if (options_.empty()) return;
    const int count = int(options_.size());
    int at = selected_;
    for (int tries = 0; tries < count; ++tries) {
        at = (at - 1 + step + count) % count + 1;
        if (!options_[std::size_t(at - 1)].empty()) break;
    }
    selected_ = at;
    keep_in_view(at);
    dirty_ = true;
}

std::vector<int> NpcWindow::menu_rows() const {
    std::vector<int> rows;
    for (std::size_t i = 0; i < options_.size(); ++i) {
        if (!options_[i].empty()) rows.push_back(int(i) + 1);
    }
    return rows;
}

int NpcWindow::menu_shown() const { return std::min(int(menu_rows().size()), menu_rows_shown); }

void NpcWindow::keep_in_view(int option) {
    const auto rows = menu_rows();
    const auto it = std::find(rows.begin(), rows.end(), option);
    if (it == rows.end()) return;
    const int row = int(it - rows.begin());
    if (row < scroll_) scroll_to(row);
    else if (row >= scroll_ + menu_rows_shown) scroll_to(row - menu_rows_shown + 1);
}

void NpcWindow::scroll(int rows) {
    const int max_first = std::max(0, int(menu_rows().size()) - menu_rows_shown);
    const int next = std::clamp(scroll_ - rows, 0, max_first);
    if (next != scroll_) {
        scroll_ = next;
        dirty_ = true;
    }
}

void NpcWindow::scroll_to(int first_row) { scroll(scroll_ - first_row); }

ui::ScrollBar NpcWindow::scroll_bar() const {
    if (wait_ != Wait::menu) return {};
    const int total = int(menu_rows().size());
    return ui::ScrollBar::make(window_w - pad - 5, menu_top, 3, menu_shown() * option_h, total, menu_rows_shown, scroll_, 16);
}

int NpcWindow::text_rows() const { return lines_shown; }

int NpcWindow::width() const { return window_w; }

int NpcWindow::height() const {
    int h = body_top + body_h + 8;
    if (wait_ == Wait::menu) {
        h += menu_shown() * option_h + button_h + 6;
    } else if (wait_ == Wait::number || wait_ == Wait::text) {
        h += 26 + button_h + 6;
    } else {
        h += button_h + 6;
    }
    return h;
}

NpcWindow::Pick NpcWindow::pick(float mx, float my) const {
    if (!place.visible || mx < place.x || my < place.y || mx >= place.x + window_w || my >= place.y + float(height())) {
        return {};
    }
    const int lx = int(mx - place.x), ly = int(my - place.y);
    if (ly < title_h) return {Pick::Part::title, 0};
    // npc-links: a link label in the text (NpcBox.js .item-link / .navi-link).
    if (const auto* box = npc_markup::hit(links_, lx, ly)) return {Pick::Part::link, int(box - links_.data())};
    int y = menu_top;
    if (wait_ == Wait::menu) {
        const auto rows = menu_rows();
        const int shown = menu_shown();
        const bool bar = int(rows.size()) > shown;
        for (int r = 0; r < shown; ++r) {
            if (ly >= y && ly < y + option_h && (!bar || lx < window_w - pad - bar_room)) {
                return {Pick::Part::option, rows[std::size_t(scroll_ + r)]};
            }
            y += option_h;
        }
        if (ly >= y + 3 && ly < y + 3 + button_h && lx >= window_w - pad - 90) return {Pick::Part::cancel, 0};
        return {Pick::Part::frame, 0};
    }
    if (wait_ == Wait::number || wait_ == Wait::text) y += 26;
    if (wait_ != Wait::none && ly >= y + 3 && ly < y + 3 + button_h && lx >= window_w - pad - 90) {
        return {Pick::Part::button, 0};
    }
    return {Pick::Part::frame, 0};
}

std::array<float, 2> NpcWindow::button_centre() const {
    int y = body_top + body_h + 8;
    if (wait_ == Wait::number || wait_ == Wait::text) y += 26;
    return {place.x + window_w - pad - 45, place.y + float(y + 3 + button_h / 2)};
}

std::array<float, 2> NpcWindow::option_centre(int option) {
    keep_in_view(option);
    const auto rows = menu_rows();
    const auto it = std::find(rows.begin(), rows.end(), option);
    const int row = it == rows.end() ? 0 : int(it - rows.begin()) - scroll_;
    const int y = menu_top + row * option_h;
    return {place.x + (window_w - bar_room) / 2.f, place.y + float(y + option_h / 2)};
}

const ro::RasterImage& NpcWindow::image(const TextRenderer& text) {
    if (!dirty_ && image_.image.width && !ui::stale(image_.image)) return image_;
    dirty_ = false;
    const int h = height();
    image_ = window(text, window_w, h, "對話", "");
    auto& out = image_.image;
    fill(out, pad, body_top, window_w - 2 * pad, body_h, paper);
    frame(out, pad, body_top, window_w - 2 * pad, body_h, slot_edge);
    // Wrap every line into rows at word boundaries (CJK characters break
    // anywhere), keep the last rows that fit.
    const npc_markup::Measure measure = [&](const std::string& s, const Piece& style) {
        return piece_advance(text, s, style);
    };
    auto lines = lines_;
    for (auto& line : lines) line = npc_markup::item_icons(line, item_name);
    const auto rows = npc_markup::wrap(lines, text_default, window_w - 4 * pad, measure);
    const std::size_t first = rows.size() > std::size_t(lines_shown) ? rows.size() - std::size_t(lines_shown) : 0;
    // npc-links: where the link labels are, for pick() (window coordinates).
    links_ = npc_markup::link_boxes(rows, first, 2 * pad, body_top + 4, line_h, measure);
    int y = body_top + 4;
    for (std::size_t r = first; r < rows.size(); ++r) {
        int x = 2 * pad;
        for (const auto& piece : rows[r]) {
            const auto image = render_piece(text, piece.text, piece);
            text_left(out, image, x, y + line_h - 4);
            x += piece_advance(text, piece.text, piece);
        }
        y += line_h;
    }
    y = body_top + body_h + 8;
    const auto draw_button = [&](const std::string& label, int at_y, bool right) {
        const int bx = right ? window_w - pad - 90 : pad;
        fill(out, bx, at_y + 3, 90, button_h, button);
        frame(out, bx, at_y + 3, 90, button_h, slot_edge);
        text_at(out, text.render(label, 13, white), bx + 45, at_y + 3 + button_h - 6);
    };
    if (wait_ == Wait::menu) {
        const auto rows = menu_rows();
        const int shown = menu_shown();
        const auto bar = scroll_bar();
        const int row_w = window_w - 2 * pad - (bar.active() ? bar_room : 0);
        for (int r = 0; r < shown; ++r) {
            const int option = rows[std::size_t(scroll_ + r)];
            if (option == selected_) fill(out, pad, y, row_w, option_h, tab_on);
            int x = 2 * pad;
            for (const auto& piece : npc_markup::parse(drawn_[std::size_t(option - 1)], white)) {
                const auto image = render_piece(text, piece.text, piece);
                text_left(out, image, x, y + option_h - 5);
                x += piece_advance(text, piece.text, piece);
            }
            y += option_h;
        }
        if (bar.active()) {
            fill(out, bar.x, bar.y, bar.w, bar.h, slot_bg);
            fill(out, bar.x, bar.y + bar.thumb_top(), bar.w, bar.thumb_h(), dim);
        }
        draw_button("取消", y, true);
    } else if (wait_ == Wait::number || wait_ == Wait::text) {
        fill(out, pad, y, window_w - 2 * pad, 22, slot_bg);
        frame(out, pad, y, window_w - 2 * pad, 22, slot_edge);
        text_left(out, text.render(input_ + "|", 14, white), 2 * pad, y + 17);
        draw_button("確定", y + 26, true);
    } else if (wait_ == Wait::next) {
        draw_button("下一步", y, true);
    } else if (wait_ == Wait::close) {
        draw_button("關閉", y, true);
    }
    return image_;
}
