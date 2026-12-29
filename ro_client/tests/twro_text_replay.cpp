// What the NPC window would show for recorded dialogue, to count what stays
// English (docs/3-features/34-text/342-twro-text-all.md).
//
//   ro_twro_text_replay [--all] TABLE OUT RECORDED...
//
// RECORDED: lines of <said lines joined by \n> TAB <menu a:b:c>, written by
// the NPC crawler of ro_server (RO_CRAWL_TEXT, ro_server/tools/RoServer.Diff/
// Crawl.Talk.cs) or by tools/twro_text/twro_text_sweep.py. OUT: kind TAB English TAB shown, for every line and option
// that still has an English word, with --all for every one. Not a ctest: it
// needs a recording.
#include "locale/twro_text.hpp"

#include <cctype>
#include <chrono>
#include <cstdio>
#include <fstream>
#include <set>
#include <string>
#include <string_view>

namespace {
// Three letters in a row outside <tags> and ^RRGGBB, as TwroText::note_missing counts a word.
bool english(const std::string& text) {
    int run = 0;
    for (std::size_t i = 0; i < text.size(); ++i) {
        const auto c = static_cast<unsigned char>(text[i]);
        if (c == '^' && i + 6 < text.size() && std::isxdigit(static_cast<unsigned char>(text[i + 1]))) {
            i += 6;
            run = 0;
            continue;
        }
        if (text.compare(i, 6, "<INFO>") == 0) {
            const auto end = text.find("</INFO>", i);
            if (end == std::string::npos) return false;
            i = end + 6;
            run = 0;
            continue;
        }
        if (c == '<') {
            const auto end = text.find('>', i);
            if (end != std::string::npos) {
                i = end;
                run = 0;
                continue;
            }
        }
        run = std::isalpha(c) ? run + 1 : 0;
        if (run >= 3) return true;
    }
    return false;
}

std::vector<std::string> lines_of(std::string_view cell) {
    std::vector<std::string> out{""};
    for (std::size_t i = 0; i < cell.size(); ++i) {
        if (cell[i] == '\\' && i + 1 < cell.size() && cell[i + 1] == 'n') {
            out.emplace_back();
            ++i;
        } else {
            out.back() += cell[i];
        }
    }
    return out;
}
} // namespace

int main(int argc, char** argv) {
    const bool all = argc > 1 && std::string_view(argv[1]) == "--all";
    if (all) --argc, ++argv;
    if (argc < 4) {
        std::fprintf(stderr, "usage: ro_twro_text_replay [--all] TABLE OUT RECORDED...\n");
        return 2;
    }
    TwroText table;
    if (!table.load(argv[1])) {
        std::fprintf(stderr, "cannot read %s\n", argv[1]);
        return 2;
    }
    std::ofstream out(argv[2], std::ios::binary);
    std::set<std::string> seen;
    std::size_t pages = 0, shown = 0, left = 0, options = 0, options_left = 0;
    const auto start = std::chrono::steady_clock::now();
    for (int a = 3; a < argc; ++a) {
        std::ifstream in(argv[a], std::ios::binary);
        for (std::string row; std::getline(in, row);) {
            if (!seen.insert(row).second) continue;
            const auto tab = row.find('\t');
            if (tab == std::string::npos) continue;
            ++pages;
            const auto said = row.substr(0, tab);
            if (!said.empty()) {
                for (const auto& line : table.dialogue(lines_of(said))) {
                    ++shown;
                    const bool still = english(line);
                    left += still;
                    if (still || all) {
                        out << "say\t" << said << '\t' << line << '\n';
                    }
                }
            }
            std::string option;
            for (const char c : row.substr(tab + 1) + ":") {
                if (c != ':') {
                    option += c;
                    continue;
                }
                if (!option.empty()) {
                    ++options;
                    const auto chinese = table.menu_option(option);
                    const bool still = english(chinese);
                    options_left += still;
                    if (still || all) {
                        out << "menu\t" << option << '\t' << chinese << '\n';
                    }
                }
                option.clear();
            }
        }
    }
    const auto ms = std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now() - start).count();
    std::printf("%zu pages: %zu of %zu lines and %zu of %zu menu options still have English (%lld ms)\n", pages, left, shown,
                options_left, options, static_cast<long long>(ms));
    return 0;
}
