// Sight / Ruwach option effects (ro_client/src/effects/option_effects.hpp).
#include "effects/option_effects.hpp"

#include <cstdlib>
#include <iostream>

int main() {
    using namespace option_effects;
    int failures = 0;
    const auto check = [&](bool ok, const char* what) {
        if (!ok) {
            std::cerr << "FAIL: " << what << '\n';
            ++failures;
        }
    };
    const auto ruwach = started(0, 0x2000);
    check(ruwach.size() == 1 && ruwach[0].effect == 33, "Ruwach on: EF_RUWACH 33");
    const auto sight = started(0x20, 0x21);
    check(sight.size() == 1 && sight[0].effect == 22, "Sight on (other bits kept): EF_SIGHT 22");
    check(started(0x2000, 0x2000).empty(), "already on: nothing new");
    check(started(0x2001, 0).empty(), "turned off: nothing new");
    check(started(0, 0x2001).size() == 2, "both at once");
    check(owns_token(token(0x2000)) && bit_of(token(0x2000)) == 0x2000, "token round trip");
    check(!owns_token(0x7fff0001) && !owns_token(46), "other statuses are not tokens");
    if (failures) return EXIT_FAILURE;
    std::cout << "option effects ok\n";
    return EXIT_SUCCESS;
}
