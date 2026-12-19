// bg_queue (bg_queue_data.hpp, bg_queue_window.hpp): the battleground queue
// packets as rathena src/map/clif.cpp clif_bg_queue_* writes them, the
// client's request bytes, the chat lines per result, the lobby question's
// time, and the window (apply and cancel ask first; the lobby question opens
// the window by itself).
#include "windows/bg_queue_data.hpp"
#include "windows/bg_queue_window.hpp"

#include "render/text.hpp"

#include "ui/ui.hpp"

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <optional>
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

using Bytes = std::vector<std::uint8_t>;
void put16(Bytes& b, std::uint16_t v) {
    b.push_back(std::uint8_t(v));
    b.push_back(std::uint8_t(v >> 8));
}
void put_name(Bytes& b, const char* name) { // safestrncpy into NAME_LENGTH (24)
    const auto n = std::strlen(name);
    for (std::size_t i = 0; i < 24; ++i) b.push_back(i < n ? std::uint8_t(name[i]) : 0);
}
// 0x8d8 / 0x8db: <result>.B <name>.24B.
Bytes result_packet(std::uint16_t id, std::uint8_t result, const char* name) {
    Bytes b;
    put16(b, id);
    b.push_back(result);
    put_name(b, name);
    return b;
}
Bytes notify(const char* name, std::int32_t number) {
    Bytes b;
    put16(b, bg_queue::zc_notify_apply);
    put_name(b, name);
    for (int i = 0; i < 4; ++i) b.push_back(std::uint8_t(std::uint32_t(number) >> (8 * i)));
    return b;
}
Bytes lobby(const char* name) { // clif_bg_queue_lobby_notify: the name twice
    Bytes b;
    put16(b, bg_queue::zc_notify_lobby);
    put_name(b, name);
    put_name(b, name);
    return b;
}
Bytes init() {
    Bytes b;
    put16(b, bg_queue::zc_entry_init);
    return b;
}

std::vector<std::string> twro_messages() {
    std::vector<std::string> m(2200);
    m[2099] = "你已申請等候進入戰場";
    m[2105] = "已重複申請";
    m[2110] = "取消等候進入戰場";
    m[2112] = "沒有排入等候進入戰場順序";
    m[2134] = "同意等候時間:%d 秒";
    m[2138] = "我的等候順序: %d ";
    m[2152] = "Base LV %d 以上";
    m[2153] = "Base LV %d ~ %d";
    return m;
}

std::vector<ro::Battleground> list() {
    ro::Battleground tierra;
    tierra.name = "Tierra Gorge";
    tierra.display = "提耶拉峽谷";
    tierra.sizes = {6, 6};
    tierra.applies = {true, true, true};
    tierra.condition = {2, 80, 0};
    ro::Battleground kvm;
    kvm.name = "KVM (Above Lv80)";
    kvm.applies = {true, false, false};
    kvm.condition = {3, 60, 79};
    kvm.picture = "bat_c01.bmp";
    tierra.picture = "bat_a01.bmp"; // not served by pictures() below: a missing file
    return {tierra, kvm};
}

void test_bytes() {
    using namespace bg_queue;
    const auto apply = encode_apply(kind_party, "Tierra Gorge");
    check(apply.size() == 28 && apply[0] == 0xd7 && apply[1] == 0x08 && apply[2] == 2 && apply[3] == 0 &&
              std::string(reinterpret_cast<const char*>(apply.data() + 4)) == "Tierra Gorge" && apply[27] == 0,
          "CZ_REQ_ENTRY_QUEUE_APPLY: type.W name.24B");
    const auto cancel = encode_cancel("Flavius");
    check(cancel.size() == 26 && cancel[0] == 0xda && cancel[2] == 'F', "CZ_REQ_ENTRY_QUEUE_CANCEL");
    const auto yes = encode_lobby_reply(true, "Flavius"), no = encode_lobby_reply(false, "Flavius");
    check(yes.size() == 51 && yes[0] == 0xe0 && yes[2] == 1 && no[2] == 2 && yes[3] == 'F' && yes[27] == 'F',
          "CZ_REPLY_LOBBY_ADMISSION: 1 enters, 2 declines, the name twice");
    check(encode_ranking("Flavius").size() == 26 && encode_ranking("Flavius")[0] == 0x0a, "CZ_REQ_ENTRY_QUEUE_RANKING");
    // A name longer than 23 bytes keeps its NUL (safestrncpy).
    const auto longer = encode_cancel("KVM (Level 59 and below)");
    check(longer.size() == 26 && longer[25] == 0, "long name cut to 23 bytes");
    check(apply_message(1) == 2099u && apply_message(7) == 2105u && apply_message(9) == 2108u &&
              apply_message(10) == 2107u && !apply_message(0),
          "apply result lines");
    check(cancel_message(1) == 2110 && cancel_message(0) == 2112, "cancel result lines");
    check(ask_message(kind_alone) == 2146 && ask_message(kind_party) == 2147 && ask_message(kind_guild) == 2148,
          "apply questions");
    ro::protocol::PacketLengths lengths;
    BgQueueData::add_lengths(lengths);
    check(lengths.length(zc_notify_lobby) == 50 && lengths.length(zc_entry_init) == 2 && lengths.length(cz_reply_lobby) == 51,
          "lengths from packets.yaml");
}

