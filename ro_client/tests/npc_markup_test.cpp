// npc-markup (ui/npc_markup.hpp): ^RRGGBB, <b>, <i>, <font>, link tags, and
// text in angle brackets that is not markup. With a path to twro_text.tsv as
// the first argument it also checks that no line of the table keeps a tag
// after parsing.
#include "ui/npc_dialog.hpp"
#include "ui/npc_markup.hpp"
#include "ui/text_colour.hpp"

#include <fstream>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>

namespace {

using npc_markup::Piece;

constexpr ro::Rgba start{235, 235, 235, 255};
int failures = 0;

void check(bool ok, const std::string& what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}

ro::Rgba raw(unsigned v) { return {std::uint8_t(v >> 16), std::uint8_t(v >> 8), std::uint8_t(v), 255}; }
// A data colour as the dark NPC window shows it (text_colour.hpp).
ro::Rgba rgb(unsigned v) { return text_colour::readable_on_dark(raw(v)); }

const Piece* find(const std::vector<Piece>& pieces, const std::string& text) {
    for (const auto& p : pieces) {
        if (p.text == text) return &p;
    }
    return nullptr;
}

void soda_machine() {
    // twro_text.tsv, [Carbonated Water Vending Machine] (the line the user saw with <b>).
    const std::string line = "[汽水販賣機]\n來一杯<i>清涼</i>的<b>{*}</b>，\n讓<font color = DF0101>脹氣</font>的肚子"
                             "<font color = 2ECCFA>暢通無阻</font>！\n對腹急、暴飲暴食、消化不良有<b>絕佳效果</b>。";
    const auto pieces = npc_markup::parse(line, start);
    check(npc_markup::plain(line) == "[汽水販賣機]\n來一杯清涼的{*}，\n讓脹氣的肚子暢通無阻！\n對腹急、暴飲暴食、消化不良有絕佳效果。",
          "soda: plain text");
    const auto* cool = find(pieces, "清涼");
    check(cool && cool->italic && !cool->bold && cool->color == start, "soda: <i>");
    const auto* star = find(pieces, "{*}");
    check(star && star->bold && !star->italic, "soda: <b>{*}</b>");
    const auto* gas = find(pieces, "脹氣");
    check(gas && gas->color == rgb(0xDF0101) && !gas->bold, "soda: <font color = DF0101>");
    const auto* flow = find(pieces, "暢通無阻");
    check(flow && flow->color == rgb(0x2ECCFA), "soda: <font color = 2ECCFA>");
    const auto* best = find(pieces, "絕佳效果");
    check(best && best->bold, "soda: second <b>");
    const auto* after = find(pieces, "的肚子");
    check(after && after->color == start && !after->bold, "soda: colour ends with </font>");

    const auto caution = npc_markup::parse("<font size = 10, color = DF0101>注意</font>", start);
    check(caution.size() == 1 && caution[0].size == npc_markup::font_pixels(10) && caution[0].color == rgb(0xDF0101),
          "font size and colour together");
}

void links_and_literals() {
    const auto navi = npc_markup::parse("標記了<NAVI>旅館<INFO>harboro1,156,215,0,000,0</INFO></NAVI>的位置", start);
    check(npc_markup::plain("標記了<NAVI>旅館<INFO>harboro1,156,215,0,000,0</INFO></NAVI>的位置") == "標記了旅館的位置",
          "NAVI shows its name");
    const auto* inn = find(navi, "旅館");
    check(inn && inn->color == npc_markup::navi_link, "NAVI link colour");
    const auto item = npc_markup::parse("5個<ITEM>{*}<INFO>23143</INFO></ITEM>和", start);
    const auto* it = find(item, "{*}");
    check(it && it->color == npc_markup::item_link, "ITEM link");
    check(npc_markup::plain("<TIPBOX>[某個地方]<INFO>8086</INFO></TIPBOX>") == "[某個地方]", "TIPBOX");
    check(npc_markup::plain("<URL>[說明]<INFO>http://ro.gnjoy.com/guide/,10</INFO></URL>") == "[說明]", "URL");
    // A link without its closing tags is left as text.
    check(npc_markup::plain("<NAVI>broken") == "<NAVI>broken", "unclosed NAVI kept");

    // Angle brackets that are text in twRO lines.
    check(npc_markup::plain("按<Alt + S>打開") == "按<Alt + S>打開", "<Alt + S> kept");
    check(npc_markup::plain("頭上冒出<Zzz>。") == "頭上冒出<Zzz>。", "<Zzz> kept");
    const auto stats = npc_markup::parse("獲得^FF0000<STR+1, VIT+1>^000000！", start);
    const auto* bonus = find(stats, "<STR+1, VIT+1>");
    check(bonus && bonus->color == rgb(0xFF0000), "<STR+1, ...> kept, coloured");
    check(npc_markup::plain("a < b > c") == "a < b > c", "lone < > kept");
    check(npc_markup::plain("<binary>") == "<binary>", "<binary> is not <b>");
}

void nesting() {
    // twro_text.tsv: <FONT SIZE = 14><B>^e5555e...^000000</FONT></B> (closed out of order).
    const auto pieces = npc_markup::parse("<FONT SIZE = 14><B>^e5555e紅字^000000</FONT></B>後", start);
    const auto* red = find(pieces, "紅字");
    check(red && red->bold && red->size == npc_markup::font_pixels(14) && red->color == rgb(0xe5555e),
          "misnested: inside");
    const auto* tail = find(pieces, "後");
    check(tail && !tail->bold && tail->size == npc_markup::base_size && tail->color == start, "misnested: after both close");
    // </FONT> first: bold stays until </B>.
    const auto mid = npc_markup::parse("<font color = 0000CD><b>甲</font>乙</b>丙", start);
    const auto* yi = find(mid, "乙");
    check(yi && yi->bold && yi->color == start, "misnested: bold kept after </font>");
    const auto* bing = find(mid, "丙");
    check(bing && !bing->bold, "misnested: </b> ends it");

    check(npc_markup::plain("x</b>y") == "xy", "stray closing tag dropped");
    const auto open = npc_markup::parse("<b>粗", start);
    check(open.size() == 1 && open[0].bold, "unclosed <b> runs to the end");
    const auto colours = npc_markup::parse("^ff0000紅^000000白", start);
    check(colours.size() == 2 && colours[0].color == rgb(0xff0000) && colours[1].color == start, "^000000 resets");
    check(npc_markup::font_pixels(10) == 12 && npc_markup::font_pixels(14) == 16 && npc_markup::font_pixels(18) == 18 &&
              npc_markup::font_pixels(9) == 11,
          "font sizes scale from 12 px and stay within the row");
}

void effects() {
    ro::TextureImage img;
    img.width = 4, img.height = 6;
    img.pixels.assign(24, ro::Rgba{0, 0, 0, 0});
    img.pixels[0] = {255, 255, 255, 255}; // top-left
    auto bold = img;
    npc_markup::embolden(bold);
    check(bold.width == 4 && bold.pixels[1][3] == 255 && bold.pixels[0][3] == 255, "embolden copies 1 px right");
    auto lean = img;
    npc_markup::slant(lean);
    check(lean.width == 5 && lean.pixels.size() == 30, "slant widens by height / 5");
    check(lean.pixels[1][3] == 255 && lean.pixels[0][3] == 0, "slant moves the top row right");
}

// Every say / menu line of the table, both columns: no markup left after parsing.
void whole_table(const std::string& path) {
    std::ifstream in(path);
    if (!in) {
        std::cout << "table check skipped: " << path << " not found\n";
        return;
    }
    const char* leftovers[] = {"<b>", "</b>", "<i>", "</i>", "<font", "</font", "<navi>", "<info>", "<item>", "<url>",
                               "<tipbox>"};
    std::string row;
    int lines = 0, tagged = 0, bad = 0;
    while (std::getline(in, row)) {
        if (!row.starts_with("say\t") && !row.starts_with("menu\t")) continue;
        const auto a = row.find('\t'), b = row.find('\t', a + 1);
        if (b == std::string::npos) continue;
        for (const auto& cell : {row.substr(a + 1, b - a - 1), row.substr(b + 1)}) {
            ++lines;
            if (cell.find('<') == std::string::npos) continue;
            ++tagged;
            std::string low = npc_markup::plain(cell);
            for (auto& c : low) c = char(std::tolower(static_cast<unsigned char>(c)));
            for (const char* tag : leftovers) {
                if (low.find(tag) != std::string::npos) {
                    if (++bad <= 5) std::cerr << "left " << tag << " in: " << cell.substr(0, 160) << '\n';
                    break;
                }
            }
        }
    }
    std::cout << "table: " << lines << " cells, " << tagged << " with '<', " << bad << " with markup left\n";
    check(lines > 1000, "table read");
    check(bad == 0, "no markup left in the table");
}

// npc-links: each link piece carries its kind and INFO; hit boxes sit where
// the label is drawn and map back to the right link.
void link_mapping() {
    using Kind = npc_markup::Link::Kind;
    const auto navi = npc_markup::parse("標記了<NAVI>旅館<INFO>harboro1,156,215,0,000,0</INFO></NAVI>的位置", start);
    const auto* inn = find(navi, "旅館");
    check(inn && inn->link.kind == Kind::navi && inn->link.info == "harboro1,156,215,0,000,0", "NAVI link and INFO");
    check(navi.size() == 3 && navi[0].link.kind == Kind::none && navi[2].link.kind == Kind::none,
          "text round a link has no link");
    // Two item links side by side stay two pieces (same colour, other INFO).
    const auto two = npc_markup::parse("<ITEM>A<INFO>23143</INFO></ITEM><ITEMLINK>B<INFO>23142</INFO></ITEMLINK>", start);
    check(two.size() == 2 && two[0].link.info == "23143" && two[1].link.info == "23142" &&
              two[1].link.kind == Kind::item, "adjacent ITEM / ITEMLINK not merged");
    const auto url = npc_markup::parse("<URL>[指南]<INFO>http://ro.gnjoy.com/guide/systeminfo/,1024,768</INFO></URL>", start);
    check(url.size() == 1 && url[0].link.kind == Kind::url, "URL link");
    const auto tip = npc_markup::parse("<TIPBOX>[清單]<INFO>9163</INFO></TIPBOX>", start);
    check(tip.size() == 1 && tip[0].link.kind == Kind::tipbox && tip[0].link.info == "9163", "TIPBOX link");

    // INFO readers.
    const auto target = npc_markup::navi_target("harboro1,156,215,0,000,0");
    check(target && target->map == "harboro1" && target->x == 156 && target->y == 215, "navi_target");
    check(!npc_markup::navi_target("harboro1,156"), "navi_target needs map,x,y");
    check(!npc_markup::navi_target("prontera,x,1"), "navi_target needs numbers");
    check(npc_markup::item_id("23143") == 23143u && !npc_markup::item_id("0") && !npc_markup::item_id("{*}"),
          "item_id");
    check(npc_markup::url_address("http://ro.gnjoy.com/guide/systeminfo/,1024,768") ==
              "http://ro.gnjoy.com/guide/systeminfo/", "url_address drops the window size");
    check(npc_markup::url_address("http://a.example/?q=1,2") == "http://a.example/?q=1,2", "url_address keeps one comma pair");
    check(npc_markup::bare_label("[道具店]") == "道具店", "bare_label");
    check(npc_markup::clickable({Kind::navi, "prontera,150,150"}) && npc_markup::clickable({Kind::item, "501"}) &&
              npc_markup::clickable({Kind::url, "http://x/,1,1"}) && !npc_markup::clickable({Kind::tipbox, "9163"}) &&
              !npc_markup::clickable({Kind::item, "abc"}),
          "clickable kinds");

    // Hit boxes: 10 px per byte, rows 19 px from (8, 30). "AB" + link "CD"
    // + "E" on row 0; the box covers x 28..48, y 30..49.
    const npc_markup::Measure measure = [](const std::string& text, const Piece&) { return int(text.size()) * 10; };
    const auto rows = npc_markup::wrap({"AB<NAVI>CD<INFO>prontera,150,180</INFO></NAVI>E",
                                        "<ITEM>XY<INFO>501</INFO></ITEM> <TIPBOX>T<INFO>1</INFO></TIPBOX>"},
                                       start, 1000, measure);
    check(rows.size() == 2, "two rows");
    const auto boxes = npc_markup::link_boxes(rows, 0, 8, 30, 19, measure);
    check(boxes.size() == 2, "two clickable boxes (TIPBOX has none)");
    if (boxes.size() == 2) {
        check(boxes[0].x == 28 && boxes[0].w == 20 && boxes[0].y == 30 && boxes[0].h == 19 &&
                  boxes[0].link.kind == Kind::navi && boxes[0].label == "CD", "NAVI box");
        check(boxes[1].x == 8 && boxes[1].w == 20 && boxes[1].y == 49 && boxes[1].link.info == "501", "ITEM box");
    }
    const auto* a = npc_markup::hit(boxes, 30, 35);
    check(a && a->link.kind == Kind::navi, "hit inside NAVI");
    check(!npc_markup::hit(boxes, 27, 35) && !npc_markup::hit(boxes, 48, 35), "hit edges are exclusive");
    check(npc_markup::hit(boxes, 10, 50) && npc_markup::hit(boxes, 10, 50)->link.kind == Kind::item, "hit ITEM row 2");
    check(!npc_markup::hit(boxes, 40, 50), "TIPBOX (x 38..48) not hit");
    // Only the rows shown count: first = 1 puts row 1 at the top.
    const auto shown = npc_markup::link_boxes(rows, 1, 8, 30, 19, measure);
    check(shown.size() == 1 && shown[0].y == 30 && shown[0].link.kind == Kind::item, "scrolled rows");
    // A label wrapped onto two rows: both parts are boxes of the same link.
    const auto wrapped = npc_markup::wrap({"AAAA<NAVI>BB CC<INFO>izlude,10,20</INFO></NAVI>"}, start, 70, measure);
    const auto parts = npc_markup::link_boxes(wrapped, 0, 0, 0, 19, measure);
    check(wrapped.size() == 2 && parts.size() == 2 && parts[0].link == parts[1].link && parts[1].y == 19,
          "wrapped label: two boxes, one link");
    // "。" does not begin a row, also when it is a piece of its own after a coloured word; "「" does not end one.
    const auto text_of = [](const std::vector<Piece>& row) {
        std::string all;
        for (const auto& piece : row) all += piece.text;
        return all;
    };
    const auto stop = npc_markup::wrap({"一二三四。五"}, start, 120, measure);
    check(stop.size() == 2 && text_of(stop[0]) == "一二三" && text_of(stop[1]) == "四。五", "a full stop takes the last character along");
    const auto hung = npc_markup::wrap({"一二^FF0000三四^000000。五"}, start, 120, measure);
    check(hung.size() == 2 && text_of(hung[0]) == "一二三四。" && text_of(hung[1]) == "五", "a full stop after a coloured word hangs");
    const auto quote = npc_markup::wrap({"一二三「四」五"}, start, 120, measure);
    check(quote.size() == 2 && text_of(quote[0]) == "一二三" && text_of(quote[1]) == "「四」五", "a bracket stays with its word");
    // mesitemicon: "^i[501]" is shown as the item's name, a link to its description.
    const auto name_of = [](std::uint32_t id) { return id == 501 ? std::string("紅色藥水") : std::string{}; };
    check(npc_markup::plain(npc_markup::item_icons("要 ^i[501] 和 ^i[9] ^i[x]", name_of)) == "要 紅色藥水 和 ^i[9] ^i[x]", "item icons");
    const auto icon = npc_markup::parse(npc_markup::item_icons("^i[501]", name_of), start);
    check(icon.size() == 1 && icon[0].link.kind == Kind::item && icon[0].link.info == "501", "an item icon is a link");
    // The item links of the server's chat lines (ro_server ItemLink.cs, rathena create_item_link).
    const auto linked = [](std::uint32_t id) {
        return id == 909 ? std::string("傑勒比結晶") : id == 1201 ? std::string("短劍") : std::string{};
    };
    check(npc_markup::item_links("道具：「<ITEML>000000eF'00)00)00)00)00</ITEML>」（編號：909）", linked) ==
              "道具：「傑勒比結晶」（編號：909）",
          "an item link by name");
    check(npc_markup::item_links("<ITEML>000021jn%07&00'00)00)00)00)00+01,00-05</ITEML> [0]", linked) == "+7 短劍 [0]",
          "a refined weapon with options");
    check(npc_markup::item_links("a <ITEML>00000088</ITEML> b <ITEML>000000eF</ITEML>", linked) ==
              "a 道具 #504 b 傑勒比結晶",
          "an unknown item by number, two links in a line");
    check(npc_markup::item_links("x<ITEML>00</ITEML>y<ITEML>000000", linked) == "xy<ITEML>000000", "links that cannot be read");
    check(npc_markup::chat_line("^FF0000夏洛絲^000000：<b>好</b> <Alt + S>", true, linked) == "夏洛絲：好 <Alt + S>",
          "an NPC's chat line without codes");
    check(npc_markup::chat_line("^FF0000 <b>x</b>", false, linked) == "^FF0000 <b>x</b>", "a player's own signs stay");
    // ^RRGGBB inside a label (twRO lasa_fild guides): coloured, not shown.
    const auto shepherd =
        npc_markup::parse("<NAVI>^4D4DFF[牧羊人]^000000<INFO>lasa_fild01,353,370,000,1,</INFO></NAVI>", start);
    check(shepherd.size() == 1 && shepherd[0].text == "[牧羊人]" && shepherd[0].color == rgb(0x4D4DFF) &&
              shepherd[0].link.kind == Kind::navi && npc_markup::navi_target(shepherd[0].link.info).has_value(),
          "colour code inside a NAVI label");
    // A colour change inside a label: two pieces, one box.
    const auto styled = npc_markup::wrap({"<NAVI>^FF0000AB^000000CD<INFO>izlude,10,20</INFO></NAVI>"}, start, 1000,
                                         measure);
    const auto merged = npc_markup::link_boxes(styled, 0, 0, 0, 19, measure);
    check(styled.size() == 1 && styled[0].size() == 2 && styled[0][1].color == npc_markup::navi_link,
          "^000000 in a label goes back to the link colour");
    check(merged.size() == 1 && merged[0].w == 40 && merged[0].label == "ABCD", "styled label is one box");
}

} // namespace

