#pragma once

#include <cstdint>
#include <filesystem>
#include <map>
#include <optional>
#include <set>
#include <string>
#include <string_view>
#include <tuple>
#include <vector>

// twRO Chinese text for what rathena sends in English: monster and NPC names
// and NPC dialogue. The table is twro_text.tsv beside appearance_db.json
// (tools/twro_text/build_twro_text.py): monster names by class and NPC names by map,
// cell and English name come from twRO's navigation tables
// (navi_mob_tw.lub, navi_npc_tw.lub); dialogue from the hand-made
// translations in tools/twro_text/tables/. What the table lacks stays English.
//
// twro-text-all (docs/3-features/34-text/342-twro-text-all.md) adds:
//  - "name": an NPC name by its English name alone, for the NPCs whose cell
//    differs from twRO's (or that stand on a copied map, iz_int01...).
//  - "talk": what scripts say outside the dialogue window (npctalk,
//    unittalk, mapannounce, announce, dispbottom, message, showscript,
//    waitingroom titles), matched like "say".
//  - "sys": the map-server's own messages (conf/msg_conf/map_msg.conf), the
//    printf fields as {*}.
class TwroText {
public:
    bool load(const std::filesystem::path& file);
    // Rows: "mob", "npc", "name", "say", "menu", "term", "noun", "talk", "sys" or "answer"
    // (see build_twro_text.py).
    void add_row(std::string_view line);
    // The player's character: a name like "Cardinal" is not an NPC or an item.
    std::string own_name;

    [[nodiscard]] const std::string* monster(std::uint32_t class_id) const;
    // The same, but a name a script gave one monster ("Job Change Monster", `foe` rows) comes before its class.
    [[nodiscard]] const std::string* monster(std::uint32_t class_id, std::string_view name) const;
    // A pet, homunculus, mercenary or elemental that still has the name its class came with ("Poring", "Lif"; `mate` rows).
    [[nodiscard]] const std::string* mate(std::uint32_t class_id, std::string_view name) const;
    // `name` as the server sends it (anything after '#' is ignored).
    [[nodiscard]] const std::string* npc(const std::string& map, int x, int y, std::string_view name) const;
    // One dialogue page or part (the lines said since the last next, close
    // or menu): a whole-block translation, else line by line ("[Name]"
    // speaker lines through the NPC names). Untranslated lines stay.
    [[nodiscard]] std::vector<std::string> dialogue(const std::vector<std::string>& lines) const;
    [[nodiscard]] std::string menu_option(const std::string& option) const;
    // What to send for `typed` in an NPC's text box: scripts compare it with
    // an English text ("Bruspetti") that the page shows in Chinese ("布魯"),
    // so an `answer` row turns the Chinese back. Spaces and punctuation do not
    // count; anything else, English too, goes out as typed.
    [[nodiscard]] std::string answer(const std::string& typed) const;
    // A chat or announcement line as the server sends it: "Name : text"
    // (npctalk, a unit's talk) gets both halves translated; any other line
    // (an announcement, dispbottom, a server message) as a whole. What
    // matches nothing comes back unchanged.
    [[nodiscard]] std::string chat(const std::string& text) const;
    // An NPC name by its English name alone ("name" rows, then twRO's own
    // NPC table); nullptr when neither has it.
    [[nodiscard]] const std::string* npc_name(std::string_view name) const;
    [[nodiscard]] std::size_t monsters() const { return monsters_.size(); }
    [[nodiscard]] std::size_t npcs() const { return npcs_.size(); }
    [[nodiscard]] std::size_t dialogue_rows() const {
        return says_.size() + menus_.size() + terms_.size() + patterns_.size();
    }
    [[nodiscard]] std::size_t name_rows() const { return names_.size(); }

    // What the table could not translate, for the next round
    // (docs/3-features/34-text/342-twro-text-all.md): each line
    // with an English word is appended once to `file` as
    // kind<TAB>English<TAB>where (lines already in the file are not added
    // again). Off until set; the callers decide what counts (not player chat).
    void set_missing_log(const std::filesystem::path& file);
    void note_missing(std::string_view kind, const std::string& english, std::string_view where) const;
    [[nodiscard]] std::size_t missing_noted() const { return missing_.size(); }
    [[nodiscard]] std::size_t chat_rows() const { return talks_.size() + syss_.size() + chat_patterns_; }

private:
    // English with {*} wildcards: each {*} in the Chinese takes the matched
    // text in order (player names, numbers, item names...).
    enum class Kind { say, menu, talk, sys };
    struct Pattern {
        std::vector<std::string> parts; // literal pieces between the {*}
        std::string chinese;
        Kind kind = Kind::say;
    };
    [[nodiscard]] std::optional<std::string> match(const std::string& english, Kind kind, int depth = 0) const;
    [[nodiscard]] std::string chat_text(const std::string& text) const;
    [[nodiscard]] std::optional<std::string> line(const std::string& english) const;
    // What filled a {*}: a term, an item or monster name, in a `dialogue` also
    // an NPC name or any row; looked for inside "[...]", a <NAVI> or item
    // link, a ^RRGGBB...^000000 colour and after a count too; else as is.
    [[nodiscard]] std::string fill(const std::string& captured, bool dialogue, int depth) const;

    std::map<std::uint32_t, std::string> monsters_;
    std::map<std::tuple<std::string, int, int, std::string>, std::string> npcs_;
    std::map<std::pair<std::uint32_t, std::string>, std::string> mates_;
    std::map<std::string, std::string> npc_by_name_; // first Chinese name per English name
    std::map<std::string, std::string> says_, menus_, terms_, talks_, syss_, names_, nouns_, foes_;
    std::map<std::string, std::string> answers_; // Chinese without punctuation -> English
    std::vector<Pattern> patterns_;
    std::size_t chat_patterns_ = 0;
    std::filesystem::path missing_file_;
    mutable std::set<std::string> missing_; // kind + TAB + English
};

// Splits on '\n' (the table's line separator inside a cell).
[[nodiscard]] std::vector<std::string> twro_split_lines(std::string_view text);
