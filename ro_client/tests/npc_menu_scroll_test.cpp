// npc-menu-scroll: an NPC menu longer than NpcWindow::menu_rows_shown (the
// free warper's 37 towns) shows that many rows and scrolls; the window no
// longer grows past the screen. Picking, keyboard selection, the wheel, the
// scroll bar and option_centre() all follow the rows shown.
#include "ui/npc_dialog.hpp"
#include "ui/menu_labels.hpp"

#include <cstdio>
#include <string>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}

using Kind = ro::protocol::NpcDialog::Kind;

NpcWindow menu_window(const std::vector<std::string>& options) {
    NpcWindow w;
    ro::protocol::NpcDialog say{Kind::say, 7, "要去哪裡呢？", {}};
    w.apply(say);
    ro::protocol::NpcDialog menu{Kind::menu, 7, "", options};
    w.apply(menu);
    w.place = {true, 100, 40};
    return w;
}

std::vector<std::string> numbered(int count) {
    std::vector<std::string> out;
    for (int i = 1; i <= count; ++i) out.push_back("地點" + std::to_string(i));
    return out;
}

int picked_option(const NpcWindow& w, std::array<float, 2> at) {
    const auto p = w.pick(at[0], at[1]);
    return p.part == NpcWindow::Pick::Part::option ? p.option : -1;
}

void test_short_menu_does_not_scroll() {
    auto w = menu_window({"城鎮", "野外", "迷宮", "離開"});
    check(!w.scroll_bar().active(), "four options: no bar");
    check(w.scroll_first() == 0, "four options: first row 0");
    check(picked_option(w, w.option_centre(4)) == 4, "four options: the last one is picked");
}

void test_long_menu_is_capped_and_scrolls() {
    const int count = 37;
    auto short_w = menu_window(numbered(NpcWindow::menu_rows_shown));
    auto w = menu_window(numbered(count));
    check(w.height() == short_w.height(), "37 options: as tall as a full 10-row menu");
    check(w.height() < 600, "37 options: fits a 720 px screen");
    const auto bar = w.scroll_bar();
    check(bar.active() && bar.total == count && bar.shown == NpcWindow::menu_rows_shown, "37 options: bar shown");

    // The first row is option 1; the keyboard walks down and the list follows.
    check(w.selected() == 1, "first option selected");
    for (int i = 0; i < 12; ++i) w.move_selection(1);
    check(w.selected() == 13, "twelve downs: option 13");
    check(w.scroll_first() == 13 - NpcWindow::menu_rows_shown, "selection kept in view at the bottom");
    for (int i = 0; i < 12; ++i) w.move_selection(-1);
    check(w.selected() == 1 && w.scroll_first() == 0, "back up: list back at the top");
    w.move_selection(-1); // wraps to the last option
    check(w.selected() == count && w.scroll_first() == count - NpcWindow::menu_rows_shown, "wrap to the last: list at the end");

    // Wheel: scroll(+1) is up, clamped at both ends.
    w.scroll(100);
    check(w.scroll_first() == 0, "scroll up past the top: 0");
    w.scroll(-3);
    check(w.scroll_first() == 3, "wheel down three rows");
    w.scroll(-100);
    check(w.scroll_first() == count - NpcWindow::menu_rows_shown, "scroll down past the end: last page");

    // The rows shown are the ones picked; a hidden option is scrolled to.
    w.scroll_to(0);
    check(picked_option(w, w.option_centre(37)) == 37, "option 37 scrolled into view and picked");
    check(w.scroll_first() == count - NpcWindow::menu_rows_shown, "option_centre scrolled to the end");
    check(picked_option(w, w.option_centre(2)) == 2, "option 2 scrolled back into view and picked");
    const auto top = w.option_centre(2);
    check(top[1] < w.place.y + float(w.height()), "option inside the window");

    // A click on the bar is not a row.
    const auto b = w.scroll_bar();
    const auto on_bar = w.pick(w.place.x + float(b.x) + 1, w.place.y + float(b.y) + 2);
    check(on_bar.part != NpcWindow::Pick::Part::option, "the bar is not an option");
}

void test_empty_options_skipped() {
    auto options = numbered(14);
    options[1].clear(); // rAthena select() hides empty entries
    options[5].clear();
    auto w = menu_window(options);
    check(w.scroll_bar().total == 12, "empty options are not rows");
    check(picked_option(w, w.option_centre(14)) == 14, "the last option still picked");
    check(picked_option(w, w.option_centre(3)) == 3, "option 3 is the second row");
}

void test_next_menu_starts_at_top() {
    auto w = menu_window(numbered(37));
    w.scroll(-20);
    w.answered();
    ro::protocol::NpcDialog menu{Kind::menu, 7, "", numbered(20)};
    w.apply(menu);
    check(w.scroll_first() == 0 && w.selected() == 1, "a new menu starts at the top");
}
// The teleporter's "名稱（代號）" (menu_labels.hpp): the player reads no code, the options keep it.
void test_map_codes_are_not_drawn() {
    const menu_labels::IsMap is_map = [](const std::string& code) { return code == "dic_fild01" || code == "dic_fild02" || code == "glast_01"; };
    const std::vector<std::string> options{"卡米達山麓（dic_fild01）", "克雷斯特漢姆古城（glast_01）", "卡米達山麓（dic_fild02）",
                                           "上次傳送（普隆德拉）", "離開", ""};
    const auto drawn = menu_labels::as_drawn(options, is_map);
    check(drawn == std::vector<std::string>{"卡米達山麓 1", "克雷斯特漢姆古城", "卡米達山麓 2", "上次傳送（普隆德拉）", "離開", ""},
          "names without codes, numbered when they are the same");
    check(menu_labels::as_drawn(options, {}) == options, "no map table: as sent");
    check(menu_labels::as_drawn({"離開", "離開"}, is_map) == std::vector<std::string>{"離開", "離開"}, "others get no number");
    NpcWindow w;
    w.is_map = is_map;
    w.apply({Kind::say, 7, "要去哪裡呢？", {}});
    w.apply({Kind::menu, 7, "", options});
    check(w.options() == options, "who reads the menu from outside still gets the codes");
}
} // namespace

int main() {
    test_map_codes_are_not_drawn();
    test_short_menu_does_not_scroll();
    test_long_menu_is_capped_and_scrolls();
    test_empty_options_skipped();
    test_next_menu_starts_at_top();
    if (failures) return 1;
    std::puts("npc_menu_scroll_test: ok");
    return 0;
}
