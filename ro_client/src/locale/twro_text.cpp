#include "locale/twro_text.hpp"

#include <cctype>
#include <fstream>

namespace {

std::vector<std::string> split(std::string_view s, char sep) {
    std::vector<std::string> out;
    std::size_t at = 0;
    while (true) {
        const auto end = s.find(sep, at);
        out.emplace_back(s.substr(at, end == std::string_view::npos ? std::string_view::npos : end - at));
        if (end == std::string_view::npos) return out;
        at = end + 1;
    }
}

// The table writes a line break inside a cell as the two characters \n.
std::string unescape(std::string_view s) {
    std::string out;
    for (std::size_t i = 0; i < s.size(); ++i) {
        if (s[i] == '\\' && i + 1 < s.size() && s[i + 1] == 'n') {
            out += '\n';
            ++i;
        } else {
            out += s[i];
        }
    }
    return out;
}

// A letter outside the {*} wildcards and ^RRGGBB colour codes.
bool has_word(std::string_view english) {
    for (std::size_t i = 0; i < english.size(); ++i) {
        if (english.compare(i, 3, "{*}") == 0) {
            i += 2;
        } else if (english[i] == '^' && i + 6 < english.size()) {
            i += 6;
        } else if (std::isalpha(static_cast<unsigned char>(english[i]))) {
            return true;
        }
    }
    return false;
}

std::string join(const std::vector<std::string>& lines) {
    std::string out;
    for (std::size_t i = 0; i < lines.size(); ++i) out += (i ? "\n" : "") + lines[i];
    return out;
}

std::string visible(std::string_view name) { return std::string(name.substr(0, name.find('#'))); }

constexpr std::string_view wildcard = "{*}";
// rathena NAME_LENGTH (23 + 1, src/common/mmo.hpp): the bytes of a name the server sends.
constexpr std::size_t sent_name_length = 23;

// Chinese without spaces and punctuation, full-width digits as plain ones;
// empty when there is no Chinese (or other non-ASCII letter) in it.
std::string answer_key(std::string_view text) {
    std::string out;
    bool chinese = false;
    for (std::size_t i = 0; i < text.size();) {
        const auto c = static_cast<unsigned char>(text[i]);
        const std::size_t length = c < 0x80 ? 1 : c < 0xe0 ? 2 : c < 0xf0 ? 3 : 4;
        const auto letter = text.substr(i, length);
        i += length;
        if (length == 1) {
            if (std::isalnum(c)) out += char(std::tolower(c));
            continue;
        }
        if (letter.size() == 3 && letter[0] == '\xef' && letter[1] == '\xbc' && letter[2] >= '\x90' && letter[2] <= '\x99') {
            out += char('0' + (letter[2] - '\x90')); // U+FF10..U+FF19
            continue;
        }
        static constexpr std::string_view skipped = "　、。〈〉《》「」『』！（），．－：；？～・·…—";
        if (skipped.find(letter) != std::string_view::npos) continue;
        out += letter;
        chinese = true;
    }
    return chinese ? out : std::string{};
}

} // namespace

std::vector<std::string> twro_split_lines(std::string_view text) { return split(text, '\n'); }

bool TwroText::load(const std::filesystem::path& file) {
    std::ifstream in(file, std::ios::binary);
    if (!in) return false;
    std::string line;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        add_row(line);
    }
    return true;
}

