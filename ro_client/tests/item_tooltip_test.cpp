// The item hover box text (item_tooltip.hpp): colour codes removed, blank
// edges dropped, long descriptions cut with a note, and the notes for the
// bag and the equipment window.
#include "windows/item_tooltip.hpp"

#include <cstdint>
#include <iostream>
#include <string>
#include <vector>

int main() {
    int failures = 0;
    const auto require = [&](bool ok, const std::string& what) {
        if (!ok) std::cerr << "FAIL: " << what << '\n', ++failures;
    };
    using namespace item_tooltip;

    // iteminfo style: ^RRGGBB codes, a trailing blank line.
    const auto lines = description_lines("\n回復少量 HP。\n^0000ff重量：^0000007\n^ff0000紅^ zz\n\n", 0);
    require(lines.size() == 3, "three lines");
    require(lines.size() == 3 && lines[0] == "回復少量 HP。", "first line kept");
    require(lines.size() == 3 && lines[1] == "重量：7", "colour codes removed");
    require(lines.size() == 3 && lines[2] == "紅^ zz", "a ^ without six hex digits stays");

    const auto sep = description_lines("Heals.\n_\nWeight: 7", 0);
    require(sep.size() == 3 && sep[1].empty() && sep[2] == "Weight: 7", "the _ separator is a blank row");

    // iteminfo links (ui_partials.tsv): the label stays, the target goes.
    require(strip_links("<NAVI>^4D4DFF[可至綿綿島附魔]^000000<INFO>mal_in01,19,110,0,100,0,0</INFO></NAVI>") ==
                "^4D4DFF[可至綿綿島附魔]^000000",
            "NAVI keeps the coloured label");
    require(strip_links("見<URL>[強化石箱子]<INFO>http://x/y</INFO></URL>。") == "見[強化石箱子]。", "URL");
    require(strip_links("<navi>a<info>m,1,2</info></navi>b") == "ab", "lower-case tags");
    require(strip_links("按 <Alt + S> 開啟") == "按 <Alt + S> 開啟", "other angle brackets are text");
    require(strip_links("<b>粗</b><font color=FF0000>紅</font>") == "粗紅", "b and font");
    require(strip_links("a < b") == "a < b", "a lone <");
    require(strip_links("<item name or ID>") == "<item name or ID>", "a tag has nothing but its name");
    // twRO's own quest text 8772: one <ITEM> is missing.
    require(strip_links("<ITEM>[老舊魔法圖]<INFO>7099</INFO></ITEM> 30個、[貓眼石]<INFO>7263</INFO></ITEM> 1個") ==
                "[老舊魔法圖] 30個、[貓眼石] 1個",
            "an unpaired closing tag");
    require(strip_links("報告即可。\n<TIPBOX>[說明]<INFO>8086</INFO></TIPBOX>") == "報告即可。\n[說明]", "TIPBOX");
    const auto navi = description_lines("說明\n<NAVI>^4D4DFF[前往]^000000<INFO>prontera,1,2</INFO></NAVI>", 0);
    require(navi.size() == 2 && navi[1] == "[前往]", "tooltip line without tags or colours");

    const auto cut = description_lines("1\n2\n3\n4\n5", 3);
    require(cut.size() == 3 && cut[0] == "1" && cut[1] == "2" && cut[2] == more_note, "cut to 3 with the note");
    require(description_lines("", 5).empty(), "no description, no lines");
    require(description_lines("a\r\nb", 0).size() == 2 && description_lines("a\r\nb", 0)[0] == "a", "CRLF");

    // Whose name is on it. 150123 = 2 << 16 | 19051, as skill_produce_mix writes it.
    {
        const auto text = [](std::size_t id, const char* fallback) {
            return id == 452 ? std::string("'s Ice") : std::string(fallback);
        };
        using Cards = std::array<std::uint32_t, 4>;
        const Cards brewed{0x00fe, 0, 19051, 2}, plain{4001, 0, 19051, 2}, none{};
        require(named_after(brewed) == 150123 && named_after(plain) == 0 && named_after(none) == 0, "whose name");
        require(named_after({0x0100, 1, 19051, 2}) == 0, "a pet egg has no maker");
        require(named(547, brewed, "白色纖細藥水", "Fay", text) == "Fay製造物品 白色纖細藥水", "a brewed potion");
        require(named(501, none, "紅色藥水", "", text) == "紅色藥水", "one from a shop");
        const auto forged = [&](std::uint32_t strength) {
            return named(1207, {0x00ff, strength, 19051, 2}, "短劍", "Yeef", text);
        };
        require(forged(0) == "Yeef製造物品 短劍", "a plain forged weapon");
        require(forged(1280 + 3) == "一級強悍 Yeef製造火屬性物品 短劍", "a Star Crumb and a Flame Heart: " + forged(1283));
        require(forged(2560 + 1) == "二級強悍 Yeef's Ice 短劍", "two, with the client's own words");
        require(forged(3840) == "三級強悍 Yeef製造物品 短劍", "three");
        require(named(1207, {0x00ff, 0, 19051, 2}, "短劍", "", text) == "不明製造物品 短劍", "a maker who is gone");
        require(named(2634, brewed, "新郎婚戒", "小美", text) == "小美新郎婚戒", "an engraved wedding ring");
    }

    Item potion;
    potion.name = "紅色藥水";
    potion.amount = 3;
    potion.usable = true;
    const auto bag = head_lines(potion);
    require(bag.size() == 2 && bag[0] == "紅色藥水 x3" && bag[1] == "雙擊使用", "bag potion");

    Item sword;
    sword.name = "短劍";
    sword.refine = 7;
    sword.worn = true;
    sword.in_equip_window = true;
    const auto worn = head_lines(sword);
    require(worn.size() == 2 && worn[0] == "+7 短劍" && worn[1] == "雙擊脫下", "equipment window");

    sword.in_equip_window = false;
    sword.identified = false;
    const auto unknown = head_lines(sword);
    require(unknown.size() == 3 && unknown[1] == "未鑑定" && unknown[2] == "已裝備", "bag, worn, unidentified");

    // shoptip56: what a shop row hands the tooltip (Source), cards, random
    // options and grade, and the hover spots of a window.
    require(card_ids({4001, 0, 4002, 0}) == std::vector<std::uint32_t>{4001, 4002}, "cards: empty slots skipped");
    require(card_ids({0x00ff, 4001, 0, 0}).empty(), "forged item: card1 0x00FF, no cards");
    require(card_ids({0x00fe, 1, 2, 3}).empty(), "made item: card1 0x00FE");
    require(card_ids({0x0100, 1, 2, 3}).empty(), "pet egg: card1 0x0100");

    Source carded;
    carded.item_id = 1201;
    carded.refine = 7;
    carded.grade = 4;
    carded.options = {{{17, 30, 0}, {}, {127, 5, 0}, {76, 0, 0}, {9999, -3, 0}}};
    carded.amount = 1;
    carded.cards = {4001, 4002, 0, 0};
    const auto names = [](std::uint32_t id) {
        return id == 1201 ? std::string("短劍") : id == 4001 ? std::string("波利卡片") : std::string("卡片 ") + std::to_string(id);
    };
    // twRO's own words (addrandomoptionnametable.lub).
    const auto option_text = [](int id) {
        return id == 17 ? std::string("ATK + %d") : id == 127 ? std::string("無視無型魔物的物理防禦力%d%% ")
               : id == 76 ? std::string("在鎧甲賦予無屬性") : std::string{};
    };
    const auto shown = head_lines(item_of(carded, names, option_text));
    require(shown.size() == 7 && shown[0] == "+7 [A] 短劍", "name with refine and grade");
    require(shown.size() == 7 && shown[1] == "卡片：波利卡片、卡片 4002", "card names");
    require(shown.size() == 7 && shown[2] == options_title && shown[3] == "  ATK + 30", "random option with its value");
    require(shown.size() == 7 && shown[4] == "  無視無型魔物的物理防禦力5%", "a percent sign, no space at the end");
    require(shown.size() == 7 && shown[5] == "  在鎧甲賦予無屬性", "an option without a value");
    require(shown.size() == 7 && shown[6] == "  第 9999 號屬性 -3", "an option that twRO's table does not have");
    require(option_lines({}, option_text).empty(), "no options, no lines");

    // Enchants lie past the item's own card slots; each comes with its effect.
    const auto effect = [](std::uint32_t id) {
        return id == 4001   ? std::string("LUK+1，完全迴避+1。\n_\n系列 : 卡片\n裝置 : 鎧甲\n重量 : 1")
               : id == 4714 ? std::string("INT+5。\n^ffffff_^000000")
                            : std::string("^32CD32MATK+10^000000\n\n精煉+7時，MATK再+10。");
    };
    const auto enchant_name = [](std::uint32_t id) {
        return id == 4001 ? std::string("波利卡片") : id == 4714 ? std::string("INT+5。") : std::string("魔法力量");
    };
    const auto in = sockets({4001, 0, 313093, 4714}, 1, enchant_name, effect);
    require(in.size() == 3 && !in[0].enchant && in[1].enchant && in[2].enchant, "one card, two enchants");
    require(in.size() == 3 && socket_title(in[0]) == "卡片：波利卡片" && socket_title(in[1]) == "附魔：魔法力量", "titles");
    require(in.size() == 3 && in[0].effects == std::vector<std::string>{"LUK+1，完全迴避+1。"}, "a card's effect only");
    require(in.size() == 3 && in[1].effects == std::vector<std::string>{"MATK+10", "精煉+7時，MATK再+10。"},
            "an enchant's effect, no colours or blank rows");
    require(in.size() == 3 && in[2].effects.empty(), "an effect that repeats the name is left out");
    require(sockets({0x00ff, 1, 2, 3}, 0, enchant_name, effect).empty(), "forged: no sockets");

    Source stack;
    stack.item_id = 501;
    stack.amount = 5;
    const auto potion_row = head_lines(item_of(stack, [](std::uint32_t) { return std::string("紅色藥水"); }));
    require(potion_row.size() == 1 && potion_row[0] == "紅色藥水 x5", "a stack from a shop row: no bag notes");

    // In the storage and the cart a double click takes the item out, whatever it is.
    potion.stored = true;
    const auto kept = head_lines(potion);
    require(kept.size() == 2 && kept[0] == "紅色藥水 x3" && kept[1] == "雙擊取出", "storage potion");

    Spots spots;
    require(!spots.at(5, 5), "no spots, nothing");
    spots.add(10, 20, 100, 30, carded);
    spots.add(10, 50, 100, 30, stack);
    require(spots.at(10, 20) && spots.at(10, 20)->item_id == 1201, "top-left corner is inside");
    require(spots.at(109, 79) && spots.at(109, 79)->item_id == 501, "second row");
    require(!spots.at(110, 25) && !spots.at(9, 25) && !spots.at(50, 80), "outside");
    spots.clear();
    require(!spots.at(50, 30), "cleared");

    if (failures == 0) std::cout << "item_tooltip_test: ok\n";
    return failures == 0 ? 0 : 1;
}
