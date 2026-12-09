#include "ui/chat_box.hpp"

#include <algorithm>
#include <array>

using namespace ui;

namespace {

constexpr int box_w = 470, line_h = 17, input_h = 22, tab_h = 18;
constexpr std::size_t max_lines = 300;

// Byte length of the UTF-8 sequence that starts with c (1 for stray bytes).
std::size_t sequence_length(unsigned char c) {
    return c < 0xc0 ? 1 : c < 0xe0 ? 2 : c < 0xf0 ? 3 : 4;
}

// Splits text into pieces no wider than width pixels at 13 px.
std::vector<std::string> wrap(const TextRenderer& text, const std::string& line, int width) {
    std::vector<std::string> pieces;
    std::size_t start = 0;
    while (start < line.size()) {
        std::size_t end = start, fits = start;
        while (end < line.size()) {
            end = std::min(line.size(), end + sequence_length(static_cast<unsigned char>(line[end])));
            if (int(text.render(line.substr(start, end - start), 13, white).image.width) > width) break;
            fits = end;
        }
        if (fits == start) fits = end; // one glyph wider than the box
        pieces.push_back(line.substr(start, fits - start));
        start = fits;
    }
    if (pieces.empty()) pieces.emplace_back();
    return pieces;
}

} // namespace

void ChatBox::add(std::string line, ro::Rgba color, int filter) {
    lines_.push_back({std::move(line), color, filter});
    while (lines_.size() > max_lines) lines_.pop_front();
    back_ = 0;
    dirty_ = true;
}

int ChatBox::lines_shown() const { return hotkeys::chat_height_lines(height_index_); }

void ChatBox::update_height(bool always_visible) {
    set_height_index(hotkeys::next_chat_height(height_index_, always_visible));
}

void ChatBox::set_height_index(int index) {
    index = std::clamp(index, 0, hotkeys::chat_height_count - 1);
    if (index == height_index_) return;
    height_index_ = index;
    back_ = 0; // updateHeight scrolls the active tab to the newest line
    dirty_ = true;
}

void ChatBox::set_input(std::string text) {
    input_ = std::move(text);
    dirty_ = true;
}

void ChatBox::scroll(int lines) {
    const int next = std::clamp(back_ + lines, 0, std::max(0, int(lines_.size()) - lines_shown()));
    if (next != back_) {
        back_ = next;
        dirty_ = true;
    }
}

int ChatBox::width() const { return box_w; }
int ChatBox::height() const {
    // updateHeight case 1: the header and body hidden, only the input line.
    return input_only() ? input_h : tab_h + 6 + lines_shown() * line_h + input_h;
}

bool ChatBox::contains(float mx, float my) const {
    return !hidden() && mx >= x && my >= y && mx < x + box_w && my < y + height();
}

int ChatBox::tab_at(float mx, float my) const {
    if (input_only() || my < y || my >= y + tab_h || mx < x) return none;
    const int at = int(mx - x);
    for (const auto& hit : tab_hits_) {
        if (at >= hit.x && at < hit.x + hit.w) return hit.id;
    }
    return none;
}

void ChatBox::type(std::string_view utf8) {
    if (input_.size() + utf8.size() > 200) return;
    input_ += utf8;
    dirty_ = true;
}

void ChatBox::backspace() {
    if (input_.empty()) return;
    std::size_t at = input_.size() - 1;
    while (at > 0 && (static_cast<unsigned char>(input_[at]) & 0xc0) == 0x80) --at;
    input_.erase(at);
    dirty_ = true;
}

std::string ChatBox::take_input() {
    auto line = std::move(input_);
    input_.clear();
    typing = false;
    dirty_ = true;
    return line;
}

void ChatBox::cancel_input() {
    input_.clear();
    typing = false;
    dirty_ = true;
}

