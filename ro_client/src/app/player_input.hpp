// app: whether something the player did by hand this frame takes the character over from a plugin (261 §2,
// 263 §3). Pure logic.
//
// ClientApp collects the packet IDs sent while the player's own events are handled (Online::sent_ids); what
// Online sends by itself, what the server pushed, the repeats of a held walk button and a plugin's own
// orders go out at other times and never get here. Changes that send nothing (picking a skill's target,
// typing an amount, the GPS button) are compared before and after with Hands.
#pragma once

#include "game_api/host_api.hpp"

#include <cstdint>
#include <optional>
#include <string>
#include <vector>

namespace client::player_input {

// Nothing: looking, talking and settings leave the character to the plugin. A packet not known here counts.
[[nodiscard]] std::optional<game_api::Input> act_of(std::uint16_t packet_id);

struct Hands {
    bool walk_held = false;      // the walk button is down (mouse_walk::HoldWalk)
    unsigned gps = 0;            // Gps::version: started, paused, or stopped by the player's own walk
    int aiming = 0;              // the skill waiting for a target click, 0 none
    unsigned amount_prompts = 0; // AmountPrompt::serial
    std::string amount;          // typed so far
    std::uint32_t dialog_npc = 0;
    int dialog_choice = 0;
    std::string dialog_input;
    int shop_mode = 0;
    std::int64_t shop_total = 0;
    bool dragging = false; // an item or skill
};

[[nodiscard]] std::optional<game_api::Input> act_between(const Hands& before, const Hands& after,
                                                         const std::vector<std::uint16_t>& packets);

// Whether an open chat line is the player's hand on the keyboard: only for a minute after the last key. The line may
// have been left open for hours; what is in it stays.
[[nodiscard]] bool typing_now(bool chat_open, double last_key_ms, double now_ms);
inline constexpr double typing_ms = 60000;

} // namespace client::player_input
