#include "windows/shop_window.hpp"

#include <algorithm>

using namespace ui;

namespace {
constexpr int window_w = 360, row_h = 30, rows_shown = 10, button_w = 90, button_h = 24;
constexpr int list_top = title_h + 6;
constexpr int footer_h = 22 + button_h + 2 * pad;
constexpr int choose_h = title_h + 20 + button_h + 2 * pad;

std::string money(std::int64_t value) {
    auto digits = std::to_string(value < 0 ? -value : value);
    for (int at = int(digits.size()) - 3; at > 0; at -= 3) digits.insert(std::size_t(at), ",");
    return (value < 0 ? "-" : "") + digits + " z";
}
} // namespace

void ShopWindow::choose(std::uint32_t npc) {
    mode_ = Mode::choose;
    npc_ = npc;
    rows_.clear();
    place.visible = true;
    placed = false;
    dirty_ = true;
}

void ShopWindow::show(Mode mode, std::vector<Row> rows) {
    mode_ = mode;
    rows_ = std::move(rows);
    scroll_ = 0;
    place.visible = true;
    dirty_ = true;
}

void ShopWindow::close() {
    heading.clear();
    ok_label.clear();
    mode_ = Mode::none;
    rows_.clear();
    place.visible = false;
    placed = false;
    dirty_ = true;
}

void ShopWindow::set_zeny(std::int64_t zeny) {
    if (zeny == zeny_) return;
    zeny_ = zeny;
    dirty_ = true;
}

void ShopWindow::set_cart(int row, int amount) {
    if (row < 0 || row >= int(rows_.size())) return;
    rows_[std::size_t(row)].cart = std::max(0, amount);
    dirty_ = true;
}

void ShopWindow::set_price(int row, std::int64_t price) {
    if (row < 0 || row >= int(rows_.size())) return;
    rows_[std::size_t(row)].price = std::max<std::int64_t>(0, price);
    dirty_ = true;
}

std::int64_t ShopWindow::total() const {
    std::int64_t sum = 0;
    for (const auto& row : rows_) sum += row.price * row.cart;
    return sum;
}

void ShopWindow::scroll(int rows) {
    const int next = std::clamp(scroll_ - rows, 0, std::max(0, int(rows_.size()) - rows_shown));
    if (next != scroll_) {
        scroll_ = next;
        dirty_ = true;
    }
}

ui::ScrollBar ShopWindow::scroll_bar() const {
    if (mode_ == Mode::choose || mode_ == Mode::none) return {};
    return ui::ScrollBar::make(window_w - 5, list_top, 3, rows_shown * row_h, int(rows_.size()), rows_shown, scroll_, 16);
}

void ShopWindow::scroll_to(int first_row) { scroll(scroll_ - first_row); }

int ShopWindow::width() const { return window_w; }

int ShopWindow::height() const {
    return mode_ == Mode::choose ? choose_h : list_top + rows_shown * row_h + footer_h;
}

ShopWindow::Pick ShopWindow::pick(float mx, float my) const {
    if (!place.visible || mx < place.x || my < place.y || mx >= place.x + window_w || my >= place.y + float(height())) {
        return {};
    }
    const int ly = int(my - place.y);
    const auto near = [&](Pick::Part part) {
        const auto c = button_centre(part);
        return std::abs(mx - c[0]) <= button_w / 2.f && std::abs(my - c[1]) <= button_h / 2.f;
    };
    if (ly < title_h) return {Pick::Part::title, -1};
    if (mode_ == Mode::choose) {
        for (const auto part : {Pick::Part::buy, Pick::Part::sell, Pick::Part::cancel}) {
            if (near(part)) return {part, -1};
        }
        return {Pick::Part::frame, -1};
    }
    if (near(Pick::Part::ok)) return {Pick::Part::ok, -1};
    if (near(Pick::Part::cancel)) return {Pick::Part::cancel, -1};
    const int row = (ly - list_top) / row_h;
    if (ly >= list_top && row < rows_shown && scroll_ + row < int(rows_.size())) return {Pick::Part::row, scroll_ + row};
    return {Pick::Part::frame, -1};
}

std::optional<std::array<float, 2>> ShopWindow::row_centre(int row) const {
    if (row < scroll_ || row >= scroll_ + rows_shown || row >= int(rows_.size())) return std::nullopt;
    return std::array<float, 2>{place.x + window_w / 2.f, place.y + float(list_top + (row - scroll_) * row_h + row_h / 2)};
}