const ro::RasterImage& ChatBox::image(const TextRenderer& text) {
    if (tabs_seen_ != tabs.version()) {
        tabs_seen_ = tabs.version();
        back_ = 0;
        dirty_ = true;
    }
    if (!dirty_ && drawn_typing_ == typing && image_.image.width && !ui::stale(image_.image)) return image_;
    dirty_ = false;
    drawn_typing_ = typing;
    image_ = {};
    auto& out = image_.image;
    const int box_h = height(), lines_shown = this->lines_shown();
    ui::canvas(out, int(box_w), int(box_h), ro::Rgba{20, 22, 30, 150}); // dpi-scale
    tab_hits_.clear();
    if (input_only()) {
        // hotkeys: ChatBox.js updateHeight case 1 (and 0 while typing).
        fill(out, 0, 0, box_w, input_h, typing ? ro::Rgba{36, 40, 54, 235} : ro::Rgba{28, 30, 40, 200});
        if (typing) text_left(out, text.render("> " + input_ + "|", 13, white), pad, box_h - 5);
        else text_left(out, text.render("Enter 開始輸入（F10 調整高度）", 12, dim), pad, box_h - 6);
        frame(out, 0, 0, box_w, box_h, ro::Rgba{80, 88, 108, 200});
        return image_;
    }
    // The tab strip (ChatBox.html table.header: the tabs, then the "+" and
    // the settings button); the active tab is lit.
    fill(out, 0, 0, box_w, tab_h, ro::Rgba{28, 30, 40, 210});
    int tx = 2;
    for (int i = 0; i < int(tabs.tabs().size()); ++i) {
        const auto label = text.render(tabs.tabs()[std::size_t(i)].name, 12, i == tabs.active() ? white : dim);
        const int w = int(label.image.width) + 14;
        if (i == tabs.active()) fill(out, tx, 1, w, tab_h - 1, ro::Rgba{70, 86, 120, 255});
        frame(out, tx, 1, w, tab_h - 1, ro::Rgba{80, 88, 108, 200});
        text_left(out, label, tx + 7, tab_h - 4);
        tab_hits_.push_back({tx, w, i});
        tx += w + 2;
    }
    for (const auto& [label, id] : {std::pair{"+", int(add_tab)}, std::pair{"設定", int(settings)}}) {
        const auto image = text.render(label, 12, white);
        const int w = int(image.image.width) + 12;
        frame(out, tx, 1, w, tab_h - 1, ro::Rgba{80, 88, 108, 200});
        text_left(out, image, tx + 6, tab_h - 4);
        tab_hits_.push_back({tx, w, id});
        tx += w + 2;
    }
    // Newest lines at the bottom; long lines wrap.
    std::vector<Line> shown;
    int skip = back_;
    for (auto it = lines_.rbegin(); it != lines_.rend() && int(shown.size()) < lines_shown; ++it) {
        if (!tabs.shows(it->filter)) continue;
        if (skip > 0) {
            --skip;
            continue;
        }
        auto pieces = wrap(text, it->text, box_w - 2 * pad);
        for (auto piece = pieces.rbegin(); piece != pieces.rend() && int(shown.size()) < lines_shown; ++piece) {
            shown.push_back({*piece, it->color, it->filter});
        }
    }
    int y = tab_h + 3 + lines_shown * line_h;
    for (const auto& line : shown) {
        text_left(out, text.render(line.text, 13, line.color), pad, y - 3);
        y -= line_h;
    }
    const int input_top = box_h - input_h;
    fill(out, 0, input_top, box_w, input_h, typing ? ro::Rgba{36, 40, 54, 235} : ro::Rgba{28, 30, 40, 200});
    fill(out, 0, input_top, box_w, 1, slot_edge);
    if (typing) {
        text_left(out, text.render("> " + input_ + "|", 13, white), pad, box_h - 5);
    } else {
        text_left(out, text.render("Enter 開始輸入（/w 名字 訊息 = 密語）", 12, dim), pad, box_h - 6);
    }
    frame(out, 0, 0, box_w, box_h, ro::Rgba{80, 88, 108, 200});
    return image_;
}

std::vector<std::string> read_message_table(std::string_view csv) {
    static constexpr std::string_view alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    std::array<int, 256> value{};
    value.fill(-1);
    for (std::size_t i = 0; i < alphabet.size(); ++i) value[static_cast<unsigned char>(alphabet[i])] = int(i);
    const auto base64 = [&](std::string_view in) {
        std::string out;
        unsigned bits = 0;
        int count = 0;
        for (const char c : in) {
            const int v = value[static_cast<unsigned char>(c)];
            if (v < 0) continue; // padding, CR
            bits = bits << 6 | unsigned(v);
            count += 6;
            if (count >= 8) {
                count -= 8;
                out += char(bits >> count & 0xff);
            }
        }
        return out;
    };
    std::vector<std::string> rows;
    std::size_t start = 0;
    while (start < csv.size()) {
        auto end = csv.find('\n', start);
        if (end == std::string_view::npos) end = csv.size();
        const auto line = csv.substr(start, end - start);
        const auto comma = line.find(',');
        rows.push_back(comma == std::string_view::npos ? std::string{} : base64(line.substr(comma + 1)));
        start = end + 1;
    }
    return rows;
}
