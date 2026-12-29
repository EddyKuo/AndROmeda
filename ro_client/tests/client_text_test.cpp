// What the client says in Chinese although a table or ro_core has it in English:
// message_texts.inc, network_text.cpp, fallback_names.hpp.
#include "locale/fallback_names.hpp"
#include "locale/job_titles.hpp"
#include "locale/map_titles.hpp"
#include "locale/message_texts.hpp"
#include "locale/network_text.hpp"
#include "locale/server_words.hpp"
#include "locale/twro_text.hpp"

#include "ro/net.hpp"

#include <cstdlib>
#include <iostream>
#include <regex>
#include <set>
#include <string>
#include <vector>

namespace {

int failures = 0;
void check(bool ok, const std::string& what) {
    if (ok) return;
    std::cerr << "FAIL: " << what << '\n';
    ++failures;
}

bool chinese(std::string_view text) {
    for (const char c : text) {
        if (static_cast<unsigned char>(c) >= 0xe0) return true;
    }
    return false;
}

// "%s", "%3d", "{0}" and "%%" in the order they stand.
std::vector<std::string> fields(const std::string& text) {
    static const std::regex field(R"(%[0-9.]*l*[a-z]|%%|\{[0-9]\})");
    return {std::sregex_token_iterator(text.begin(), text.end(), field), {}};
}

void messages() {
    std::set<std::string_view> seen;
    static const std::regex word("[A-Za-z]");
    for (const auto& [was, text] : message_texts::rows()) {
        const std::string name(was);
        check(seen.insert(was).second, "twice: " + name);
        check(chinese(text), "no Chinese: " + name);
        check(std::regex_search(name, word), "nothing to translate: " + name);
        check(fields(name) == fields(std::string(text)), "other fields: " + name);
        check(message_texts::in_chinese(name) == text, "found: " + name);
    }
    check(seen.size() > 300, "the whole list");
    check(message_texts::in_chinese("Navigation\r\n") == "導航", "the line end of the table does not matter");
    check(message_texts::in_chinese("與伺服器連結失敗") == "與伺服器連結失敗", "a row twRO translated stays its own");
    check(message_texts::in_chinese("HP") == "HP", "and so does one that players read as it is");
    check(message_texts::in_chinese("").empty() && message_texts::in_chinese("\r\n") == "\r\n", "empty rows");
}

void network() {
    const auto is = [](const char* english, const char* expected) {
        const auto got = network_text::in_chinese(english);
        check(got == expected, std::string(english) + " -> " + got);
    };
    is("disconnected: map: server closed the connection", "伺服器關閉了連線");
    is("map: cannot connect to 127.0.0.1:5121 (timed out)", "連不上伺服器（等太久沒有回應）");
    is("map: cannot connect to 127.0.0.1:5121 (refused)", "連不上伺服器（對方拒絕連線）");
    is("char: no character named PINKY", "帳號裡找不到這個角色");
    is("login refused, error 1 (0 no such account, 1 wrong password)", "密碼不正確");
    is("login refused, error 11 (0 no such account, 1 wrong password)", "伺服器拒絕登入");
    is("伺服器已關閉", "伺服器已關閉");
    is("something nobody has written yet", "連線發生錯誤");
    is("", "");
    // Whatever the server answers, ro_core has a text for it, and none reaches the player in English.
    for (int code = 0; code < 256; ++code) {
        const auto english = "map: " + ro::net::ban_text(std::uint8_t(code));
        const auto text = network_text::in_chinese(english);
        check(chinese(text) && text != "連線發生錯誤", english);
    }
    check(network_text::in_chinese("char: " + ro::net::ban_text(2)) == "這個帳號已經有人登入", "somebody else logged in");
}

void names() {
    for (const auto& name : {fallback_names::item(501), fallback_names::skill(10), fallback_names::job(4400),
                             fallback_names::message(927)}) {
        check(chinese(name), name);
    }
    check(fallback_names::item(501) == "物品 501", "the number is there to look it up");
}

void jobs() {
    // Every job that a character can have (rathena mmo.hpp e_job), with the children's.
    const auto one = [](int from, int to) {
        for (int id = from; id <= to; ++id) {
            const auto* name = job_titles::chinese(std::uint16_t(id));
            check(name && chinese(name), "job " + std::to_string(id));
        }
    };
    one(0, 21), one(23, 25), one(4001, 4049), one(4054, 4087), one(4096, 4112), one(4190, 4191), one(4211, 4212);
    one(4215, 4215), one(4218, 4218), one(4220, 4220), one(4222, 4229), one(4238, 4244), one(4252, 4264), one(4302, 4308);
    check(std::string(job_titles::chinese(4024)) == "劍士（小孩）", "a child swordman");
    check(std::string(job_titles::chinese(4102)) == "皇家禁衛隊（小孩）", "a child royal guard");
    check(!job_titles::chinese(4400), "no name for a job that is not there");
}

void words_of_the_server() {
    TwroText table;
    table.add_row("mob\t1002\t波利");
    table.add_row("menu\tSealed Catacomb\t封印的地下墓穴");
    const server_words::MapTitle map_title = [](const std::string& map) { return map == "pay_d03_i" ? "月夜貓的惡夢" : map; };
    const auto target = [&](std::uint32_t mob, const char* sent) { return server_words::hunting_target(&table, mob, sent, map_title); };
    check(target(1002, "Poring") == "波利", "a target by its monster");
    check(target(1003, "Nobody") == "Nobody", "a monster the table does not know keeps its name");
    check(target(1002, "波利") == "波利", "a server that has the name in Chinese");
    // What the servers send for a target that is no single monster: the Poring's id, and words or nothing.
    check(target(1002, "pay_d03_i") == "月夜貓的惡夢" && target(1002, "Demihuman, Medium") == "人類系、中型", "no Poring is meant");
    check(target(1002, "Moonlight Dungeon") == "Moonlight Dungeon", "a map by a name of its own");
    check(target(1002, "").empty(), "a map the server does not name");
    check(server_words::any_monster(&table, 1002, "") && server_words::any_monster(nullptr, 1002, "Brute") && server_words::any_monster(nullptr, 0, "") &&
              !server_words::any_monster(nullptr, 1002, "Poring") && !server_words::any_monster(nullptr, 1003, ""),
          "whose id says nothing");
    check(target(0, "pay_d03_i") == "月夜貓的惡夢", "any monster of a map");
    check(target(0, "Demihuman, Medium") == "人類系、中型", "a race and a size");
    check(target(0, "Brute, Small, Neutral E") == "動物系、小型、無屬性", "the last word cut at 23 bytes");
    check(target(0, "動物系、小型") == "動物系、小型", "twice is the same");
    check(target(0, "").empty(), "none");
    check(server_words::name(&table, "Sealed Catacomb") == "封印的地下墓穴", "an instance");
    check(server_words::name(nullptr, "Sealed Catacomb") == "Sealed Catacomb", "no table");
    check(server_words::guild_position("GuildMaster") == "公會會長" && server_words::guild_position("Newbie") == "新進成員" &&
              server_words::guild_position("Position 7") == "職位 7" && server_words::guild_position("Position of trust") == "Position of trust",
          "the positions a guild starts with");
    const std::vector<std::string> rows{"", "商品已送達", "第%d天打卡獎勵已發送"};
    check(server_words::message_tags("<MSG>1</MSG>", rows) == "商品已送達", "a letter of the server");
    check(server_words::message_tags("<MSG>2,7</MSG>", rows) == "第7天打卡獎勵已發送", "with a number");
    check(server_words::letter("Achievement Reward Mail", rows) == "成就獎勵" &&
              server_words::letter("[Honorable Winner] Achievement Reward.", rows) == "這是完成成就的獎勵。" &&
              server_words::letter("(no message)", rows) == "（沒有內容）" &&
              server_words::letter("[me] hello", rows) == "[me] hello",
          "the letter of an achievement");
    check(server_words::of_the_server("GM", "hi") && server_words::of_the_server("x", "<MSG>1</MSG>") &&
              !server_words::of_the_server("Somebody", "Achievement"),
          "whose letter it is");
    for (const char* other : {"<MSG>9</MSG>", "<MSG>x</MSG>", "<MSG>1", "hello"}) {
        check(server_words::message_tags(other, rows) == other, std::string("stays: ") + other);
    }
}

void maps() {
    map_titles::clear();
    // ui_partials.tsv first, then world_info.tsv.
    check(map_titles::add_row("map\tprontera.rsw\t1\tvillage\t普隆德拉\t首都\t首都普隆德拉\r"), "a map of mapInfo.lub");
    check(!map_titles::add_row("map\tprontera\t普隆德拉市\t0\t312\t392"), "a map keeps the name it has");
    check(map_titles::add_row("map\tpay_fild05\t斐揚森林\t0\t400\t400"), "a map of the navigation");
    check(!map_titles::add_row("map\tnew_zone09\tnew_zone09\t0\t1\t1"), "a code is not a name");
    check(!map_titles::add_row("npc\tprontera\t1\t2"), "another row");
    check(map_titles::of("prontera.gat") == "首都普隆德拉" && map_titles::of("PRONTERA") == "首都普隆德拉", "any way to write it");
    check(map_titles::of("pay_fild05.gat") == "斐揚森林", "the second table");
    check(map_titles::of("new_zone03") == "新手修練場" && map_titles::of("new_event") == "活動地圖", "a map by its family");
    check(map_titles::of("ch1_geffen.gat") == map_titles::unknown() && map_titles::of("").empty(), "a map nobody named");
    check(map_titles::of_warp("Random") == "隨機移動" && map_titles::of_warp("prontera.gat") == "首都普隆德拉", "a warp list");
    std::set<std::string_view> starts;
    for (const auto& family : map_titles::families()) {
        check(chinese(family.title), std::string("Chinese: ") + std::string(family.start));
        for (const auto before : starts) check(!family.start.starts_with(before), std::string("never reached: ") + std::string(family.start));
        starts.insert(family.start);
    }
    // The end of a long title: a letter is never cut in two.
    const auto room = [](std::size_t bytes) { return [bytes](const std::string& s) { return s.size() <= bytes; }; };
    check(map_titles::end_of("地下監獄2樓", room(100)) == "地下監獄2樓", "all of it fits");
    check(map_titles::end_of("古城地下監獄2樓", room(13)) == "…監獄2樓", "the end fits");
    check(map_titles::end_of("古城", room(0)) == "…", "nothing fits");
    // On the minimap this was "…米德加茲王國  首都普隆德拉".
    check(map_titles::end_of("盧恩 米德加茲王國  首都普隆德拉", room(24)) == "首都普隆德拉", "a capital without its country");
    check(map_titles::end_of("阿盧納貝茲 教國首都 拉赫", room(18)) == "首都 拉赫", "a capital without its country");
    check(map_titles::end_of("盧恩 米德加茲王國  首都普隆德拉", room(9)) == "…德拉", "not even the capital fits");
}

} // namespace

int main() {
    maps();
    messages();
    network();
    names();
    jobs();
    words_of_the_server();
    if (failures) return EXIT_FAILURE;
    std::cout << "client text: all checks passed\n";
}
