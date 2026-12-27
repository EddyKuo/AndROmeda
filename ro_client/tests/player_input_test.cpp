// Which of the player's own clicks and keys take the character over from a plugin (app/player_input.hpp).
#include "app/player_input.hpp"

#include <iostream>

using client::game_api::Input;
using namespace client::player_input;

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (ok) return;
    std::cerr << "FAIL: " << what << '\n';
    ++failures;
}
} // namespace

int main() {
    const Hands rest;
    check(!act_between(rest, rest, {}), "nothing happened");
    check(act_between(rest, rest, {0x035f}) == Input::move, "a click to walk");
    check(act_between(rest, rest, {0x0118, 0x035f}) == Input::move, "a walk that drops the old target is a walk");
    check(act_between(rest, rest, {0x0118}) == Input::attack, "to stop attacking is an act of its own");
    check(act_between(rest, rest, {0x0437}) == Input::attack, "a click on a monster");
    check(act_between(rest, rest, {0x0438}) == Input::skill, "a skill key");
    check(act_between(rest, rest, {0x0439}) == Input::item, "an item key");
    check(act_between(rest, rest, {0x0090}) == Input::dialog, "a click on an NPC");
    check(act_between(rest, rest, {0x00e4}) == Input::other, "a trade request");
    check(act_between(rest, rest, {0x7777}) == Input::other, "a packet nobody listed takes over");
    check(!act_between(rest, rest, {0x00f3, 0x0360, 0x0368, 0x0ac0, 0x0b21}), "talk, clock, names, mail list, hotkeys do not");
    check(act_between(rest, rest, {0x0360, 0x0439}) == Input::item, "one that counts among those that do not");

    const auto with = [](auto change) {
        Hands h;
        change(h);
        return h;
    };
    check(act_between(rest, with([](Hands& h) { h.walk_held = true; }), {}) == Input::move,
          "the walk button pressed on a cell nobody can walk to");
    check(!act_between(with([](Hands& h) { h.walk_held = true; }), with([](Hands& h) { h.walk_held = true; }), {}),
          "held on: the act was the press");
    check(!act_between(with([](Hands& h) { h.walk_held = true; }), rest, {}), "letting go is no act");
    check(act_between(rest, with([](Hands& h) { h.gps = 1; }), {}) == Input::move, "the GPS button");
    check(act_between(rest, with([](Hands& h) { h.aiming = 14; }), {}) == Input::skill, "a skill waits for its target");
    check(!act_between(with([](Hands& h) { h.aiming = 14; }), rest, {}), "putting it away is no act");
    check(act_between(rest, with([](Hands& h) { h.dialog_choice = 2; }), {}) == Input::dialog, "a menu line marked");
    check(act_between(rest, with([](Hands& h) { h.dialog_input = "5"; }), {}) == Input::dialog, "a number typed");
    check(act_between(rest, with([](Hands& h) { h.shop_total = 50; }), {}) == Input::dialog, "something put in the shop's cart");
    check(act_between(rest, with([](Hands& h) { h.amount_prompts = 1; }), {}) == Input::item, "an amount asked for");
    check(act_between(rest, with([](Hands& h) { h.dragging = true; }), {}) == Input::item, "an item picked up with the mouse");
    check(!typing_now(false, 1000, 1000), "no chat line open");
    check(typing_now(true, 1000, 1000) && typing_now(true, 1000, 60999), "typing, and for a minute after");
    check(!typing_now(true, 1000, 61000), "left open: nobody at the keyboard");
    if (failures) return 1;
    std::cout << "player input: all checks passed\n";
}
