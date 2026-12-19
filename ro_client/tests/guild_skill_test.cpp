// Batch 5: active guild skills (GD_BATTLEORDER 10010 .. GD_EMERGENCYCALL
// 10013) are used from the guild window or the hotkey bar with their
// ZC_GUILD_SKILLINFO level; passive ones and unlearned ones are not.
#include "windows/guild_window.hpp"

#include <cstdio>
#include <cstdlib>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
} // namespace

int main() {
    GuildState guild;
    guild.id = 7;
    guild.skills = {{10000, 1, 1, false, "GD_APPROVAL", 0},     // passive
                    {10013, 1, 1, false, "GD_EMERGENCYCALL", 4}, // INF_SELF_SKILL
                    {10010, 0, 1, true, "GD_BATTLEORDER", 4}};   // not learned
    const auto call = guild_skill_use(guild, 10013);
    check(call && call->level == 1 && call->inf == 4, "GD_EMERGENCYCALL usable at its level");
    check(!guild_skill_use(guild, 10000), "a passive guild skill is not used");
    check(!guild_skill_use(guild, 10010), "an unlearned guild skill is not used");
    check(!guild_skill_use(guild, 10012), "a guild skill not in the list");
    if (failures) return EXIT_FAILURE;
    std::puts("guild_skill_test: ok");
    return EXIT_SUCCESS;
}
