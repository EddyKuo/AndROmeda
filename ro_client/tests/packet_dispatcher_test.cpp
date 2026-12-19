// PacketDispatcher (refactor stage B): lookup, dispatch and duplicate IDs.
#include "net/packet_dispatcher.hpp"

#include <cstdlib>
#include <iostream>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        std::cerr << "FAIL " << what << '\n';
        ++failures;
    }
}

} // namespace

int main() {
    using Table = client::PacketDispatcher<int&, int>;
    Table table;
    check(table.add(0x0080, [](int& sum, int value) { sum += value; }, "zc_notify_vanish", "a.cpp"), "first add");
    check(table.add(0x0229, [](int& sum, int value) { sum -= value; }, "0x0229", "b.cpp"), "second add");
    // The same ID again: refused, the first handler stays, the clash is listed.
    check(!table.add(0x0080, [](int& sum, int) { sum = -1000; }, "zc_notify_vanish", "c.cpp"), "duplicate refused");
    check(table.conflicts().size() == 1, "one conflict");
    check(table.conflicts().size() == 1 &&
              table.conflicts()[0] ==
                  "0x0080 zc_notify_vanish (c.cpp) is already handled by zc_notify_vanish (a.cpp)",
          "conflict text");
    check(table.entries().size() == 2, "two entries");
    int sum = 0;
    check(table.dispatch(0x0080, sum, 5) && sum == 5, "dispatch first handler");
    check(table.dispatch(0x0229, sum, 2) && sum == 3, "dispatch second id");
    check(!table.dispatch(0x1234, sum, 9) && sum == 3, "unknown id not handled");
    check(table.find(0x0229) && table.find(0x0229)->where == "b.cpp", "find");
    check(Table::hex(0x0a) == "0x000a", "hex");
    if (failures) return EXIT_FAILURE;
    std::cout << "packet_dispatcher_test: ok\n";
    return EXIT_SUCCESS;
}