void test_flow() {
    using namespace bg_queue;
    const auto m = twro_messages();
    const auto bgs = list();
    BgQueueData d;
    d.messages = &m;
    d.battlegrounds = &bgs;
    check(d.level_line(bgs[0]) == "Base LV 80 以上" && d.level_line(bgs[1]) == "Base LV 60 ~ 79", "level lines");
    check(d.find("Tierra Gorge") == &bgs[0] && !d.find("x"), "find by name");
    d.handle(result_packet(zc_ack_apply, 1, "Tierra Gorge"), 0);
    auto notices = d.take_notices();
    check(d.queued == "Tierra Gorge" && notices.size() == 1 && notices[0].text == "你已申請等候進入戰場", "accepted");
    d.handle(notify("Tierra Gorge", 3), 0);
    check(d.waiting == 3, "the number waiting");
    d.handle(result_packet(zc_ack_apply, 7, "Tierra Gorge"), 0);
    notices = d.take_notices();
    check(d.queued == "Tierra Gorge" && notices.size() == 1 && notices[0].text == "已重複申請", "duplicate keeps the queue");
    d.ask_number();
    auto out = d.take_outbox();
    check(out.size() == 1 && out[0][0] == 0x0a && out[0][1] == 0x09, "ranking asked while queued");
    // The round is ready: 20 s to answer.
    d.handle(lobby("Tierra Gorge"), 1000);
    check(d.lobby && d.lobby->until_ms == 21000, "lobby question for 20 s");
    d.tick(20999);
    check(d.lobby.has_value(), "still asked before the time is up");
    d.tick(21000);
    check(!d.lobby, "dropped when the time is up");
    d.handle(lobby("Tierra Gorge"), 30000);
    d.answer_lobby(true);
    out = d.take_outbox();
    check(out.size() == 1 && out[0][2] == 1 && !d.lobby, "accept sends 1");
    d.handle(init(), 0);
    check(d.queued.empty() && !d.waiting && !d.lobby, "ZC_ENTRY_QUEUE_INIT clears it");
    d.cancel();
    check(d.take_outbox().empty(), "no cancel when not queued");
    d.handle(result_packet(zc_ack_apply, 1, "Flavius"), 0);
    d.cancel();
    out = d.take_outbox();
    check(out.size() == 1 && out[0][0] == 0xda && out[0][2] == 'F', "cancel names the queue");
    d.take_notices();
    d.handle(result_packet(zc_ack_cancel, 1, "Flavius"), 0);
    notices = d.take_notices();
    check(d.queued.empty() && notices.size() == 1 && notices[0].text == "取消等候進入戰場", "left the queue");
    check(d.handle(Bytes{0x00, 0x01}, 0) == false, "other packets are not taken");
}

