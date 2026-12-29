#pragma once

// Words the server sends outside the chat and the dialogue: a quest's hunting
// target, the name of an instance, a clan, the default guild positions, and the
// "<MSG>2949</MSG>" of a letter. rathena has them in English; the windows show
// them through here. docs/3-features/34-text/344-client-text.md §5.

#include <cstdint>
#include <functional>
#include <span>
#include <string>

class TwroText;

namespace server_words {

using MapTitle = std::function<std::string(const std::string&)>;

// A name of the server's database, by the table (twro_text.tsv); as sent when it has none.
[[nodiscard]] std::string name(const TwroText* table, const std::string& sent);

// Is this target no single monster? The server then sends the Poring's id, for 0 would show as "Novice" (rathena
// clif_quest_add), and in place of its name the words of clif_quest_string, or none.
[[nodiscard]] bool any_monster(const TwroText* table, std::uint32_t mob_id, const std::string& sent);

// A quest's target: the monster by its id, or clif_quest_string's "map, race, size, element" (23 bytes at most, so the
// last word can be cut short). The map is what the quest's MapName says, a code or a name; most quests have none.
// `sent` is the server's own text, never one that has been through here: "波利" would be read as a map's name.
[[nodiscard]] std::string hunting_target(const TwroText* table, std::uint32_t mob_id, const std::string& sent,
                                         const MapTitle& map_title);

// "GuildMaster", "Newbie" and "Position 7", which a new guild starts with; a position that has been
// given a name of its own stays.
[[nodiscard]] std::string guild_position(const std::string& sent);

// "<MSG>2949</MSG>" and "<MSG>3456,7</MSG>": rows of msgstringtable that the server leaves to the client.
[[nodiscard]] std::string message_tags(std::string text, std::span<const std::string> rows);

// The title or body of a letter: its message tags, and the letter that brings the item of an achievement
// ("Achievement Reward Mail", "[Honorable Winner] Achievement Reward."; the name in it is rathena's, not the shown one).
[[nodiscard]] std::string letter(const std::string& text, std::span<const std::string> rows);
[[nodiscard]] bool of_the_server(const std::string& sender, const std::string& title);

} // namespace server_words