// Dark codes are lifted on the dark window, keeping their hue; light ones and
// text on a light page are left alone.
void readable_colours() {
    const auto blue = npc_markup::parse("^0000FFblue^000000", start);
    check(blue.size() == 1 && text_colour::luma(blue[0].color) >= text_colour::min_luma &&
              blue[0].color[2] == 255 && blue[0].color[0] == blue[0].color[1] && blue[0].color[0] < 200,
          "^0000FF lifted to a light blue");
    const auto red = npc_markup::parse("^FF0000red^000000", start);
    check(red.size() == 1 && text_colour::luma(red[0].color) >= text_colour::min_luma && red[0].color[0] == 255 &&
              red[0].color[1] == red[0].color[2] && red[0].color[1] < 200,
          "^FF0000 lifted to a light red");
    const auto green = npc_markup::parse("^2ECCFAcyan^000000", start);
    check(green.size() == 1 && green[0].color == raw(0x2ECCFA), "light colour unchanged");
    const auto page = npc_markup::parse("^0000FFblue^000000", ro::Rgba{0, 0, 0, 255});
    check(page.size() == 1 && page[0].color == raw(0x0000FF), "light page keeps the colour");
}

// "warp ...; close;": the close button without a window is answered, nothing else is.
void orphan_close() {
    ro::protocol::NpcDialog packet{};
    packet.kind = ro::protocol::NpcDialog::Kind::close;
    check(NpcWindow::orphan_close(packet, false), "a close without a window is answered");
    check(!NpcWindow::orphan_close(packet, true), "a close with a window waits for the player");
    packet.kind = ro::protocol::NpcDialog::Kind::say;
    check(!NpcWindow::orphan_close(packet, false), "a line opens the window");
}

int main(int argc, char** argv) {
    orphan_close();
    readable_colours();
    soda_machine();
    links_and_literals();
    link_mapping();
    nesting();
    effects();
    if (argc > 1) whole_table(argv[1]);
    if (failures) return 1;
    std::cout << "npc_markup ok\n";
    return 0;
}