void TwroText::add_row(std::string_view line) {
    const auto cells = split(line, '\t');
    if (cells.empty()) return;
    const auto& kind = cells[0];
    if (kind == "mob" && cells.size() == 3) {
        monsters_[std::uint32_t(std::stoul(cells[1]))] = cells[2];
    } else if (kind == "npc" && cells.size() == 6) {
        // rathena sends at most NAME_LENGTH - 1 = 23 bytes of a name
        // (mmo.hpp): "Advanced Potion Merchant" arrives as "...Merchan".
        // Longer names are also kept under what the client receives.
        for (const auto& name : {cells[4], cells[4].substr(0, sent_name_length)}) {
            npcs_[{cells[1], std::stoi(cells[2]), std::stoi(cells[3]), name}] = cells[5];
            npc_by_name_.try_emplace(name, cells[5]);
        }
    } else if (kind == "name" && cells.size() == 3) {
        names_[cells[1]] = cells[2];
        if (cells[1].size() > sent_name_length) names_.try_emplace(cells[1].substr(0, sent_name_length), cells[2]);
    } else if (kind == "foe" && cells.size() == 3) {
        foes_[cells[1].substr(0, sent_name_length)] = cells[2];
    } else if (kind == "mate" && cells.size() == 4) {
        mates_[{std::uint32_t(std::stoul(cells[1])), cells[2].substr(0, sent_name_length)}] = cells[3];
    } else if (kind == "noun" && cells.size() == 3) {
        nouns_.try_emplace(cells[1], cells[2]);
    } else if (kind == "term" && cells.size() == 3) {
        // {empty}: an English filler word ("is", "the", a plural "s") that
        // the Chinese sentence does without.
        terms_[cells[1]] = cells[2] == "{empty}" ? std::string{} : cells[2];
    } else if (kind == "answer" && cells.size() == 3) {
        if (auto key = answer_key(cells[2]); !key.empty()) answers_.try_emplace(std::move(key), cells[1]);
    } else if ((kind == "say" || kind == "menu" || kind == "talk" || kind == "sys") && cells.size() == 3) {
        auto english = unescape(cells[1]);
        auto chinese = unescape(cells[2]);
        const Kind which = kind == "menu" ? Kind::menu : kind == "talk" ? Kind::talk : kind == "sys" ? Kind::sys : Kind::say;
        if (english.find(wildcard) != std::string::npos) {
            // A row with no word besides its {*} ("[{*}]\n{*}.", "{*}...")
            // would swallow any line of that shape: skip it.
            if (!has_word(english)) return;
            Pattern p{{}, std::move(chinese), which};
            if (which == Kind::talk || which == Kind::sys) ++chat_patterns_;
            std::size_t at = 0;
            while (true) {
                const auto hit = english.find(wildcard, at);
                p.parts.push_back(english.substr(at, hit == std::string::npos ? std::string::npos : hit - at));
                if (hit == std::string::npos) break;
                at = hit + wildcard.size();
            }
            patterns_.push_back(std::move(p));
        } else {
            auto& exact = which == Kind::menu   ? menus_
                          : which == Kind::talk ? talks_
                          : which == Kind::sys  ? syss_
                                                : says_;
            exact[std::move(english)] = std::move(chinese);
        }
    }
}

std::string TwroText::answer(const std::string& typed) const {
    if (typed == own_name) return typed;
    if (const auto it = answers_.find(answer_key(typed)); it != answers_.end()) return it->second;
    // Several keywords in one line, for a script that looks for each of them.
    std::string words = typed, english;
    for (std::size_t at; (at = words.find("　")) != std::string::npos;) words.replace(at, std::string_view("　").size(), " ");
    for (const auto& word : split(words, ' ')) {
        if (word.empty()) continue;
        const auto it = answers_.find(answer_key(word));
        if (it == answers_.end()) return typed;
        english += (english.empty() ? "" : " ") + it->second;
    }
    return english.empty() ? typed : english;
}

const std::string* TwroText::monster(std::uint32_t class_id) const {
    const auto it = monsters_.find(class_id);
    return it == monsters_.end() ? nullptr : &it->second;
}

const std::string* TwroText::monster(std::uint32_t class_id, std::string_view name) const {
    const auto it = foes_.find(std::string(visible(name)));
    return it == foes_.end() ? monster(class_id) : &it->second;
}

const std::string* TwroText::mate(std::uint32_t class_id, std::string_view name) const {
    const auto it = mates_.find({class_id, std::string(name)});
    return it == mates_.end() ? nullptr : &it->second;
}

const std::string* TwroText::npc(const std::string& map, int x, int y, std::string_view name) const {
    const auto it = npcs_.find({map, x, y, visible(name)});
    if (it != npcs_.end()) return &it->second;
    // Not at twRO's cell (moved, or on a copied map such as iz_int01): the
    // name alone, from the hand-made "name" rows only. twRO's table by name
    // could give a generic name ("Guard") some other NPC's Chinese.
    const auto named = names_.find(visible(name));
    return named == names_.end() ? nullptr : &named->second;
}

const std::string* TwroText::npc_name(std::string_view name) const {
    const auto shown = visible(name);
    if (const auto it = names_.find(shown); it != names_.end()) return &it->second;
    if (const auto it = npc_by_name_.find(shown); it != npc_by_name_.end()) return &it->second;
    return nullptr;
}

