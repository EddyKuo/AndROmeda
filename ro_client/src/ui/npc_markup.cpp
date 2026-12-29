// npc-markup: see npc_markup.hpp.
#include "ui/npc_markup.hpp"

#include "ui/line_break.hpp"
#include "ui/text_colour.hpp"

#include <algorithm>
#include <cctype>
#include <charconv>
#include <cmath>
#include <string_view>

namespace npc_markup {

namespace {

bool is_hex(char c) { return std::isxdigit(static_cast<unsigned char>(c)) != 0; }

std::string lower(std::string_view s) {
    std::string out(s);
    for (auto& c : out) c = char(std::tolower(static_cast<unsigned char>(c)));
    return out;
}

// Case-insensitive find of `what` in `text` from `from`.
std::size_t ifind(const std::string& text, std::string_view what, std::size_t from) {
    const auto low = lower(text);
    return low.find(lower(what), from);
}

ro::Rgba hex_colour(std::string_view hex) {
    const auto value = std::stoul(std::string(hex), nullptr, 16);
    return {std::uint8_t(value >> 16), std::uint8_t(value >> 8), std::uint8_t(value), 255};
}

struct Open {
    std::string name;  // "b", "i", "font"
    std::string attrs; // font: "color = ..., size = ..."
    Piece before;      // the style before this tag
};

// "color = 2ECCFA, size = 10" -> the style with them applied.
void font_attributes(std::string_view attrs, Piece& style) {
    const auto low = lower(attrs);
    auto value_of = [&](std::string_view key) -> std::string {
        const auto at = low.find(key);
        if (at == std::string::npos) return {};
        auto i = low.find('=', at + key.size());
        if (i == std::string::npos) return {};
        ++i;
        while (i < low.size() && (low[i] == ' ' || low[i] == '"' || low[i] == '\'' || low[i] == '#')) ++i;
        std::string v;
        while (i < low.size() && std::isalnum(static_cast<unsigned char>(low[i]))) v += low[i++];
        return v;
    };
    if (const auto c = value_of("color"); c.size() == 6 && std::all_of(c.begin(), c.end(), is_hex)) {
        style.color = hex_colour(c);
    }
    if (const auto s = value_of("size"); !s.empty() && std::all_of(s.begin(), s.end(), [](char d) { return std::isdigit(static_cast<unsigned char>(d)) != 0; })) {
        style.size = font_pixels(std::stoi(s));
    }
}

void apply(const Open& tag, Piece& style) {
    if (tag.name == "b") style.bold = true;
    else if (tag.name == "i") style.italic = true;
    else font_attributes(tag.attrs, style);
}

constexpr std::string_view link_tags[] = {"navi", "itemlink", "item", "url", "tipbox"};

} // namespace

int font_pixels(int size) {
    return std::clamp(int(std::lround(double(size) * base_size / 12.0)), 10, 18);
}

std::vector<Piece> parse(const std::string& line, ro::Rgba start) {
    std::vector<Piece> pieces;
    Piece style{{}, start};
    std::vector<Open> open;
    std::string text;
    auto flush = [&] {
        if (text.empty()) return;
        if (!pieces.empty() && pieces.back().color == style.color && pieces.back().bold == style.bold &&
            pieces.back().italic == style.italic && pieces.back().size == style.size &&
            pieces.back().link == style.link) {
            pieces.back().text += text;
        } else {
            Piece p = style;
            p.text = std::move(text);
            pieces.push_back(std::move(p));
        }
        text.clear();
    };
    for (std::size_t i = 0; i < line.size(); ++i) {
        const char c = line[i];
        if (c == '^' && i + 6 < line.size() &&
            std::all_of(line.begin() + std::ptrdiff_t(i) + 1, line.begin() + std::ptrdiff_t(i) + 7, is_hex)) {
            flush();
            const auto colour = hex_colour(std::string_view(line).substr(i + 1, 6));
            style.color = colour == ro::Rgba{0, 0, 0, 255} ? start : colour;
            i += 6;
            continue;
        }
        if (c != '<') {
            text += c;
            continue;
        }
        const auto close = line.find('>', i + 1);
        if (close == std::string::npos) {
            text += c;
            continue;
        }
        const std::string inner = line.substr(i + 1, close - i - 1);
        const bool closing = !inner.empty() && inner[0] == '/';
        const auto name_end = inner.find_first_of(" \t=", closing ? 1 : 0);
        const std::string name = lower(inner.substr(closing ? 1 : 0, name_end == std::string::npos
                                                                         ? std::string::npos
                                                                         : name_end - (closing ? 1 : 0)));
        // Links: <TAG>label<INFO>data</INFO></TAG> -> label.
        if (!closing && name_end == std::string::npos &&
            std::find(std::begin(link_tags), std::end(link_tags), name) != std::end(link_tags)) {
            const auto info = ifind(line, "<info>", close + 1);
            const auto info_end = info == std::string::npos ? info : ifind(line, "</info>", info);
            const std::string end_tag = "</" + name + ">";
            const auto tag_end = info_end == std::string::npos ? info_end : ifind(line, end_tag, info_end);
            if (tag_end != std::string::npos) {
                flush();
                const auto saved = style;
                style.color = name == "navi" ? navi_link : item_link;
                using Kind = Link::Kind;
                style.link = {name == "navi"  ? Kind::navi
                              : name == "url" ? Kind::url
                              : name == "tipbox" ? Kind::tipbox
                                                 : Kind::item,
                              line.substr(info + 6, info_end - info - 6)};
                // The label may carry ^RRGGBB itself (twRO: <NAVI>^4D4DFF[shepherd]^000000<INFO>);
                // ^000000 goes back to the link colour.
                const auto label = line.substr(close + 1, info - close - 1);
                const auto link_colour = style.color;
                for (std::size_t k = 0; k < label.size(); ++k) {
                    if (label[k] == '^' && k + 6 < label.size() &&
                        std::all_of(label.begin() + std::ptrdiff_t(k) + 1, label.begin() + std::ptrdiff_t(k) + 7,
                                    is_hex)) {
                        flush();
                        const auto colour = hex_colour(std::string_view(label).substr(k + 1, 6));
                        style.color = colour == ro::Rgba{0, 0, 0, 255} ? link_colour : colour;
                        k += 6;
                        continue;
                    }
                    text += label[k];
                }
                flush();
                style = saved;
                i = tag_end + end_tag.size() - 1;
                continue;
            }
        }
        const bool known = name == "b" || name == "i" || name == "font";
        if (!known || (name != "font" && name_end != std::string::npos && !closing)) {
            text += c; // not markup: "<Alt + S>", "<Zzz>"
            continue;
        }
        flush();
        if (closing) {
            // The latest open tag of that name goes; the ones opened after
            // it stay open and are applied again (misnested </FONT></B>).
            for (std::size_t k = open.size(); k-- > 0;) {
                if (open[k].name != name) continue;
                style = open[k].before;
                std::vector<Open> after(open.begin() + std::ptrdiff_t(k) + 1, open.end());
                open.resize(k);
                for (auto& tag : after) {
                    tag.before = style;
                    apply(tag, style);
                    open.push_back(std::move(tag));
                }
                break;
            }
        } else {
            Open tag{name, name_end == std::string::npos ? "" : inner.substr(name_end), style};
            apply(tag, style);
            open.push_back(std::move(tag));
        }
        i = close;
    }
    flush();
    // Data colours on a dark window (light default text): lift the dark ones
    // so ^0000FF and ^FF0000 stay readable (text_colour.hpp).
    if (text_colour::dark_panel(start)) {
        for (auto& piece : pieces) piece.color = text_colour::readable_on_dark(piece.color);
    }
    return pieces;
}

std::string item_icons(const std::string& line, const std::function<std::string(std::uint32_t)>& name_of) {
    std::string out;
    std::size_t done = 0;
    for (auto at = line.find("^i["); at != std::string::npos; at = line.find("^i[", at + 1)) {
        const auto end = line.find(']', at);
        if (end == std::string::npos) break;
        std::uint32_t id = 0;
        const auto* last = line.data() + end;
        const auto read = std::from_chars(line.data() + at + 3, last, id);
        if (read.ec != std::errc{} || read.ptr != last) continue;
        const auto name = name_of ? name_of(id) : std::string{};
        if (name.empty()) continue;
        out += line.substr(done, at - done) + "<ITEM>" + name + "<INFO>" + std::to_string(id) + "</INFO></ITEM>";
        done = end + 1;
    }
    return out + line.substr(done);
}

namespace {

// util::base62_encode (rathena src/common/utilities.cpp:146-163): 0-9, a-z, A-Z.
std::optional<std::uint32_t> base62(std::string_view digits) {
    std::uint64_t value = 0;
    for (const char c : digits) {
        const int d = c >= '0' && c <= '9'   ? c - '0'
                      : c >= 'a' && c <= 'z' ? c - 'a' + 10
                      : c >= 'A' && c <= 'Z' ? c - 'A' + 36
                                             : -1;
        if (d < 0) return std::nullopt;
        value = value * 62 + std::uint64_t(d);
        if (value > 0xffffffffull) return std::nullopt;
    }
    return digits.empty() ? std::nullopt : std::optional(std::uint32_t(value));
}

} // namespace

std::string item_links(const std::string& line, const std::function<std::string(std::uint32_t)>& name_of) {
    constexpr std::string_view open = "<ITEML>", close = "</ITEML>";
    constexpr std::size_t head = 6; // equip location and "is equipment"
    std::string out;
    std::size_t done = 0;
    for (auto at = line.find(open); at != std::string::npos; at = line.find(open, done)) {
        const auto end = line.find(close, at);
        if (end == std::string::npos) break;
        out += line.substr(done, at - done);
        done = end + close.size();
        const std::string_view data = std::string_view(line).substr(at + open.size(), end - at - open.size());
        if (data.size() <= head) continue;
        const auto digits = [&](std::size_t from) {
            std::size_t to = from;
            while (to < data.size() && std::isalnum(static_cast<unsigned char>(data[to]))) ++to;
            return data.substr(from, to - from);
        };
        const auto id = base62(digits(head));
        if (!id || !*id) continue;
        if (const auto refine = data.find('%'); refine != std::string_view::npos) {
            if (const auto level = base62(digits(refine + 1)); level && *level) out += "+" + std::to_string(*level) + " ";
        }
        const auto name = name_of ? name_of(*id) : std::string{};
        out += name.empty() ? "道具 #" + std::to_string(*id) : name;
    }
    return out + line.substr(done);
}

std::string chat_line(const std::string& line, bool markup, const std::function<std::string(std::uint32_t)>& name_of) {
    const auto named = item_links(line, name_of);
    return markup ? plain(named) : named;
}

std::vector<std::vector<Piece>> wrap(const std::vector<std::string>& lines, ro::Rgba start, int max_w,
                                     const Measure& measure) {
    std::vector<std::vector<Piece>> rows;
    for (const auto& line : lines) {
        std::vector<Piece> row;
        int row_w = 0;
        for (const auto& piece : parse(line, start)) {
            // Tokens: a run of ASCII letters with its trailing spaces, or one
            // non-ASCII character.
            std::vector<std::string> tokens;
            const auto glyph_at = [&](std::size_t at) {
                const auto c = static_cast<unsigned char>(piece.text[at]);
                return std::string_view(piece.text).substr(at, c < 0xc0 ? 1 : c < 0xe0 ? 2 : c < 0xf0 ? 3 : 4);
            };
            const auto token_end = [&](std::size_t at) {
                const auto c = static_cast<unsigned char>(piece.text[at]);
                std::size_t end = at;
                if (c < 0x80) {
                    while (end < piece.text.size() && static_cast<unsigned char>(piece.text[end]) < 0x80 &&
                           piece.text[end] != ' ') {
                        ++end;
                    }
                    while (end < piece.text.size() && piece.text[end] == ' ') ++end;
                    if (end == at) ++end;
                } else {
                    end = std::min(piece.text.size(), at + (c < 0xe0 ? 2 : c < 0xf0 ? 3 : 4));
                }
                return end;
            };
            for (std::size_t at = 0; at < piece.text.size();) {
                std::size_t end = token_end(at);
                // "「" takes the next one along, "。" stays with the one before it (line_break.hpp).
                if (line_break::never_last(piece.text.substr(at, end - at)) && end < piece.text.size()) end = token_end(end);
                while (end < piece.text.size() && line_break::never_first(glyph_at(end))) end += glyph_at(end).size();
                tokens.push_back(piece.text.substr(at, end - at));
                at = end;
            }
            auto part = [&](std::string text) {
                Piece out = piece;
                out.text = std::move(text);
                return out;
            };
            std::string run;
            for (const auto& token : tokens) {
                const int w = measure(run + token, piece);
                // "。" after a coloured word is a piece of its own: it hangs into the margin.
                const bool hangs = run.empty() && line_break::never_first(token);
                if (row_w + w > max_w && !hangs && (!run.empty() || !row.empty())) {
                    if (!run.empty()) row.push_back(part(run));
                    rows.push_back(std::move(row));
                    row.clear();
                    row_w = 0;
                    run.clear();
                }
                run += token;
            }
            if (!run.empty()) {
                row_w += measure(run, piece);
                row.push_back(part(run));
            }
        }
        rows.push_back(std::move(row));
    }
    return rows;
}

std::vector<LinkBox> link_boxes(const std::vector<std::vector<Piece>>& rows, std::size_t first, int x0, int y0,
                                int line_h, const Measure& measure) {
    std::vector<LinkBox> boxes;
    int y = y0;
    for (std::size_t r = first; r < rows.size(); ++r) {
        int x = x0;
        for (const auto& piece : rows[r]) {
            const int w = measure(piece.text, piece);
            if (clickable(piece.link)) {
                // The label continues the previous box when a link piece
                // follows it on the same row (a style change inside a label).
                if (!boxes.empty() && boxes.back().y == y && boxes.back().x + boxes.back().w == x &&
                    boxes.back().link == piece.link) {
                    boxes.back().w += w;
                    boxes.back().label += piece.text;
                } else {
                    boxes.push_back({x, y, w, line_h, piece.link, piece.text});
                }
            }
            x += w;
        }
        y += line_h;
    }
    return boxes;
}

const LinkBox* hit(const std::vector<LinkBox>& boxes, int x, int y) {
    for (const auto& box : boxes) {
        if (box.contains(x, y)) return &box;
    }
    return nullptr;
}

bool clickable(const Link& link) {
    using Kind = Link::Kind;
    switch (link.kind) {
    case Kind::navi: return navi_target(link.info).has_value();
    case Kind::item: return item_id(link.info).has_value();
    case Kind::url: return !url_address(link.info).empty();
    default: return false;
    }
}

namespace {

std::vector<std::string> split_commas(const std::string& text) {
    std::vector<std::string> parts(1);
    for (const char c : text) {
        if (c == ',') parts.emplace_back();
        else parts.back() += c;
    }
    return parts;
}

std::string trim(std::string text) {
    const auto first = text.find_first_not_of(" \t");
    if (first == std::string::npos) return {};
    return text.substr(first, text.find_last_not_of(" \t") - first + 1);
}

std::optional<int> number(const std::string& text) {
    const auto t = trim(text);
    if (t.empty() || t.size() > 9) return std::nullopt;
    for (std::size_t i = 0; i < t.size(); ++i) {
        if (!std::isdigit(static_cast<unsigned char>(t[i])) && !(i == 0 && t[i] == '-')) return std::nullopt;
    }
    if (t == "-") return std::nullopt;
    return std::stoi(t);
}

} // namespace

std::optional<NaviTarget> navi_target(const std::string& info) {
    const auto parts = split_commas(info);
    if (parts.size() < 3) return std::nullopt; // Navigation.setNaviInfo: fewer than 3 parts: nothing
    const auto map = trim(parts[0]);
    const auto x = number(parts[1]), y = number(parts[2]);
    if (map.empty() || !x || !y) return std::nullopt;
    return NaviTarget{map, *x, *y};
}

std::optional<std::uint32_t> item_id(const std::string& info) {
    const auto id = number(info);
    if (!id || *id <= 0) return std::nullopt; // NpcBox.js: !itemId -> nothing
    return std::uint32_t(*id);
}

std::string url_address(const std::string& info) {
    auto address = trim(info);
    // "http://...,1024,768": the last two numbers are the web window's size.
    const auto parts = split_commas(address);
    if (parts.size() >= 3 && number(parts[parts.size() - 1]) && number(parts[parts.size() - 2])) {
        address.clear();
        for (std::size_t i = 0; i + 2 < parts.size(); ++i) address += (i ? "," : "") + parts[i];
        address = trim(address);
    }
    return address;
}

std::string bare_label(const std::string& label) {
    std::string out;
    for (const char c : label) {
        if (c != '[' && c != ']') out += c;
    }
    return trim(out);
}

std::string plain(const std::string& line) {
    std::string out;
    for (const auto& p : parse(line, {255, 255, 255, 255})) out += p.text;
    return out;
}

namespace {

// Keeps the more opaque of the two pixels.
void over(ro::Rgba& dst, const ro::Rgba& src) {
    if (src[3] > dst[3]) dst = src;
}

void embolden_pixels(std::vector<ro::Rgba>& px, unsigned w, unsigned h, unsigned shift) {
    if (!w || !h || !shift) return;
    for (unsigned y = 0; y < h; ++y) {
        for (unsigned x = w; x-- > shift;) over(px[std::size_t(y) * w + x], px[std::size_t(y) * w + x - shift]);
    }
}

std::vector<ro::Rgba> slant_pixels(const std::vector<ro::Rgba>& px, unsigned w, unsigned h, unsigned extra) {
    std::vector<ro::Rgba> out(std::size_t(w + extra) * h, ro::Rgba{0, 0, 0, 0});
    for (unsigned y = 0; y < h; ++y) {
        const auto shift = unsigned(std::lround(double(h - 1 - y) / 5.0));
        for (unsigned x = 0; x < w; ++x) out[std::size_t(y) * (w + extra) + x + std::min(shift, extra)] =
            px[std::size_t(y) * w + x];
    }
    return out;
}

} // namespace

void embolden(ro::TextureImage& image) {
    embolden_pixels(image.pixels, image.width, image.height, 1);
    auto& d = image.detail;
    if (d.scale > 0) embolden_pixels(d.pixels, d.width, d.height, unsigned(std::max(1L, std::lround(d.scale))));
}

void slant(ro::TextureImage& image) {
    if (!image.width || !image.height) return;
    const auto extra = unsigned(std::lround(double(image.height - 1) / 5.0));
    image.pixels = slant_pixels(image.pixels, image.width, image.height, extra);
    image.width += extra;
    auto& d = image.detail;
    if (d.scale > 0 && d.width && d.height) {
        const auto dextra = unsigned(std::lround(double(d.height - 1) / 5.0));
        d.pixels = slant_pixels(d.pixels, d.width, d.height, dextra);
        d.width += dextra;
    }
}

} // namespace npc_markup