void test_window() {
    const auto font = TextRenderer::find_system_font();
    if (!font) {
        std::fprintf(stderr, "no system font: window part skipped\n");
        return;
    }
    TextRenderer text(*font);
    const auto m = twro_messages();
    const auto bgs = list();
    BgQueueData d;
    d.messages = &m;
    d.battlegrounds = &bgs;
    BgQueueWindow w;
    const auto put = [](const ro::RasterImage&, float, float) {};
    std::string reply;
    check(w.command("/battleground", &d, reply) && w.panel.place.visible, "/battleground opens it");
    w.draw(text, &d, 0, put);
    const auto row1 = w.centre_of(BgQueueWindow::row, 1);
    check(w.centre_of(BgQueueWindow::row, 0) && row1 && !w.centre_of(BgQueueWindow::apply, bg_queue::kind_alone),
          "rows, no apply button before a pick");
    if (!row1) return;
    w.mouse_down((*row1)[0], (*row1)[1], &d);
    w.draw(text, &d, 0, put);
    check(w.picked() == 1u && w.centre_of(BgQueueWindow::apply, bg_queue::kind_alone) &&
              !w.centre_of(BgQueueWindow::apply, bg_queue::kind_party),
          "only the ways it takes");
    const auto alone = w.centre_of(BgQueueWindow::apply, bg_queue::kind_alone);
    w.mouse_down((*alone)[0], (*alone)[1], &d);
    check(w.asking() == bg_queue::kind_alone && d.take_outbox().empty(), "apply asks first");
    w.draw(text, &d, 0, put);
    const auto yes = w.centre_of(BgQueueWindow::yes);
    check(yes.has_value(), "the question has 確定");
    if (!yes) return;
    w.mouse_down((*yes)[0], (*yes)[1], &d);
    auto out = d.take_outbox();
    check(out.size() == 1 && out[0][2] == 1 && std::string(reinterpret_cast<const char*>(out[0].data() + 4)) == "KVM (Above Lv80)",
          "確定 applies alone with the list's name");
    d.handle(result_packet(bg_queue::zc_ack_apply, 1, "KVM (Above Lv80)"), 0);
    w.draw(text, &d, 0, put);
    const auto cancel = w.centre_of(BgQueueWindow::cancel);
    check(cancel && !w.centre_of(BgQueueWindow::row, 0), "queued: the cancel button");
    if (!cancel) return;
    w.mouse_down((*cancel)[0], (*cancel)[1], &d);
    w.draw(text, &d, 0, put);
    check(w.asking() == -1 && d.take_outbox().empty(), "cancel asks first");
    const auto no = w.centre_of(BgQueueWindow::no);
    if (no) w.mouse_down((*no)[0], (*no)[1], &d);
    check(w.asking() == 0 && d.take_outbox().empty(), "取消 sends nothing");
    // Closed, the lobby question opens it again; closing it declines.
    const auto close = w.panel.centre_of(ui::Panel::close);
    if (close) w.mouse_down((*close)[0], (*close)[1], &d);
    w.draw(text, &d, 0, put);
    check(!w.panel.place.visible, "closed");
    d.handle(lobby("KVM (Above Lv80)"), 0);
    w.draw(text, &d, 0, put);
    check(w.panel.place.visible && w.centre_of(BgQueueWindow::accept) && w.centre_of(BgQueueWindow::decline),
          "the lobby question opens it");
    const auto close2 = w.panel.centre_of(ui::Panel::close);
    if (close2) w.mouse_down((*close2)[0], (*close2)[1], &d);
    out = d.take_outbox();
    check(out.size() == 1 && out[0][0] == 0xe0 && out[0][2] == 2, "closing the question declines");
}
// Batch 10: ZC_BATTLEFIELD_NOTIFY_POINT (rathena clif_bg_updatescore: 0x2de, W lion, W eagle).
void test_score() {
    ro::protocol::PacketLengths lengths;
    BgQueueData::add_lengths(lengths);
    check(lengths.length(bg_queue::zc_notify_point) == 6, "0x2de is 6 bytes");
    BgQueueData d;
    check(d.score_text().empty(), "no score at first");
    d.set_map_moves(3);
    const Bytes p{0xde, 0x02, 2, 0, 0x2c, 0x01}; // 2 : 300
    check(d.handle(p, 0) && d.score && (*d.score)[0] == 2 && (*d.score)[1] == 300, "score decoded");
    check(d.score_text() == "2 : 300", "the line reads A : B");
    d.set_map_moves(3);
    check(d.score.has_value(), "kept on the same map");
    d.set_map_moves(4);
    check(!d.score && d.score_text().empty(), "a map change drops it");
}

// Batch 10: the window the lobby question opened goes with the question
// (accepted, or the round starting: ZC_ENTRY_QUEUE_INIT); Esc closes it.
void test_lobby_close_and_escape() {
    const auto font = TextRenderer::find_system_font();
    if (!font) return;
    TextRenderer text(*font);
    const auto m = twro_messages();
    const auto bgs = list();
    BgQueueData d;
    d.messages = &m;
    d.battlegrounds = &bgs;
    BgQueueWindow w;
    const auto put = [](const ro::RasterImage&, float, float) {};
    d.handle(lobby("KVM (Above Lv80)"), 0);
    w.draw(text, &d, 0, put);
    const auto accept = w.centre_of(BgQueueWindow::accept);
    check(w.panel.place.visible && accept, "the lobby question opens it");
    if (accept) w.mouse_down((*accept)[0], (*accept)[1], &d);
    w.draw(text, &d, 0, put);
    check(!w.panel.place.visible && d.take_outbox().size() == 1, "accepting takes the window away");
    // Opened by the player, the round starting leaves it (it shows the list again).
    std::string reply;
    w.command("/battleground", &d, reply);
    d.take_outbox();
    d.handle(lobby("KVM (Above Lv80)"), 0);
    w.draw(text, &d, 0, put);
    d.handle(init(), 0);
    w.draw(text, &d, 0, put);
    check(!w.panel.place.visible, "opened by the player: ZC_ENTRY_QUEUE_INIT (warping in) closes it too");
    // Esc closes it and then passes Esc on.
    w.command("/battleground", &d, reply);
    w.draw(text, &d, 0, put);
    check(w.panel.place.visible && w.centre_of(BgQueueWindow::row, 0), "/battleground opens the list again");
    check(w.escape(&d) && !w.panel.place.visible && !w.escape(&d), "Esc closes it, then passes Esc on");
    // Esc on the lobby question answers no.
    d.handle(lobby("KVM (Above Lv80)"), 0);
    w.draw(text, &d, 0, put);
    check(w.escape(&d), "Esc on the question");
    auto out = d.take_outbox();
    check(out.size() == 1 && out[0][0] == 0xe0 && out[0][2] == 2 && !d.lobby, "Esc declines the lobby question");
    w.draw(text, &d, 0, put);
    check(!w.panel.place.visible, "and the window goes");
    // The question running out (or the server's init) takes it away too.
    d.handle(lobby("KVM (Above Lv80)"), 0);
    w.draw(text, &d, 0, put);
    d.handle(init(), 0);
    w.draw(text, &d, 0, put);
    check(!w.panel.place.visible, "ZC_ENTRY_QUEUE_INIT takes the question's window away");
}

