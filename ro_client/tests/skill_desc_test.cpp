// Skill descriptions for unlearned skills and hotkey bar skills
// (docs/3-features/32-skills/326-skill-description.md): the skill window's unlisted
// rows and what a click on them picks, and the hotkey bar's tooltip text.
#include "ui/hotkey_bar.hpp"
#include "windows/skill_window.hpp"

#include <iostream>
#include <stdexcept>

namespace {

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

// skill_window.cpp: list rows 28 px from title_h + 4, tree grid 40 x 46
// from x 10, y title_h + 4 + 22 + 4.
constexpr float row_h = 28, list_top = 24 + 4, grid_x = 10, grid_top = 24 + 4 + 22 + 4, cell_w = 40, cell_h = 46;

SkillWindow make_window(const ro::SkillInfo& magnum) {
    SkillWindow window;
    window.place = {true, 100, 50};
    // The server lists Bash (learned) and Provoke (level 0, learnable).
    SkillWindow::Entry bash;
    bash.skill = {5, ro::protocol::inf_attack, 3, 8, 1, "SM_BASH", true};
    SkillWindow::Entry provoke;
    provoke.skill = {6, ro::protocol::inf_attack, 0, 0, 9, "SM_PROVOKE", true};
    window.set_entries({provoke, bash});
    // The Swordman page also has Magnum Break (needs Bash 5: not listed yet),
    // and the "other" page holds a listed quest skill only.
    SkillWindow::TreePage page{"Swordman", {}};
    page.slots = {{1, 5}, {2, 6}, {8, 7}};
    page.infos = {{7, &magnum}};
    SkillWindow::TreePage other{"其他", {}};
    other.extra = true;
    other.slots = {{0, 5}};
    window.set_tree({page, other});
    return window;
}

void test_unlisted_rows() {
    ro::SkillInfo magnum;
    magnum.id = 7;
    magnum.name = "怒爆";
    magnum.max_level = 10;
    magnum.description = {"怒爆", "^777777MAX Lv : 10^000000"};
    auto window = make_window(magnum);
    const auto& rows = window.rows();
    require(rows.size() == 3, "listed rows, then one unlisted row");
    require(rows[0].skill.id == 5 && rows[1].skill.id == 6 && !rows[0].unlisted && !rows[1].unlisted,
            "listed skills first, by ID");
    require(rows[2].skill.id == 7 && rows[2].unlisted && rows[2].info == &magnum, "Magnum Break unlisted, with its data");
    require(!window.entry(7), "entry(): only skills the server listed");
    require(window.shown(7) && window.shown(7)->info == &magnum, "shown(): the unlisted skill too");
    require(SkillWindow::name_of(*window.shown(7)) == "怒爆", "unlisted row named from the client data");
    // List view: a click on the third row picks Magnum Break as a row (right
    // click: its description), never its "+".
    const float x = window.place.x + 150, y3 = window.place.y + list_top + 2 * row_h + row_h / 2;
    auto picked = window.pick(x, y3);
    require(picked.part == SkillWindow::Pick::Part::row && picked.skill == 7, "list: unlisted row picked");
    const float plus_x = window.place.x + 300 - 8 - 10 - 18 + 9;
    picked = window.pick(plus_x, window.place.y + list_top + 2 * row_h + 5 + 9);
    require(picked.part == SkillWindow::Pick::Part::row, "list: no '+' on an unlisted row");
    require(window.row_centre(7, false).has_value(), "list: the unlisted row has a centre");
    // A new skill list (Magnum Break learnable now) takes it out of the unlisted rows.
    SkillWindow::Entry bash;
    bash.skill = {5, ro::protocol::inf_attack, 5, 8, 1, "SM_BASH", true};
    SkillWindow::Entry magnum_row;
    magnum_row.skill = {7, ro::protocol::inf_self, 0, 0, 0, "SM_MAGNUM", true};
    window.set_entries({bash, magnum_row});
    require(window.rows().size() == 3 && window.rows()[2].skill.id == 6 && window.rows()[2].unlisted,
            "listed Magnum Break; Provoke (no longer sent) unlisted");
    require(window.entry(7) && !window.entry(7)->unlisted, "Magnum Break listed now");
}

void test_tree_pick() {
    ro::SkillInfo magnum;
    magnum.id = 7;
    magnum.name = "怒爆";
    auto window = make_window(magnum);
    window.toggle_view();
    require(window.tree_view() && window.shown_tab() == 0, "tree view on the Swordman page");
    // Slot 8: row 1, column 1.
    const auto picked =
        window.pick(window.place.x + grid_x + cell_w + cell_w / 2, window.place.y + grid_top + cell_h + 16);
    require(picked.part == SkillWindow::Pick::Part::row && picked.skill == 7, "tree: unlisted skill picked");
    // An empty cell is the frame.
    require(window.pick(window.place.x + grid_x + cell_w / 2, window.place.y + grid_top + 16).part ==
                SkillWindow::Pick::Part::frame,
            "tree: empty cell");
}

void test_hotkey_tooltip() {
    HotkeyBar bar;
    std::array<HotkeyBar::Slot, HotkeyBar::total> shown{};
    shown[0] = {nullptr, "10", false, "F1", -1, "治癒術"};
    shown[1] = {nullptr, "3", false, "", -1, "紅色藥水"};
    shown[2].key = "F3";
    bar.set_slots(shown);
    require(bar.tooltip(0) == "[ F1 ] 治癒術", "skill: [ key ] name");
    require(bar.tooltip(1) == "紅色藥水", "no key: the name only");
    require(bar.tooltip(2).empty(), "empty slot: nothing");
    require(bar.tooltip(-1).empty() && bar.tooltip(HotkeyBar::total).empty(), "outside the bar: nothing");
    shown[0].name = "聖光術";
    bar.set_slots(shown);
    require(bar.tooltip(0) == "[ F1 ] 聖光術", "a new name is taken");
}

} // namespace

int main() {
    try {
        test_unlisted_rows();
        test_tree_pick();
        test_hotkey_tooltip();
    } catch (const std::exception& e) {
        std::cerr << "FAIL: " << e.what() << '\n';
        return 1;
    }
    std::cout << "skill_desc_test: ok\n";
    return 0;
}
