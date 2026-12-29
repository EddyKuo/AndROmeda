// twro_text.hpp: twRO Chinese names and dialogue in place of rathena's English.
#include "locale/twro_text.hpp"

#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iterator>

namespace {
int failures = 0;
void check(bool ok, int line) {
    if (!ok) {
        std::fprintf(stderr, "twro_text_test: line %d failed\n", line);
        ++failures;
    }
}
#define require(...) check((__VA_ARGS__), __LINE__)
} // namespace

int main() {
    TwroText t;
    t.add_row("mob\t1002\t波利");
    t.add_row("npc\tprontera\t29\t207\tKafra Employee\t卡普拉 職員");
    t.add_row("say\tWelcome to the\nKafra Corporation.\t歡迎光臨卡普拉公司。");
    t.add_row("say\tHello, {*}!\t{*}，你好！");
    t.add_row("say\tYou have {*} zeny, {*}.\t{*}，你有 {*} 金幣。");
    t.add_row("menu\tSave\t儲存");
    t.add_row("term\tTool Shop\t道具店");
    t.add_row("term\tare\t{empty}");
    t.add_row("say\tThe docks {*} marked.\t碼頭{*}已標記。");
    t.add_row("say\tThe {*} is here.\t{*}在這裡。");
    t.add_row("say	[{*}]\n{*}.	[{*}]\n{*}。"); // no word: ignored
    t.add_row("broken row");

    require(t.monster(1002) && *t.monster(1002) == "波利");
    require(!t.monster(1003));
    // hunter.txt: only the zombies *named* "Job Change Monster" count, among other zombies.
    t.add_row("foe\tJob Change Monster\t轉職用魔物");
    require(*t.monster(1002, "Job Change Monster") == "轉職用魔物" && *t.monster(1002, "Job Change Monster#1") == "轉職用魔物");
    require(*t.monster(1002, "Poring") == "波利" && !t.monster(1003, "Poring"));
    // Companions: only under the name their class came with; one that its owner named stays.
    t.add_row("mate\t1002\tPoring\t波利");
    t.add_row("mate\t6001\tLif\t麗芙");
    require(*t.mate(1002, "Poring") == "波利" && *t.mate(6001, "Lif") == "麗芙");
    require(!t.mate(1002, "Lif") && !t.mate(6001, "Ben") && !t.mate(1002, ""));
    require(t.npc("prontera", 29, 207, "Kafra Employee#prt") && *t.npc("prontera", 29, 207, "Kafra Employee") == "卡普拉 職員");
    require(!t.npc("prontera", 30, 207, "Kafra Employee"));

    // A whole block, then a speaker line and a block.
    require(t.dialogue({"Welcome to the", "Kafra Corporation."}) == std::vector<std::string>{"歡迎光臨卡普拉公司。"});
    require(t.dialogue({"[Kafra Employee]", "Welcome to the", "Kafra Corporation."}) ==
            std::vector<std::string>{"[卡普拉 職員]", "歡迎光臨卡普拉公司。"});
    // Line by line; unknown lines stay.
    require(t.dialogue({"[Kafra Employee]", "Hello, Tester!", "Unknown line"}) ==
            std::vector<std::string>{"[卡普拉 職員]", "Tester，你好！", "Unknown line"});
    // Two wildcards, filled in order.
    require(t.dialogue({"You have 500 zeny, Tester."}) == std::vector<std::string>{"500，你有 Tester 金幣。"});
    require(t.dialogue({"Hello, "}) == std::vector<std::string>{"Hello, "}); // the end literal must match
    require(t.menu_option("Save") == "儲存");
    require(t.menu_option("Cancel") == "Cancel");
    // A {*} filled by a term, bare, in a guide's [link] or in a colour.
    require(t.dialogue({"The [Tool Shop] is here."}) == std::vector<std::string>{"[道具店]在這裡。"});
    require(t.dialogue({"The Tool Shop is here."}) == std::vector<std::string>{"道具店在這裡。"});
    // The line keeps its <NAVI> tags (client_update.cpp): only the name changes.
    require(t.dialogue({"The <NAVI>[Tool Shop]<INFO>alberta,98,154,0,000,0</INFO></NAVI> is here."}) ==
            std::vector<std::string>{"<NAVI>[道具店]<INFO>alberta,98,154,0,000,0</INFO></NAVI>在這裡。"});
    require(t.dialogue({"The ^0000FFTool Shop^000000 is here."}) ==
            std::vector<std::string>{"^0000FF道具店^000000在這裡。"});
    require(t.dialogue({"The Inn is here."}) == std::vector<std::string>{"Inn在這裡。"});
    // {empty}: a filler word the Chinese drops.
    require(t.dialogue({"The docks are marked."}) == std::vector<std::string>{"碼頭已標記。"});
    // A wildcard-only row must not swallow other lines.
    require(t.dialogue({"[Kafra Employee]", "Unknown line."}) ==
            std::vector<std::string>{"[卡普拉 職員]", "Unknown line."});
    require(t.dialogue_rows() == 8);

    // twro-text-all: names by English name alone, talk and server messages.
    TwroText c;
    c.add_row("npc\tprontera\t150\t150\tGuard\t普隆德拉 守衛");
    c.add_row("name\tWounded Swordsman\t受傷的劍士");
    c.add_row("talk\tOh...\t啊……");
    c.add_row("talk\t[Tip] You can leave through the {*} warp gate.\t[提示] 可以從{*}傳送門離開。");
    c.add_row("sys\tJob level raised.\t職業等級提升了。");
    c.add_row("sys\tWarped to {*} {*}.\t已傳送到 {*} {*}。");
    c.add_row("name\tCaptain\t{keep}"); // build_twro_text.py leaves {keep} rows out; a stray one still loads
    // The cell first, then the name alone; twRO's own table by name is not used for map names.
    require(c.npc("prontera", 150, 150, "Guard") && *c.npc("prontera", 150, 150, "Guard") == "普隆德拉 守衛");
    require(!c.npc("izlude", 10, 10, "Guard"));
    require(c.npc("iz_int02", 56, 32, "Wounded Swordsman#intro_npc02_iz_int02") &&
            *c.npc("iz_int02", 56, 32, "Wounded Swordsman#intro_npc02_iz_int02") == "受傷的劍士");
    // npctalk: "Name : text", both halves; a speaker known only by the twRO table also works.
    require(c.chat("Wounded Swordsman : Oh...") == "受傷的劍士 : 啊……");
    require(c.chat("Guard : Oh...") == "普隆德拉 守衛 : 啊……");
    require(c.chat("Somebody : Oh...") == "Somebody : 啊……");
    require(c.chat("Somebody : hello") == "Somebody : hello"); // player chat stays
    // Announcements and server messages, with fields.
    require(c.chat("[Tip] You can leave through the bluish warp gate.") == "[提示] 可以從bluish傳送門離開。");
    require(c.chat("Job level raised.") == "職業等級提升了。");
    require(c.chat("Warped to 150 180.") == "已傳送到 150 180。");
    require(c.chat("Not in the table.") == "Not in the table.");
    require(c.name_rows() == 2 && c.chat_rows() == 4);

    // rathena cuts names at 23 bytes (NAME_LENGTH): the cut name finds the row too.
    c.add_row("name\tAdvanced Potion Merchant\t高級藥水商人");
    require(c.npc("morocc", 1, 1, "Advanced Potion Merchan") && *c.npc("morocc", 1, 1, "Advanced Potion Merchan") == "高級藥水商人");

    // The log of what stayed English: once per line, words only, kept across runs.
    const auto log = std::filesystem::temp_directory_path() / "twro_text_missing_test.tsv";
    std::filesystem::remove(log);
    c.note_missing("chat", "Not in the table.", "prontera"); // off until set: nothing
    require(!std::filesystem::exists(log));
    c.set_missing_log(log);
    c.note_missing("chat", "Not in the table.", "prontera");
    c.note_missing("chat", "Not in the table.", "izlude"); // the same line again
    c.note_missing("say", "Two\nlines", "npc dialogue");
    c.note_missing("chat", "12 + 34", "prontera");         // no word
    c.note_missing("chat", "(^_^)b", "prontera");          // no word
    require(c.missing_noted() == 2);
    TwroText again;
    again.set_missing_log(log);
    require(again.missing_noted() == 2);
    again.note_missing("say", "Two\nlines", "elsewhere");
    {
        std::ifstream in(log, std::ios::binary);
        const std::string all((std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());
        require(all == "chat\tNot in the table.\tprontera\nsay\tTwo lines\tnpc dialogue\n");
    }
    std::filesystem::remove(log);
    // What a script puts together: items, monsters, pieces kept in variables.
    TwroText p;
    p.own_name = "Cardinal";
    p.add_row("npc\tprontera\t1\t1\tCardinal\t樞機主教");
    p.add_row("npc\tprontera\t2\t2\tDietrich\t迪特里希");
    p.add_row("noun\tNovice Fly Wing\t初學者蒼蠅翅膀");
    p.add_row("noun\tPoring\t波利");
    p.add_row("say\tBring me {*}.\t請帶{*}給我。");
    p.add_row("say\tThe smell {*}.\t味道{*}。");
    p.add_row("say\thas changed a little\t有一點變了");
    p.add_row("say\t{*} - Pending^000000\t{*} - 進行中^000000");
    p.add_row("say\tWarehouse Clearance\t清理倉庫");
    p.add_row("menu\t{*} -> {*} z\t{*} -> {*} z"); // no word: ignored, the parts still count
    p.add_row("menu\tEnter the {*}\t進入{*}");
    p.add_row("term\tEndless Tower\t無限之塔");
    p.add_row("sys\tHas met its demise\t已經死亡");
    require(p.dialogue({"Bring me Novice Fly Wing."}) == std::vector<std::string>{"請帶初學者蒼蠅翅膀給我。"});
    require(p.dialogue({"Bring me ^0000FFPoring^000000."}) == std::vector<std::string>{"請帶^0000FF波利^000000給我。"});
    require(p.dialogue({"Bring me <ITEMLINK>Novice Fly Wing<INFO>12323</INFO></ITEMLINK>."}) ==
            std::vector<std::string>{"請帶<ITEMLINK>初學者蒼蠅翅膀<INFO>12323</INFO></ITEMLINK>給我。"});
    require(p.dialogue({"The smell has changed a little."}) == std::vector<std::string>{"味道有一點變了。"});
    require(p.menu_option("15 Novice Fly Wing") == "15 初學者蒼蠅翅膀");
    require(p.menu_option("^999999Warehouse Clearance - Pending^000000") == "^999999清理倉庫 - 進行中^000000");
    require(p.menu_option("Enter the Endless Tower") == "進入無限之塔");
    require(p.dialogue({"Has met its demise"}) == std::vector<std::string>{"已經死亡"});
    // The player's own name stays, another speaker's does not.
    require(p.dialogue({"[Cardinal]", "[Dietrich]"}) == std::vector<std::string>{"[Cardinal]", "[迪特里希]"});
    require(p.dialogue({"Bring me Cardinal."}) == std::vector<std::string>{"請帶Cardinal給我。"});
    p.add_row("say\t{*} proudly presents:\\nA password.\t{*}隆重推出：\\n密碼。");
    require(p.dialogue({"[Dietrich]", "Poring proudly presents:", "A password."}) ==
            std::vector<std::string>{"[迪特里希]", "波利隆重推出：", "密碼。"});
    // The blocks are cut so that the least stays English, not longest first.
    p.add_row("say\t[{*}]\\nThank you.\t[{*}]\\n謝謝。");
    p.add_row("say\tThank you.\\nEnjoy your rest~\t謝謝您，請好好休息～");
    require(p.dialogue({"[Dietrich]", "Thank you.", "Enjoy your rest~"}) ==
            std::vector<std::string>{"[迪特里希]", "謝謝您，請好好休息～"});
    require(p.dialogue({"Bring me 3 Porings."}) == std::vector<std::string>{"請帶3 波利給我。"});
    require(p.dialogue({"Bring me something."}) == std::vector<std::string>{"請帶something給我。"});
    // What the player types where a script waits for an English answer.
    p.add_row("answer\tBruspetti\t布魯");
    p.add_row("answer\tGunther Doubleharmony\t鈞特．雙和弦");
    p.add_row("answer\tthe 1st squad's final mission\t第1分隊最後任務");
    p.add_row("answer\tHopeless bastard!\t沒救的混蛋！");
    p.add_row("answer\tVarmunt\t布魯"); // the first row counts
    p.add_row("answer\tCardinal's Hat\t樞機");
    require(p.answer("布魯") == "Bruspetti");
    require(p.answer(" 布魯。 ") == "Bruspetti");
    require(p.answer("鈞特 雙和弦") == "Gunther Doubleharmony"); // nobody types the middle dot
    require(p.answer("鈞特・雙和弦") == "Gunther Doubleharmony");
    require(p.answer("第１分隊最後任務") == "the 1st squad's final mission");
    require(p.answer("沒救的混蛋!") == "Hopeless bastard!");
    require(p.answer("Bruspetti") == "Bruspetti");
    require(p.answer("bruspetti!") == "bruspetti!"); // English goes out as typed
    require(p.answer("布魯斯") == "布魯斯");
    // Several keywords in one line (quests/seals/megingard_seal.txt).
    p.add_row("answer\tcrusader\t十字軍");
    p.add_row("answer\t3rd_company\t第3中隊");
    require(p.answer("十字軍 第3中隊") == "crusader 3rd_company");
    require(p.answer("十字軍　第３中隊 ") == "crusader 3rd_company");
    require(p.answer("十字軍 第4中隊") == "十字軍 第4中隊"); // not all of them known: as typed
    require(p.answer("，") == "，");
    require(p.answer("").empty());
    p.own_name = "樞機";
    require(p.answer("樞機") == "樞機"); // "type your name to confirm"
    return failures ? EXIT_FAILURE : EXIT_SUCCESS;
}
