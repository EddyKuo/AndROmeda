// The windows that grow with a list, and the amount box: nothing of them stands off the screen, what does not fit
// scrolls, and the box takes as much as it says.
#include "windows/amount_prompt.hpp"
#include "windows/friend_window.hpp"
#include "windows/guild_window.hpp"

#include <iostream>
#include <string>

namespace {
int failures = 0;
void check(bool ok, const std::string& what) {
    if (!ok) ++failures, std::cerr << "FAIL: " << what << '\n';
}

GuildState guild_of(int members, int skills) {
    GuildState guild;
    guild.id = 7, guild.name = "測試公會", guild.skill_points = 3;
    for (int i = 1; i <= members; ++i) {
        const auto id = std::uint32_t(i);
        guild.members[id] = {id, id, "成員" + std::to_string(100 + i), 7, 99, true, 0};
    }
    for (int i = 0; i < skills; ++i) guild.skills.push_back({std::uint16_t(10000 + i), 0, 5, true, "技能", 0});
    return guild;
}
} // namespace

int main() {
    {
        AmountPrompt box;
        box.open(3, 20, "交易 紅色藥水", -40, 252); // beside a bag at the left edge
        box.keep_inside(1280, 800);
        check(box.x == 0 && box.y == 252, "the amount box is on the screen");
        box.open(3, 20, "交易 紅色藥水", 1200, 790);
        box.keep_inside(1280, 800);
        check(box.x == 1040 && box.y < 720, "also at the right and at the bottom");

        box.open(0, 5000000, "放上 Zeny", 0, 0);
        check(box.value() == 5000000, "all the Zeny it says");
        box.type("30000000");
        check(box.value() == 3000000, "no more figures than the most has");
        box.open(0, 1000000000, "單價", 0, 0, 9, 1);
        box.type("250000000");
        check(box.value() == 250000000, "a price above a million");
        box.open(0, 30, "數量", 0, 0);
        box.type("99");
        check(box.value() == 30, "never above the most");
        box.backspace(), box.backspace();
        check(box.value() == 1, "never less than one");
    }
    {
        GuildWindow window;
        window.place = {true, 500, 330};
        const auto small = guild_of(2, 7), big = guild_of(40, 11);
        check(!window.scroll_bar(small).active(), "a small guild does not scroll");
        check(window.height(small) == 368, "and its window is as high as its list");
        check(window.height(big) < 600, "a big one stays on the screen");
        window.place.keep_inside(window.width(), window.height(big), 1280, 800);
        check(window.place.y + float(window.height(big)) <= 800, "all of it");
        check(!window.skill_plus_centre(10000, big), "its skills come after the members");
        window.scroll(-100, big);
        check(window.scroll_bar(big).first == 40 + 1 + 11 - GuildWindow::most_rows, "scrolled to the end");
        for (const std::uint16_t id : {10000, 10010}) {
            const auto at = window.skill_plus_centre(id, big);
            check(at && window.skill_plus_at((*at)[0], (*at)[1], big) == id, "the + of the skill that stands there");
            check(at && window.skill_row_at(window.place.x + 20, (*at)[1], big) == id, "and its row");
        }
        window.scroll(1, big);
        const auto at = window.skill_plus_centre(10000, big);
        check(at && window.skill_plus_at((*at)[0], (*at)[1], big) == 10000, "one row up");
        check(window.scroll_bar(small).first == 0, "a guild that became small begins at its first row");
    }
    {
        FriendWindow window;
        FriendsState state;
        check(window.height(state) > 0 && !window.scroll_bar(state).active(), "no friends yet");
        for (std::uint32_t i = 1; i <= 40; ++i) state.friends[i] = {i, i, "好友" + std::to_string(i), true};
        check(window.height(state) < 500 && window.scroll_bar(state).active(), "40 friends scroll");
        window.scroll(-3, state);
        check(window.scroll_bar(state).first == 3, "by the wheel");
    }
    if (const auto font = TextRenderer::find_system_font()) { // what is drawn
        const TextRenderer text(*font);
        check(ui::fitted(text, "公會會長", 13, 200) == "公會會長", "it fits");
        const auto cut = ui::fitted(text, "名字很長的角色 [名字也很長的職位]", 13, 100);
        check(cut.ends_with("…") && text.measure(cut, 13) <= 100, "the end is cut: " + cut);
        GuildWindow window;
        const auto big = guild_of(40, 11);
        check(int(window.image(text, big).image.height) == window.height(big), "the picture is as high as the window says");
    }
    if (failures) return 1;
    std::cout << "list_windows_test: ok\n";
    return 0;
}
