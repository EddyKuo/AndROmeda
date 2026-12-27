// R7 dialog fix (ui/npc_dialog_rules.hpp): what Esc does at each server step,
// and that ZC_CLOSE_DIALOG / ZC_CLEAR_DIALOG do not open an empty window.
#include "ui/npc_dialog_rules.hpp"

#include <iostream>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}

} // namespace

int main() {
    using npc_dialog_rules::Escape;
    using npc_dialog_rules::on_escape;
    using npc_dialog_rules::opens_window;
    using Kind = ro::protocol::NpcDialog::Kind;

    // npc_scriptcont(closing): "next" goes on, so Esc presses next and the window stays
    check(on_escape(NpcWait::next) == Escape::press_next, "Esc at next presses next");
    check(on_escape(NpcWait::number) == Escape::close, "Esc at a number box sends close");
    check(on_escape(NpcWait::text) == Escape::close, "Esc at a text box sends close");
    check(on_escape(NpcWait::close) == Escape::close, "Esc at the close button sends close");
    check(on_escape(NpcWait::menu) == Escape::cancel_menu, "Esc at a menu sends 0xff");
    check(on_escape(NpcWait::none) == Escape::nothing, "Esc with nothing pending does nothing");

    check(!opens_window(Kind::clear), "ZC_CLEAR_DIALOG does not open a window");
    check(!opens_window(Kind::close), "ZC_CLOSE_DIALOG does not open a window");
    for (const auto kind : {Kind::say, Kind::next, Kind::menu, Kind::number, Kind::text})
        check(opens_window(kind), "a dialog step opens the window");

    using npc_dialog_rules::left_over;
    check(left_over(NpcWait::none, false, 1000), "an answered menu without text goes when nothing comes back");
    check(!left_over(NpcWait::none, false, 300), "the answer may be on its way");
    check(!left_over(NpcWait::none, true, 60000), "a page of text stays");
    check(!left_over(NpcWait::menu, false, 60000), "a menu that waits for the player stays");

    if (failures) return 1;
    std::cout << "npc_dialog_rules: ok\n";
    return 0;
}