std::optional<item_tooltip::Source> ShopWindow::item_at(float mx, float my) const {
    const auto hit = pick(mx, my);
    if (hit.part != Pick::Part::row) return std::nullopt;
    const auto& row = rows_[std::size_t(hit.row)];
    item_tooltip::Source source;
    source.item_id = row.item_id;
    source.refine = row.refine;
    source.identified = row.identified;
    source.cards = row.cards;
    source.options = row.options;
    source.grade = row.grade;
    return source;
}

std::array<float, 2> ShopWindow::button_centre(Pick::Part part) const {
    const float by = place.y + float(height() - pad - button_h / 2);
    switch (part) {
    case Pick::Part::buy: return {place.x + window_w / 2.f - button_w - 8, by};
    case Pick::Part::sell: return {place.x + window_w / 2.f, by};
    case Pick::Part::cancel:
        return mode_ == Mode::choose ? std::array<float, 2>{place.x + window_w / 2.f + button_w + 8, by}
                                     : std::array<float, 2>{place.x + window_w - pad - button_w / 2.f, by};
    case Pick::Part::ok: return {place.x + window_w - pad - button_w * 1.5f - 8, by};
    default: return {place.x, place.y};
    }
}

const ro::RasterImage& ShopWindow::image(const TextRenderer& text) {
    if (!dirty_ && image_.image.width && !ui::stale(image_.image)) return image_;
    dirty_ = false;
    const int h = height();
    const char* title = mode_ == Mode::buy ? "商店：購買" : mode_ == Mode::sell ? "商店：賣出" : "商店";
    image_ = window(text, window_w, h, heading.empty() ? std::string(title) : heading, "");
    auto& out = image_.image;
    const auto draw_button = [&](Pick::Part part, const char* label) {
        const auto c = button_centre(part);
        const int bx = int(c[0] - place.x) - button_w / 2, by = int(c[1] - place.y) - button_h / 2;
        fill(out, bx, by, button_w, button_h, button);
        frame(out, bx, by, button_w, button_h, slot_edge);
        text_at(out, text.render(label, 13, white), bx + button_w / 2, by + button_h - 6);
    };
    if (mode_ == Mode::choose) {
        text_at(out, text.render("要買東西還是賣東西？", 14, white), window_w / 2, title_h + 18);
        draw_button(Pick::Part::buy, "購買");
        draw_button(Pick::Part::sell, "賣出");
        draw_button(Pick::Part::cancel, "取消");
        return image_;
    }
    int y = list_top;
    for (int i = scroll_; i < int(rows_.size()) && i < scroll_ + rows_shown; ++i) {
        const auto& row = rows_[std::size_t(i)];
        fill(out, pad, y + 1, window_w - 2 * pad, row_h - 2, row.cart ? tab_on : slot_bg);
        if (row.icon) blit(out, *row.icon, pad + 3, y + 3);
        else frame(out, pad + 3, y + 3, 24, 24, slot_edge);
        auto name = row.name;
        if (mode_ == Mode::sell) name += " x" + std::to_string(row.max);
        text_left(out, text.render(name, 13, white), pad + 34, y + row_h - 9);
        text_right(out, text.render(money(row.price), 13, gold), window_w - pad - 58, y + row_h - 9);
        if (row.cart) text_right(out, text.render("x" + std::to_string(row.cart), 13, white), window_w - pad - 6, y + row_h - 9);
        y += row_h;
    }
    if (const auto bar = scroll_bar(); bar.active()) fill(out, bar.x, bar.y + bar.thumb_top(), bar.w, bar.thumb_h(), dim);
    const int fy = list_top + rows_shown * row_h + 4;
    const auto sum = total();
    const bool short_of_money = mode_ == Mode::buy && sum > zeny_;
    text_left(out, text.render("合計 " + money(sum), 13, short_of_money ? ro::Rgba{255, 120, 120, 255} : white), pad,
              fy + 15);
    text_right(out, text.render("持有 " + money(zeny_), 13, dim), window_w - pad, fy + 15);
    draw_button(Pick::Part::ok, !ok_label.empty() ? ok_label.c_str() : mode_ == Mode::buy ? "購買" : "賣出");
    draw_button(Pick::Part::cancel, "取消");
    return image_;
}
