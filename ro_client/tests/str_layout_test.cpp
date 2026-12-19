// skill-targets: str_layout.hpp, where an STR's art sits on its point.
#include "render/str_layout.hpp"

#include <cstdlib>
#include <iostream>

int main() {
    using str_layout::layout;
    int failures = 0;
    const auto check = [&](bool ok, const char* what) {
        if (!ok) {
            std::cerr << "FAILED: " << what << '\n';
            ++failures;
        }
    };
    // A skill's EZ2 row on a monster: the art's centre (320, 240) on the
    // point (StrEffect.js layout, no ownerEntity for spamSTR effects).
    check(layout(false, true, true).pivot_y == 240 && !layout(false, true, true).half_cell_lower, "EZ2 on a unit");
    check(layout(false, false, true).pivot_y == 240, "EZ2 on a cell");
    // A hat STR keeps (320, 320) (EntityAttachments.js ownerEntity).
    check(layout(true, true, true).pivot_y == 320 && !layout(true, true, true).half_cell_lower, "hat");
    // Classic rows: (320, 320); half a cell lower only on a cell.
    check(layout(false, true, false).pivot_y == 320 && !layout(false, true, false).half_cell_lower, "classic on a unit");
    check(layout(false, false, false).half_cell_lower, "classic on a cell");
    if (failures) return EXIT_FAILURE;
    std::cout << "str_layout_test: ok\n";
    return EXIT_SUCCESS;
}
