// What the NPC dialog does with Esc and with packets that come while it is
// closed: pure rules, without the window's drawing, so ctest can check them
// (ro_npc_dialog_rules_test). NpcWindow (npc_dialog.hpp) and
// ClientApp::npc_cancel use them.
#pragma once

#include "ro/protocol.hpp"

// The server step the dialog waits on; NpcWindow::Wait is this enum.
enum class NpcWait { none, next, close, menu, number, text };

namespace npc_dialog_rules {

enum class Escape {
    press_next,  // as the next button: CZ_REQ_NEXT_SCRIPT, the window stays
    close,       // CZ_CLOSE_DIALOG, the window closes
    cancel_menu, // CZ_CHOOSE_MENU 0xff, the window closes
    nothing,     // no server step pending: keep the window, send nothing
};

// Esc on the dialog. rathena npc_scriptcont(closing = true) (npc.cpp:2331-2352)
// runs the script on after a close at "next" (STOP -> RUN), so Esc there is
// the next button: the player sees the following page instead of a window
// that vanishes while the script still talks. At an input box the close ends
// the script (RERUNLINE -> END); a menu is cancelled with 0xff
// (clif_parse_NpcSelectMenu). With nothing pending (an answer sent, the
// reply not here yet) Esc waits for the server.
[[nodiscard]] constexpr Escape on_escape(NpcWait wait) {
    switch (wait) {
    case NpcWait::next: return Escape::press_next;
    case NpcWait::close:
    case NpcWait::number:
    case NpcWait::text: return Escape::close;
    case NpcWait::menu: return Escape::cancel_menu;
    case NpcWait::none: break;
    }
    return Escape::nothing;
}

// A dialog packet for a window that is not open: ZC_CLOSE_DIALOG (the server
// ending a dialog, pc_close_npc) and ZC_CLEAR_DIALOG (the script's `clear`,
// clif_scriptclear) have nothing to show and must not open an empty window;
// every other kind starts one.
[[nodiscard]] constexpr bool opens_window(ro::protocol::NpcDialog::Kind kind) {
    using Kind = ro::protocol::NpcDialog::Kind;
    return kind != Kind::close && kind != Kind::clear;
}

// A menu without a line of text, answered, and nothing came back: the script is over (`callshop` and `end`, or `npctalk`
// and `end`; lasagna_npcs.txt:1299-1312), and rathena sends no packet for that. The window would stay empty, without a
// button, and Esc does nothing there. A script that only pauses opens it again with its next line.
inline constexpr double left_over_ms = 1000;
[[nodiscard]] constexpr bool left_over(NpcWait wait, bool has_text, double quiet_ms) {
    return wait == NpcWait::none && !has_text && quiet_ms >= left_over_ms;
}

} // namespace npc_dialog_rules
