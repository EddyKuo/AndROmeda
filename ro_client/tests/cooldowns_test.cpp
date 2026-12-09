// The cooldown fan's bookkeeping (ro_client/src/skills/cooldowns.hpp).
#include "skills/cooldowns.hpp"

#include <cmath>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iostream>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}
bool near(std::optional<float> got, float want) { return got && std::abs(*got - want) < 1e-4f; }
} // namespace

int main() {
    using client::Cooldowns;
    {
        // ZC_SKILL_POSTDELAY: one skill; 0 ms lifts it.
        Cooldowns c;
        c.skill(8, 10000, 1000);
        check(near(c.skill_share(8, 1000), 0), "skill starts at 0");
        check(near(c.skill_share(8, 6000), 0.5f), "skill half way");
        check(!c.skill_share(8, 11000), "skill over at its end");
        check(!c.skill_share(9, 6000), "other skill not cooling");
        c.skill(8, 0, 2000);
        check(!c.skill_share(8, 3000), "0 ms lifts it");
    }
    {
        // EFST_POSTDELAY: every skill; a shorter one does not replace it;
        // the later end of skill and global shows.
        Cooldowns c;
        c.global(1000, 0);
        check(near(c.skill_share(5, 500), 0.5f), "global covers any skill");
        c.global(200, 500);
        check(near(c.skill_share(5, 600), 0.6f), "a sooner global changes nothing");
        c.skill(5, 4000, 0);
        check(near(c.skill_share(5, 500), 0.125f), "the longer skill cooldown shows");
        check(!c.skill_share(6, 1000), "global ended");
    }
    {
        // Items: no Status -> per item; a Status -> every item sharing it,
        // and the status packet's time replaces the item_db one.
        Cooldowns c;
        c.set_item_delay(501, 0, "");
        c.set_item_delay(12016, 2000, "");
        c.set_item_delay(12208, 5000, "Reuse_Limit_F");
        c.set_item_delay(12209, 5000, "Reuse_Limit_F");
        c.item_used(501, 0);
        check(!c.item_share(501, 10), "no delay, no fan");
        c.item_used(12016, 0);
        check(near(c.item_share(12016, 1000), 0.5f), "plain item delay");
        check(!c.item_share(12016, 2000), "plain item over");
        c.item_used(12208, 0);
        check(near(c.item_share(12209, 2500), 0.5f), "status shared by both items");
        check(c.item_status(12208, 10000, 1000), "status packet with the item in val1");
        check(near(c.item_share(12209, 6000), 0.5f), "server time replaces item_db");
        check(!c.item_status(12016, 10000, 0), "plain item is no status item");
        check(!c.item_status(7, 10000, 0), "unknown val1");
    }
    {
        // The redraw key changes when a fan moves a step and stays put between.
        Cooldowns c;
        const auto idle = c.key(0);
        c.skill(1, double(Cooldowns::steps) * 100, 0);
        const auto a = c.key(10), b = c.key(90), d = c.key(110);
        check(a != idle, "key changes when a cooldown starts");
        check(a == b, "same step, same key");
        check(a != d, "next step, new key");
        check(c.key(1e9) == idle, "all over: idle key");
    }
    {
        const auto path = std::filesystem::temp_directory_path() / "ro_cooldowns_test.tsv";
        {
            std::ofstream out(path);
            out << "# item\tms\tstatus\n12016\t2000\t\n12208\t5000\tReuse_Limit_F\r\nbad\tline\n";
        }
        Cooldowns c;
        check(c.load_item_delays(path) == 2, "two lines loaded");
        const auto* d = c.item_delay(12208);
        check(d && d->ms == 5000 && d->status == "Reuse_Limit_F", "status read, CR dropped");
        check(c.item_delay(12016) && c.item_delay(12016)->status.empty(), "empty status");
        std::filesystem::remove(path);
    }
    if (failures) return EXIT_FAILURE;
    std::cout << "cooldowns ok\n";
    return EXIT_SUCCESS;
}