std::optional<std::string> TwroText::match(const std::string& english, Kind kind, int depth) const {
    const auto& exact = kind == Kind::menu   ? menus_
                        : kind == Kind::talk ? talks_
                        : kind == Kind::sys  ? syss_
                                             : says_;
    if (const auto it = exact.find(english); it != exact.end()) return it->second;
    for (const auto& p : patterns_) {
        if (p.kind != kind || english.size() < p.parts.front().size() ||
            english.compare(0, p.parts.front().size(), p.parts.front()) != 0) {
            continue;
        }
        // Greedy-free match: each later literal at its first place after the
        // last; the final literal must end the text.
        std::vector<std::string> captured;
        std::size_t at = p.parts.front().size();
        bool ok = true;
        for (std::size_t i = 1; i < p.parts.size() && ok; ++i) {
            const auto& part = p.parts[i];
            std::size_t hit;
            if (i + 1 == p.parts.size()) {
                hit = english.size() >= part.size() + at ? english.size() - part.size() : std::string::npos;
                if (hit != std::string::npos && english.compare(hit, part.size(), part) != 0) hit = std::string::npos;
            } else {
                hit = part.empty() ? std::string::npos : english.find(part, at);
            }
            if (hit == std::string::npos || hit < at) {
                ok = false;
                break;
            }
            captured.push_back(english.substr(at, hit - at));
            // A variable fills part of one line: "{*} proudly presents..."
            // must not take the speaker's line above it.
            if (captured.back().find('\n') != std::string::npos) {
                ok = false;
                break;
            }
            at = hit + part.size();
        }
        if (!ok || (p.parts.size() == 1 && english.size() != p.parts.front().size())) continue;
        std::string out;
        std::size_t used = 0, from = 0;
        while (true) {
            const auto hit = p.chinese.find(wildcard, from);
            out += p.chinese.substr(from, hit == std::string::npos ? std::string::npos : hit - from);
            if (hit == std::string::npos) break;
            if (used < captured.size()) out += fill(captured[used++], kind == Kind::say || kind == Kind::menu, depth + 1);
            from = hit + wildcard.size();
        }
        return out;
    }
    return std::nullopt;
}

std::string TwroText::fill(const std::string& captured, bool dialogue, int depth) const {
    if (captured.empty() || captured == own_name || depth > 4) return captured;
    if (const auto it = terms_.find(captured); it != terms_.end()) return it->second;
    const auto inner = [&](std::size_t front, std::size_t back) {
        const auto text = captured.substr(front, captured.size() - front - back);
        const auto chinese = fill(text, dialogue, depth + 1);
        return chinese == text ? captured : captured.substr(0, front) + chinese + captured.substr(captured.size() - back);
    };
    if (captured.size() > 2 && captured.front() == '[' && captured.back() == ']') {
        const auto name = captured.substr(1, captured.size() - 2);
        if (name == own_name) return captured;
        if (dialogue && !terms_.contains(name)) {
            if (const auto* npc = npc_name(name)) return "[" + *npc + "]"; // a speaker, before an item of that name
        }
        return inner(1, 1);
    }
    // <NAVI>[name]<INFO>map,x,y,0,000,0</INFO></NAVI> (F_Navi with navigation,
    // rathena npc/re/guides/navigation.txt:37) and the item links of
    // mesitemlink: the name translated, the link kept for the NPC window
    // (npc_markup.hpp) and the Navigation window.
    if (captured.front() == '<') {
        const auto open = captured.find('>'), info = captured.find("<INFO>");
        if (open != std::string::npos && info != std::string::npos && info > open) {
            return inner(open + 1, captured.size() - info);
        }
    }
    // ^RRGGBB name ^000000 (F_Navi without navigation, a coloured item name).
    if (captured.size() > 7 && captured.front() == '^' &&
        captured.find_first_not_of("0123456789abcdefABCDEF", 1) >= 7) {
        return inner(7, captured.size() > 14 && captured.ends_with("^000000") ? 7 : 0);
    }
    // What scripts keep in a variable and say later (tools/twro_text/twro_text_parts.py).
    if (dialogue) {
        for (const auto* rows : {&says_, &menus_, &talks_}) {
            if (const auto it = rows->find(captured); it != rows->end()) return it->second;
        }
    }
    if (const auto it = nouns_.find(captured); it != nouns_.end()) return it->second;
    // "Porings" (F_GetPlural, rathena npc/other/Global_Functions.txt).
    for (const std::string_view plural : {"s", "es"}) {
        if (captured.size() < 4 || !captured.ends_with(plural)) continue;
        if (const auto it = nouns_.find(captured.substr(0, captured.size() - plural.size())); it != nouns_.end()) return it->second;
    }
    // "15 Novice Fly Wing": the count stays.
    if (const auto at = captured.find_first_not_of("0123456789,"); at != 0 && at != std::string::npos &&
        captured[at] == ' ' && at + 1 < captured.size()) {
        return inner(at + 1, 0);
    }
    // ".@menu$ = .@name$ + \" \"": the space has no place in the Chinese.
    if (captured.front() == ' ' || captured.back() == ' ') {
        const auto from = captured.find_first_not_of(' ');
        if (from == std::string::npos) return captured;
        const auto text = captured.substr(from, captured.find_last_not_of(' ') - from + 1);
        const auto chinese = fill(text, dialogue, depth + 1);
        return chinese == text ? captured : chinese;
    }
    if (dialogue) {
        if (const auto* name = npc_name(captured)) return *name;
        if (auto hit = match(captured, Kind::say, depth)) return *hit;
        if (auto hit = match(captured, Kind::menu, depth)) return *hit;
    }
    return captured;
}

