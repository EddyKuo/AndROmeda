// The item hover box text (item_tooltip.hpp): colour codes removed, blank
// edges dropped, long descriptions cut with a note, and the notes for the
// bag and the equipment window.
#include "windows/item_tooltip.hpp"

#include <iostream>
#include <string>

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

    const auto cut = description_lines("1\n2\n3\n4\n5", 3);
    require(cut.size() == 3 && cut[0] == "1" && cut[1] == "2" && cut[2] == more_note, "cut to 3 with the note");
    require(description_lines("", 5).empty(), "no description, no lines");
    require(description_lines("a\r\nb", 0).size() == 2 && description_lines("a\r\nb", 0)[0] == "a", "CRLF");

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

    if (failures == 0) std::cout << "item_tooltip_test: ok\n";
    return failures == 0 ? 0 : 1;
}
