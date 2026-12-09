// coverage_extras: chat commands of roBrowserLegacy src/Controls/ProcessCommand.js
// and the packets they send at PACKETVER 20260219 (rathena clif_packetdb.hpp).
#include "windows/coverage_extras.hpp"
#include "effects/rank_names.hpp"

#include <cstdio>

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
    check(extras.handle(list, 0), "ZC_WARPLIST handled");
    const auto dialogs = extras.take_dialogs();
    check(dialogs.size() == 3 && dialogs[2].options.size() == 3 && dialogs[2].options[1] == "prontera.gat",
          "warp list menu with Cancel");
    extras.choose(coverage::warp_menu_id, 2);
    const auto chosen = extras.take_outbox();
    check(chosen.size() == 1 && chosen[0].size() == 20 && chosen[0][4] == 'p', "choice 2 sends prontera.gat");
    extras.choose(coverage::warp_menu_id, 0xff);
    const auto cancelled = extras.take_outbox();
    check(cancelled.size() == 1 && cancelled[0][4] == 'c', "cancel sends 'cancel'");

    const std::uint8_t progress[]{0xf0, 0x02, 0, 0, 0, 0, 2, 0, 0, 0}; // 2 s
    check(extras.handle(progress, 1000), "ZC_PROGRESS handled");
    check(extras.progress(2000) && extras.progress(2000)->fraction > 0.49f, "half way");
    extras.tick(2500);
    check(extras.take_outbox().empty(), "not finished");
    extras.tick(3000);
    const auto done = extras.take_outbox();
    check(done.size() == 1 && done[0][0] == 0xf1 && !extras.progress(3000), "CZ_PROGRESS when finished");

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

    if (failures) return 1;
    std::puts("coverage_extras_test: ok");
    return 0;
}