std::optional<std::string> TwroText::line(const std::string& english) const {
    if (auto hit = match(english, Kind::say)) return hit;
    // "[Kafra Employee]": the speaker, through the NPC names; an item, a
    // menu's words or a piece of a sentence that is the whole line.
    if (auto chinese = fill(english, true, 0); chinese != english) return chinese;
    // The server's own lines in a dialogue window (an MVP's tombstone).
    return match(english, Kind::sys);
}

std::vector<std::string> TwroText::dialogue(const std::vector<std::string>& lines) const {
    // Blocks from the scripts (tools/twro_text/extract_npc_text.py) that follow
    // each other without a page break. best[i]: how to take the lines from i
    // on with the fewest left untranslated, then in the fewest blocks; the
    // longest block wins a tie. A lone line also goes through the NPC names
    // ("[Name]"); untranslated lines stay.
    struct Step {
        std::size_t left = 0, blocks = 0, end = 0;
        std::optional<std::string> chinese;
    };
    std::vector<Step> best(lines.size() + 1);
    for (std::size_t at = lines.size(); at-- > 0;) {
        bool found = false;
        for (std::size_t end = lines.size(); end > at; --end) {
            const auto& rest = best[end];
            if (found && rest.left > best[at].left) continue;
            std::optional<std::string> hit;
            if (end > at + 1) {
                hit = match(join({lines.begin() + std::ptrdiff_t(at), lines.begin() + std::ptrdiff_t(end)}), Kind::say);
                if (!hit) continue;
            } else {
                hit = line(lines[at]);
            }
            Step step{rest.left + (hit ? 0 : 1), rest.blocks + 1, end, std::move(hit)};
            if (!found || step.left < best[at].left || (step.left == best[at].left && step.blocks < best[at].blocks)) {
                best[at] = std::move(step);
            }
            found = true;
        }
    }
    std::vector<std::string> out;
    for (std::size_t at = 0; at < lines.size(); at = best[at].end) {
        if (!best[at].chinese) {
            out.push_back(lines[at]);
            continue;
        }
        for (auto& piece : twro_split_lines(*best[at].chinese)) out.push_back(std::move(piece));
    }
    return out;
}

std::string TwroText::menu_option(const std::string& option) const {
    if (auto hit = match(option, Kind::menu)) return *hit;
    if (auto hit = match(option, Kind::say)) return *hit;
    return fill(option, true, 0);
}

std::string TwroText::chat_text(const std::string& text) const {
    if (auto hit = match(text, Kind::talk)) return *hit;
    if (auto hit = match(text, Kind::sys)) return *hit;
    if (auto hit = match(text, Kind::say)) return *hit; // a mes line said aloud
    return text;
}

void TwroText::set_missing_log(const std::filesystem::path& file) {
    missing_file_ = file;
    missing_.clear();
    std::ifstream in(file, std::ios::binary);
    for (std::string row; std::getline(in, row);) {
        if (!row.empty() && row.back() == '\r') row.pop_back();
        const auto second = row.find('\t', row.find('\t') + 1);
        missing_.insert(row.substr(0, second));
    }
}

void TwroText::note_missing(std::string_view kind, const std::string& english, std::string_view where) const {
    if (missing_file_.empty()) return;
    // Only text with a word in it (three letters in a row): not numbers,
    // player names of two letters, or emoticons.
    int run = 0;
    bool word = false;
    for (const unsigned char c : english) {
        run = std::isalpha(c) ? run + 1 : 0;
        if (run >= 3) word = true;
    }
    if (!word) return;
    std::string flat = english;
    for (auto& c : flat) {
        if (c == '\t' || c == '\n' || c == '\r') c = ' ';
    }
    const std::string key = std::string(kind) + '\t' + flat;
    if (!missing_.insert(key).second) return;
    std::error_code error;
    std::filesystem::create_directories(missing_file_.parent_path(), error);
    std::ofstream out(missing_file_, std::ios::binary | std::ios::app);
    out << key << '\t' << where << '\n';
}

std::string TwroText::chat(const std::string& text) const {
    // rathena clif_disp_overhead / npctalk: "<name> : <text>" (the name
    // without its #suffix); unittalk the same with the unit's name.
    if (const auto colon = text.find(" : "); colon != std::string::npos && colon > 0) {
        const std::string name = text.substr(0, colon), said = text.substr(colon + 3);
        const auto translated = chat_text(said);
        const auto* shown = npc_name(name);
        if (translated != said || shown) return (shown ? *shown : name) + " : " + translated;
    }
    return chat_text(text);
}
