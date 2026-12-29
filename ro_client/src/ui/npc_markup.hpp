#pragma once

// The markup NPC scripts and the twRO dialogue table use inside a line
// (npc-markup): rathena's ^RRGGBB colour codes, and the HTML-like tags of the
// official client's NPC box - <b>, <i>, <font color = RRGGBB, size = N> - and
// the links <NAVI>name<INFO>map,x,y,...</INFO></NAVI> (also ITEM, ITEMLINK,
// URL, TIPBOX), shown as their name; each label piece keeps its Link so
// NpcWindow can make it clickable (npc-links, link_boxes()).
//
// roBrowserLegacy keeps only <font>, <i> and <b> (src/Utils/HtmlHelper.js
// sanitizeHtml) and turns NAVI / ITEM into links (NpcBox.js). Anything else in
// angle brackets is text here: twRO lines say "<Alt + S>", "<Zzz>",
// "<STR+1, VIT+1, ...>" and mean it literally.

#include "ro/sprite.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <functional>
#include <optional>
#include <string>
#include <vector>

namespace npc_markup {

inline constexpr int base_size = 14; // the NPC window's text, pixels

// A link tag: <NAVI>, <ITEM> / <ITEMLINK>, <URL>, <TIPBOX>, with the text
// between <INFO> and </INFO>.
struct Link {
    enum class Kind { none, navi, item, url, tipbox };
    Kind kind = Kind::none;
    std::string info;
    bool operator==(const Link&) const = default;
};

struct Piece {
    std::string text;
    ro::Rgba color;
    bool bold = false, italic = false;
    int size = base_size; // pixel height for TextRenderer::render
    Link link;            // the link this piece is the label of
    bool operator==(const Piece&) const = default;
};

// Link colours on this project's dark window (own choice; roBrowser's
// NpcBox.css uses #0070c0 / #c00000 on a light box).
inline constexpr ro::Rgba item_link{120, 190, 255, 255};
inline constexpr ro::Rgba navi_link{255, 150, 150, 255};

// <font size = N>: N is for the official 12-pixel box (inference: roBrowser
// sets no size, so its UI default of 12 px applies); scaled to base_size and
// kept to what one 19-pixel row holds.
[[nodiscard]] int font_pixels(int size);

// One line split into styled pieces, `start` being the default colour.
// ^000000 goes back to `start` (black would vanish on the dark window).
// Unclosed tags end with the line; a stray closing tag is dropped; tags
// closed out of order (</FONT></B>) close the latest open one of that name.
[[nodiscard]] std::vector<Piece> parse(const std::string& line, ro::Rgba start);

// The line without markup (for widths, logs and tests).
[[nodiscard]] std::string plain(const std::string& line);

// "^i[501]", the picture of an item (rathena mesitemicon): shown here as a link with the item's name.
// `name_of` gives the name; an empty one leaves the code.
[[nodiscard]] std::string item_icons(const std::string& line, const std::function<std::string(std::uint32_t)>& name_of);

// The items a chat line links to, by name: "<ITEML>000021jn%07&00'00)00)00)00)00</ITEML>" -> "+7 短劍"
// (rathena ItemDatabase::create_item_link, itemdb.cpp:1283-1375; roBrowserLegacy src/DB/Items/ItemLink.js writes the
// same): 5 digits of equip location, 1 "is equipment", the item ID, then "%" refine, "&" look, "'" grade, the cards
// and the random options, all numbers in base 62. The server sends it for @autolootid, @iteminfo, @mobinfo, ...
// An item without a name stays as "道具 #id"; a link that cannot be read goes.
[[nodiscard]] std::string item_links(const std::string& line, const std::function<std::string(std::uint32_t)>& name_of);

// A chat line as it is shown: item_links(), and in what the server or an NPC says (`markup`) also the colour codes
// and tags taken out, since a chat row has one colour. What players type keeps its own signs.
[[nodiscard]] std::string chat_line(const std::string& line, bool markup,
                                    const std::function<std::string(std::uint32_t)>& name_of);

// The width a piece's text advances the pen (NpcWindow: TextRenderer::measure
// plus 1 for bold; tests use a fixed width per byte).
using Measure = std::function<int(const std::string& text, const Piece& style)>;

// Lines -> rows of pieces at most max_w wide, broken after a run of ASCII
// letters with its spaces or after any non-ASCII character (CJK text breaks
// anywhere). A link label split over two rows keeps its link on both parts.
[[nodiscard]] std::vector<std::vector<Piece>> wrap(const std::vector<std::string>& lines, ro::Rgba start, int max_w,
                                                   const Measure& measure);

// Where a link label is on screen, in the coordinates of the rows' origin.
struct LinkBox {
    int x = 0, y = 0, w = 0, h = 0;
    Link link;
    std::string label;
    [[nodiscard]] bool contains(int px, int py) const { return px >= x && px < x + w && py >= y && py < y + h; }
};
// Hit boxes of the clickable link pieces in rows[first..]: row r is at
// y0 + (r - first) * line_h, line_h high; pieces start at x0 and advance by
// `measure`. Only clickable kinds get a box (see clickable()).
[[nodiscard]] std::vector<LinkBox> link_boxes(const std::vector<std::vector<Piece>>& rows, std::size_t first, int x0,
                                              int y0, int line_h, const Measure& measure);
// The box under (x, y), or null.
[[nodiscard]] const LinkBox* hit(const std::vector<LinkBox>& boxes, int x, int y);

// What a click on a link does (NpcBox.js: item links open ItemInfo, NAVI
// links Navigation; URL and TIPBOX have no handler there). URL is clickable
// here to copy the address; TIPBOX is not (the client has no tip data).
[[nodiscard]] bool clickable(const Link& link);

// <NAVI> INFO "map,x,y,0,000,flag" (rathena npc/re/other/Global_Functions.txt
// F_Navi; NpcBox.js / Navigation.setNaviInfo reads the first three).
struct NaviTarget {
    std::string map;
    int x = 0, y = 0;
};
[[nodiscard]] std::optional<NaviTarget> navi_target(const std::string& info);
// <ITEM> INFO: the item ID (NpcBox.js parseInt; 0 or not a number: none).
[[nodiscard]] std::optional<std::uint32_t> item_id(const std::string& info);
// <URL> INFO "address,width,height" (the official client's web window
// size): the address alone.
[[nodiscard]] std::string url_address(const std::string& info);
// A label without the brackets twRO puts round it ("[道具店]" -> "道具店").
[[nodiscard]] std::string bare_label(const std::string& label);

// Rendered-text effects, on the image and its high-DPI copy: bold draws the
// text again 1 pixel (scale pixels on the copy) to the right; italic leans
// the rows right by a fifth of the height above them and widens the image to
// fit.
void embolden(ro::TextureImage& image);
void slant(ro::TextureImage& image);

} // namespace npc_markup
