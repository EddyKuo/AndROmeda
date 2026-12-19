#include <ro/mp3_table.hpp>

#include <iostream>
#include <stdexcept>
#include <string>

namespace {

void check(bool condition, int line) {
    if (!condition) throw std::runtime_error("mp3nametable regression at line " + std::to_string(line));
}
#define require(...) check((__VA_ARGS__), __LINE__)

void parses_table() {
    // Shaped like twRO data/mp3nametable.txt: CRLF, a header comment, a
    // commented-out entry, a later line overriding an earlier one, a value
    // without "bgm" and an empty value.
    const std::string text =
        "//-header 11:16 2013-04-23\r\n"
        "//mapname.rsw#bgm\\\\number#\r\n"
        "\r\n"
        "prontera.rsw#bgm\\\\08.mp3#\r\n"
        "//alberta.rsw#bgm\\\\54.mp3#\r\n"
        "prt_fild08.rsw#bgm\\\\12.mp3#\r\n"
        "  geffen.rsw # bgm\\\\13.mp3 #\r\n"
        "prontera.rsw#BGM\\\\39.MP3#\r\n"
        "odd.rsw#custom.mp3#\r\n"
        "empty.rsw##\r\n"
        "nomp3.rsw#bgm\\\\none#\r\n"
        "//";
    const auto table = ro::parse_mp3_name_table(text);
    require(table.size() == 6);
    require(!table.contains("alberta.rsw"));
    require(!table.contains("//alberta.rsw"));
    require(table.at("prt_fild08.rsw") == "bgm\\\\12.mp3");
    require(table.at("geffen.rsw") == "bgm\\\\13.mp3");
    require(table.at("prontera.rsw") == "BGM\\\\39.MP3");

    require(ro::map_bgm_file(table, "prontera") == "39.MP3");
    require(ro::map_bgm_file(table, "prt_fild08") == "12.mp3");
    require(ro::map_bgm_file(table, "geffen") == "13.mp3");
    require(ro::map_bgm_file(table, "odd") == "custom.mp3");
    require(ro::map_bgm_file(table, "empty") == "01.mp3");
    require(ro::map_bgm_file(table, "alberta") == "01.mp3");
    require(ro::map_bgm_file(table, "nomp3").empty());
}

void trailing_piece_is_dropped() {
    // A last pair without its closing '#' is lost: TableLoader.js only hands
    // a pair over when the next one starts.
    const auto table = ro::parse_mp3_name_table(std::string("a.rsw#bgm\\\\02.mp3#b.rsw#bgm\\\\03.mp3"));
    require(table.size() == 1);
    require(table.at("a.rsw") == "bgm\\\\02.mp3");
}

void file_names() {
    require(ro::bgm_file_name("bgm\\\\08.mp3") == "08.mp3");
    require(ro::bgm_file_name("bgm/170.mp3") == "170.mp3");
    require(ro::bgm_file_name("bgm\\\\a-b_1.mp3") == "b_1.mp3");
    require(ro::bgm_file_name("08.mp3") == "08.mp3");
}

} // namespace

int main() {
    try {
        parses_table();
        trailing_piece_is_dropped();
        file_names();
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
    std::cout << "mp3nametable tests passed\n";
    return 0;
}