// A 2x2 24-bit BMP of one colour.
std::vector<std::byte> bmp(std::uint8_t r, std::uint8_t g, std::uint8_t b) {
    std::vector<std::uint8_t> f(54 + 16, 0);
    const auto u32 = [&](std::size_t at, std::uint32_t v) {
        for (int k = 0; k < 4; ++k) f[at + k] = std::uint8_t(v >> (8 * k));
    };
    f[0] = 'B', f[1] = 'M';
    u32(2, std::uint32_t(f.size())), u32(10, 54), u32(14, 40), u32(18, 2), u32(22, 2);
    f[26] = 1, f[28] = 24;
    u32(34, 16);
    for (int row = 0; row < 2; ++row) {
        for (int col = 0; col < 2; ++col) {
            const std::size_t at = 54 + std::size_t(row) * 8 + std::size_t(col) * 3;
            f[at] = b, f[at + 1] = g, f[at + 2] = r;
        }
    }
    std::vector<std::byte> out(f.size());
    std::memcpy(out.data(), f.data(), f.size());
    return out;
}

void test_pictures() {
    const auto font = TextRenderer::find_system_font();
    if (!font) return;
    TextRenderer text(*font);
    const auto m = twro_messages();
    const auto bgs = list();
    BgQueueData d;
    d.messages = &m;
    d.battlegrounds = &bgs;
    BgQueueWindow w;
    std::vector<std::string> asked;
    const BgQueueWindow::ReadFile read = [&](const std::string& path) -> std::optional<std::vector<std::byte>> {
        asked.push_back(path);
        const std::string folder = "data/texture/유저인터페이스/battle_field/";
        if (path == folder + "no_battle.bmp") return bmp(10, 20, 30);
        if (path == folder + "bat_c01.bmp") return bmp(200, 100, 50);
        return std::nullopt;
    };
    const auto put = [](const ro::RasterImage&, float, float) {};
    std::string reply;
    w.command("/battleground", &d, reply);
    w.draw(text, &d, 0, put, read);
    check(w.picture_shown() == "no_battle.bmp", "no_battle.bmp before a pick");
    const auto row1 = w.centre_of(BgQueueWindow::row, 1);
    if (!row1) return;
    w.mouse_down((*row1)[0], (*row1)[1], &d);
    w.draw(text, &d, 0, put, read);
    const auto alone = w.centre_of(BgQueueWindow::apply, bg_queue::kind_alone);
    check(w.picture_shown() == "bat_c01.bmp" && alone && (*alone)[1] - w.panel.place.y > ui::title_h + 128,
          "the picked one's MiniMapFile, the buttons under it");
    const auto row0 = w.centre_of(BgQueueWindow::row, 0);
    if (row0) w.mouse_down((*row0)[0], (*row0)[1], &d);
    w.draw(text, &d, 0, put, read);
    check(w.picture_shown().empty() && w.centre_of(BgQueueWindow::apply, bg_queue::kind_alone),
          "a missing picture leaves the space, the window still works");
    const auto asked_before = asked.size();
    w.draw(text, &d, 1000, put, read);
    d.handle(result_packet(bg_queue::zc_ack_apply, 1, "KVM (Above Lv80)"), 0);
    w.draw(text, &d, 0, put, read);
    check(w.picture_shown() == "bat_c01.bmp" && w.centre_of(BgQueueWindow::cancel), "queued: its picture over the wait");
    check(std::count(asked.begin() + std::ptrdiff_t(asked_before), asked.end(),
                     "data/texture/유저인터페이스/battle_field/bat_c01.bmp") == 0,
          "each picture is read once");
}
} // namespace

int main() {
    test_bytes();
    test_flow();
    test_window();
    test_pictures();
    test_lobby_close_and_escape();
    test_score();
    if (failures) return 1;
    std::puts("bg_queue_test: ok");
    return 0;
}
