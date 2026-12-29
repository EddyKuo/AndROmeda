// coverage_extras: chat commands of roBrowserLegacy src/Controls/ProcessCommand.js
// and the packets they send at PACKETVER 20260219 (rathena clif_packetdb.hpp).
#include "windows/coverage_extras.hpp"
#include "effects/rank_names.hpp"
#include "locale/map_titles.hpp"

#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
} // namespace

int main() {
    using coverage::ChatCommand;
    using K = ChatCommand::Kind;
    check(coverage::parse_chat_command("/who").kind == K::who, "/who");
    check(coverage::parse_chat_command("/w").kind == K::who, "/w alone is /who");
    check(coverage::parse_chat_command("/w Bob hi").kind == K::none, "/w NAME TEXT stays a whisper");
    check(coverage::parse_chat_command("/ex").kind == K::ex_list, "/ex lists");
    const auto ex = coverage::parse_chat_command("/ex Some Body ");
    check(ex.kind == K::ex && ex.text == "Some Body", "/ex NAME");
    check(coverage::parse_chat_command("/in").kind == K::in_usage, "/in alone prints usage");
    check(coverage::parse_chat_command("/exall").kind == K::exall, "/exall");
    const auto rank = coverage::parse_chat_command("/alchemist");
    check(rank.kind == K::ranking && rank.value == 1, "/alchemist is ranking type 1");
    const auto mm = coverage::parse_chat_command("/mm prontera 150 180");
    check(mm.kind == K::mapmove && mm.text == "prontera" && mm.value == 150 && mm.value2 == 180, "/mm MAP X Y");
    check(coverage::parse_chat_command("/mm prontera 150").kind == K::none, "/mm needs x and y");
    const auto check_cmd = coverage::parse_chat_command("/check \"Tester4\"");
    check(check_cmd.kind == K::check && check_cmd.text == "Tester4", "/check strips quotes");
    const auto nb = coverage::parse_chat_command("/nb hello");
    check(nb.kind == K::broadcast && !nb.with_name && nb.text == "hello", "/nb has no name");
    check(coverage::parse_chat_command("/kill abc").kind == K::none, "/kill needs a number");
    check(coverage::parse_chat_command("/ho").kind == K::none, "emotions are left alone");

    const auto wpc = coverage::encode_whisper_setting("Bob", 0);
    check(wpc.size() == 27 && wpc[0] == 0xcf && wpc[1] == 0x00 && wpc[2] == 'B' && wpc[26] == 0, "CZ_SETTING_WHISPER_PC 27 bytes");
    const auto warp = coverage::encode_select_warppoint(26, "prontera.gat");
    check(warp.size() == 20 && warp[0] == 0x1b && warp[1] == 0x01 && warp[2] == 26 && warp[4] == 'p', "CZ_SELECT_WARPPOINT 20 bytes");
    const auto move = coverage::encode_moveto_map("prontera", 150, 180);
    check(move.size() == 22 && move[0] == 0x40 && move[1] == 0x01 && move[18] == 150 && move[20] == 180, "CZ_MOVETO_MAP 22 bytes");
    const auto b = coverage::encode_broadcast(coverage::cz_broadcast, "hi");
    check(b.size() == 7 && b[2] == 7 && b[4] == 'h' && b[6] == 0, "CZ_BROADCAST length field");

    // Whisper replies and the warp list through the dialog window.
    CoverageExtras extras;
    check(extras.command("/ex Bob", {"Me", "prontera", 1, 2}), "/ex consumed");
    check(extras.take_outbox().size() == 1, "/ex sends one packet");
    const std::uint8_t setting[]{0xd1, 0x00, 1, 0}; // allowed
    check(extras.handle(setting, 0), "ZC_SETTING_WHISPER_PC handled");
    // bugfix 4: ZC_ACK_RANKING2 (0af6 type.W CIDs.10L points.10L mypoint.L,
    // 88 bytes) is RankNames' (it asks for the names, Main.js onRank); the
    // extras case that printed bare IDs is gone, the length stays.
    {
        std::uint8_t board[88]{0xf6, 0x0a, 1, 0, 0x93, 0x49, 0x02, 0x00};
        check(!extras.handle(board, 0), "ZC_ACK_RANKING2 left to rank_names");
        RankNames ranks;
        check(ranks.handle(board, 0), "rank_names takes ZC_ACK_RANKING2");
        check(ranks.names.take_outbox().size() == 1, "rank_names asks for the one name");
        ro::protocol::PacketLengths lengths;
        CoverageExtras::add_lengths(lengths);
        check(lengths.length(0x0af6) == std::optional<int>(88), "ZC_ACK_RANKING2 length still 88");
    }
    const auto notes = extras.take_notices();
    check(notes.size() == 1 && notes[0].text.starts_with("Bob"), "reply names the oldest request");
    std::uint8_t list[2 + 2 + 2 + 16 * 2]{0xbe, 0x0a, sizeof(list), 0, 26, 0};
    const char* maps[]{"Random", "prontera.gat"};
    for (int i = 0; i < 2; ++i) {
        for (int c = 0; maps[i][c]; ++c) list[6 + i * 16 + c] = std::uint8_t(maps[i][c]);
    }
    map_titles::add_row("map\tprontera\t首都普隆德拉\t0\t312\t392");
    check(extras.handle(list, 0), "ZC_WARPLIST handled");
    const auto dialogs = extras.take_dialogs();
    check(dialogs.size() == 3 && dialogs[2].options ==
              std::vector<std::string>{"隨機移動", "首都普隆德拉", "取消"},
          "the warp list names its maps in Chinese, with Cancel");
    check(extras.warp_maps() == std::vector<std::string>{"Random", "prontera.gat"}, "a plugin still reads the codes");
    extras.choose(coverage::warp_menu_id, 2);
    const auto chosen = extras.take_outbox();
    check(chosen.size() == 1 && chosen[0].size() == 20 && chosen[0][4] == 'p', "choice 2 sends prontera.gat");
    extras.choose(coverage::warp_menu_id, 0xff);
    const auto cancelled = extras.take_outbox();
    check(cancelled.size() == 1 && cancelled[0][4] == 'c', "cancel sends 'cancel'");

    // minimap-markers: ZC_BOSS_INFO chat lines follow twRO msgstringtable
    // 1223 / 1224 / 1225 by type (rathena clif_bossmapinfo: 0 none, 1 the
    // position update every interval, 2 the first answer, 3 dead).
    {
        std::vector<std::string> table(1226);
        table[1223] = "no boss";
        table[1224] = "'%s' in %d h %d m";
        table[1225] = "'%s' on the minimap";
        extras.messages = &table;
        std::uint8_t boss[70]{0x93, 0x02, 2};
        std::memcpy(boss + 19, "Baphomet", 8);
        check(extras.handle(boss, 0), "ZC_BOSS_INFO handled");
        auto lines = extras.take_notices();
        check(lines.size() == 1 && lines[0].text == "'Baphomet' on the minimap", "type 2: msg 1225 with the name");
        boss[2] = 1;
        extras.handle(boss, 0);
        check(extras.take_notices().empty(), "type 1 (every few seconds) says nothing");
        boss[2] = 3;
        boss[11] = 1, boss[13] = 5;
        extras.handle(boss, 0);
        lines = extras.take_notices();
        check(lines.size() == 1 && lines[0].text == "'Baphomet' in 1 h 5 m", "type 3: msg 1224 with the respawn time");
        boss[2] = 0;
        extras.handle(boss, 0);
        lines = extras.take_notices();
        check(lines.size() == 1 && lines[0].text == "no boss", "type 0: msg 1223");
        // minimap-markers (2026-12-19): the name through twRO's mob name
        // table (ClientApp sets boss_name: minimap_npcs::boss_display).
        extras.boss_name = [](const std::string& sent) { return sent == "Baphomet" ? std::string("巴風特") : sent; };
        boss[2] = 2;
        extras.handle(boss, 0);
        lines = extras.take_notices();
        check(lines.size() == 1 && lines[0].text == "'巴風特' on the minimap", "type 2: the Chinese mob name");
        boss[2] = 3;
        extras.handle(boss, 0);
        lines = extras.take_notices();
        check(lines.size() == 1 && lines[0].text == "'巴風特' in 1 h 5 m", "type 3: the Chinese mob name");
        extras.boss_name = nullptr;
        extras.messages = nullptr;
    }

    const std::uint8_t progress[]{0xf0, 0x02, 0, 0, 0, 0, 2, 0, 0, 0}; // 2 s
    check(extras.handle(progress, 1000), "ZC_PROGRESS handled");
    check(extras.progress(2000) && extras.progress(2000)->fraction > 0.49f, "half way");
    extras.tick(2500);
    check(extras.take_outbox().empty(), "not finished");
    extras.tick(3000);
    const auto done = extras.take_outbox();
    check(done.size() == 1 && done[0][0] == 0xf1 && !extras.progress(3000), "CZ_PROGRESS when finished");
    const std::uint8_t cancel[]{0xf2, 0x02};
    extras.handle(progress, 4000);
    check(extras.handle(cancel, 4500), "ZC_PROGRESS_CANCEL handled");
    extras.tick(9000);
    const auto stopped = extras.take_outbox();
    check(stopped.size() == 1 && stopped[0][0] == 0xf1 && !extras.progress(4600), "one CZ_PROGRESS when cancelled");

    // /bangbang turns the sprite direction clockwise and sends the server's direction.
    check(extras.command("/bangbang", {"Me", "prontera", 1, 2, 0}), "/bangbang consumed");
    const auto turn = extras.take_outbox();
    check(turn.size() == 1 && turn[0].size() == 5 && turn[0][0] == 0x61 && turn[0][1] == 0x03 && turn[0][4] == 3,
          "sprite 1 (south-west) is rathena direction 3");
    check(extras.take_turn() == 1u, "hero turns to sprite direction 1");
    const std::uint8_t ping[]{0x1d, 0x0b};
    check(extras.handle(ping, 0), "ZC_PING_LIVE handled");
    const auto pong = extras.take_outbox();
    check(pong.size() == 1 && pong[0].size() == 2 && pong[0][0] == 0x1c && pong[0][1] == 0x0b, "CZ_PING_LIVE answer");

    // ZC_ACTION_FAILURE 013b <type>: 0 asks for ammunition, 3 says that it is worn.
    const std::uint8_t worn[]{0x3b, 0x01, 3, 0}, unarmed[]{0x3b, 0x01, 0, 0};
    check(extras.handle(worn, 0) && !extras.take_no_ammunition(), "ammunition worn");
    check(extras.handle(unarmed, 0) && extras.take_no_ammunition() && !extras.take_no_ammunition(), "no ammunition, told once");
    extras.take_notices();

    // ZC_STARPLACE 0253 <which>: a yes / no menu; yes sends CZ_AGREE_STARPLACE 0254 <which>.
    const std::uint8_t starplace[]{0x53, 0x02, 1};
    check(extras.handle(starplace, 0), "ZC_STARPLACE handled");
    const auto asked = extras.take_dialogs();
    check(!asked.empty() && asked.back().options.size() == 2 && asked.back().npc == coverage::starplace_menu_id,
          "star place yes / no");
    check(CoverageExtras::owns_dialog(coverage::starplace_menu_id), "star place menu owned");
    extras.choose(coverage::starplace_menu_id, 1);
    const auto agreed = extras.take_outbox();
    check(agreed.size() == 1 && agreed[0].size() == 3 && agreed[0][0] == 0x54 && agreed[0][1] == 0x02 && agreed[0][2] == 1,
          "yes sends CZ_AGREE_STARPLACE 1");
    check(extras.handle(starplace, 0), "asked again");
    extras.take_dialogs();
    extras.choose(coverage::starplace_menu_id, 2);
    check(extras.take_outbox().empty(), "no sends nothing");
    // ZC_STARSKILL result 0 (place registered), star 1: MSI_STARPLACE2 with the hero and the map.
    extras.hero_name = [] { return std::string("Hero"); };
    std::uint8_t star[32]{0x0e, 0x02};
    const char map_name[] = "prt_fild01.gat";
    for (std::size_t c = 0; map_name[c]; ++c) star[2 + c] = std::uint8_t(map_name[c]);
    star[30] = 1;
    star[31] = 0;
    check(extras.handle(star, 0), "ZC_STARSKILL handled");
    const auto told = extras.take_notices();
    check(told.size() == 1 && told[0].text.find("Hero") != std::string::npos &&
              told[0].text.find("prt_fild01.gat") != std::string::npos && told[0].text.find("月亮") != std::string::npos,
          "star place notice");
    check(extras.take_self_effects().empty(), "registering plays nothing");
    star[31] = 1; // info: 543 on the hero
    check(extras.handle(star, 0), "ZC_STARSKILL info");
    extras.take_notices();
    check(extras.take_self_effects() == std::vector<std::string>{"543"}, "info plays 543");
    star[31] = 30; // reset: EF_ELECTRIC
    check(extras.handle(star, 0), "ZC_STARSKILL reset");
    check(extras.take_notices().size() == 1 && extras.take_self_effects() == std::vector<std::string>{"432"}, "reset plays 432");

    if (failures) return 1;
    std::puts("coverage_extras_test: ok");
    return 0;
}
