// memorial (memorial_data.hpp, memorial_window.hpp): the Memorial Dungeon
// packets decoded from byte vectors laid out as rathena src/map/clif.cpp
// clif_instance_create / changewait / status / changestatus write them, the
// CZ_MEMORIALDUNGEON_COMMAND bytes, the countdown text, and the window's
// Destroy question (Destroy sends nothing until its yes).
#include "windows/memorial_data.hpp"
#include "windows/memorial_window.hpp"

#include "render/text.hpp"

#include <cstdio>
#include <cstring>
#include <memory>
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
void put32(Bytes& b, std::uint32_t v) {
    put16(b, std::uint16_t(v));
    put16(b, std::uint16_t(v >> 16));
}
void put_name(Bytes& b, const char* name) { // safestrncpy into 61 bytes
    const auto n = std::strlen(name);
    for (std::size_t i = 0; i < 61; ++i) b.push_back(i < n ? std::uint8_t(name[i]) : 0);
}
Bytes create(const char* name, std::uint16_t place) {
    Bytes b;
    put16(b, 0x02cb);
    put_name(b, name);
    put16(b, place);
    return b;
}
Bytes wait(std::uint16_t place) {
    Bytes b;
    put16(b, 0x02cc);
    put16(b, place);
    return b;
}
Bytes status(const char* name, std::uint32_t keep, std::uint32_t idle) {
    Bytes b;
    put16(b, 0x02cd);
    put_name(b, name);
    put32(b, keep);
    put32(b, idle);
    return b;
}
Bytes notify(std::uint32_t type, std::uint32_t limit) {
    Bytes b;
    put16(b, 0x02ce);
    put32(b, type);
    put32(b, limit);
    return b;
}

std::vector<std::string> twro_messages() {
    std::vector<std::string> m(3300);
    m[1333] = "記憶迷宮 '%s'創立失敗，請再試一次";
    m[1336] = "記憶迷宮";
    m[1337] = "%s 等候中";
    m[1338] = "%s 開放進場";
    m[1339] = "%s 進行中";
    m[1342] = "等候順序 : ^ff0000%d^000000";
    m[1343] = "^ff0000%s^000000 時間內未進場時所申請之迷宮就會刪除";
    m[1344] = "迷宮任務限制時間:";
    m[1346] = "記憶迷宮因超過保留時間而取消了";
    m[1347] = "記憶迷宮因超過進場時間而取消了";
    m[1348] = "記憶迷宮已刪除";
    m[1807] = "分";
    m[1808] = "秒";
    m[2851] = "%d小時";
    m[3270] = "副本關閉";
    return m;
}

void test_decoders() {
    using namespace memorial;
    const auto c = create("Endless Tower", 3);
    check(c.size() == 65, "0x2cb is 65 bytes");
    const auto ci = decode_subscription_info(c);
    check(ci && ci->name == "Endless Tower" && ci->place == 3, "0x2cb name and standby position");
    check(!decode_subscription_info(Bytes(c.begin(), c.end() - 1)), "0x2cb too short");
    check(!decode_subscription_info(wait(3)), "0x2cb wrong ID");
    // A 60-byte name fills the field up to its NUL.
    const std::string long_name(60, 'x');
    check(decode_subscription_info(create(long_name.c_str(), 1))->name == long_name, "0x2cb 60-byte name");

    check(wait(7).size() == 4 && decode_subscription_notify(wait(7)) == 7, "0x2cc position");

    const auto s = status("Endless Tower", 1'765'000'000u, 1'764'990'300u);
    check(s.size() == 71, "0x2cd is 71 bytes");
    const auto si = decode_info(s);
    check(si && si->name == "Endless Tower" && si->time_limit == 1'765'000'000u && si->idle_limit == 1'764'990'300u,
          "0x2cd name, time limit at 63, idle limit at 67");

    const auto n = notify(3, 0);
    check(n.size() == 10, "0x2ce is 10 bytes");
    const auto ni = decode_notify(n);
    check(ni && ni->type == 3 && ni->limit == 0, "0x2ce type and limit");

    const auto cmd = encode_command(command_destroy);
    check(cmd == Bytes({0xcf, 0x02, 0x03, 0x00, 0x00, 0x00}), "CZ_MEMORIALDUNGEON_COMMAND 3 bytes");
}

void test_countdown() {
    using namespace memorial;
    const auto m = twro_messages();
    check(seconds_left(5'000, 1'275) == 3'725, "seconds left");
    check(seconds_left(1'000, 1'000) == 0 && seconds_left(1'000, 1'050) == 0, "0 once passed");
    check(countdown_text(&m, 3'725) == "1小時 2分 5秒", "hours, minutes, seconds");
    check(countdown_text(&m, 14'400) == "4小時 0分 0秒", "4 hours");
    check(countdown_text(&m, 300) == "5分 0秒", "no hours");
    check(countdown_text(&m, 59) == "59秒", "seconds only");
    check(countdown_text(&m, 0) == "0秒", "zero keeps the seconds");
    check(countdown_text(nullptr, 61) == "1分 1秒", "fallback units without the table");
    check(plain("等候順序 : ^ff000012^000000") == "等候順序 : 12", "colour codes dropped");
    check(plain("a^12zz b") == "a^12zz b", "not a colour code");
    check(!notify_message(0) && notify_message(1) == msg_live_timeout && notify_message(2) == msg_enter_timeout &&
              notify_message(3) == msg_destroyed && notify_message(4) == msg_create_fail && !notify_message(9),
          "closing notify lines");
}

void test_flow() {
    const auto m = twro_messages();
    MemorialData d;
    d.messages = &m;
    check(!d.handle(Bytes{0x7f, 0x00, 0, 0, 0, 0}), "other packets are left");
    // Reservation (clif_instance_create), then the queue moves (changewait).
    check(d.handle(create("Endless Tower", 2)), "0x2cb taken");
    check(d.instance.phase == MemorialData::Phase::waiting && d.instance.place == 2, "waiting, position 2");
    auto lines = d.lines(0);
    check(lines.size() == 2 && lines[0] == "Endless Tower 等候中" && lines[1] == "等候順序 : 2", "waiting lines");
    d.handle(wait(1));
    check(d.instance.place == 1, "0x2cc moves the position");
    d.handle(wait(0xffff));
    check(!d.instance.place && d.lines(0).size() == 1, "0xffff: no position shown");
    // Destroy is not offered (or sent) while waiting.
    d.request_destroy();
    check(d.take_outbox().empty(), "no destroy while waiting");

    // Made: time limit and idle limit (clif_instance_status), nobody inside.
    const std::uint32_t now = 1'765'000'000u;
    d.handle(status("Endless Tower", now + 14'400, now + 300));
    check(d.instance.phase == MemorialData::Phase::made, "0x2cd made");
    lines = d.lines(now);
    check(lines.size() == 3 && lines[0] == "Endless Tower 開放進場" && lines[1] == "迷宮任務限制時間: 4小時 0分 0秒" &&
              lines[2] == "5分 0秒 時間內未進場時所申請之迷宮就會刪除",
          "made lines with both countdowns");
    lines = d.lines(now + 61);
    check(lines[1] == "迷宮任務限制時間: 3小時 58分 59秒" && lines[2] == "3分 59秒 時間內未進場時所申請之迷宮就會刪除",
          "countdowns a minute later");
    // Someone entered: instance_stopidletimer sends notify 0 with limit 0.
    const auto version = d.version;
    d.handle(notify(0, 0));
    check(d.active() && d.instance.idle_limit == 0 && d.version != version, "notify 0 clears the idle limit");
    lines = d.lines(now);
    check(lines.size() == 2 && lines[0] == "Endless Tower 進行中", "in progress without the idle line");
    check(d.take_notices().empty(), "notify 0 says nothing");

    d.request_destroy();
    auto out = d.take_outbox();
    check(out.size() == 1 && out[0] == Bytes({0xcf, 0x02, 0x03, 0x00, 0x00, 0x00}), "destroy sends 0x2cf 3");

    // Destroyed (notify 3): the chat line, then nothing is left.
    d.handle(notify(3, 0));
    check(!d.active(), "notify 3 ends it");
    auto notices = d.take_notices();
    check(notices.size() == 1 && notices[0].text == "記憶迷宮已刪除", "destroyed line");

    // Create failure names the dungeon.
    d.handle(create("Orc's Memory", 1));
    d.handle(notify(4, 0));
    notices = d.take_notices();
    check(notices.size() == 1 && notices[0].text == "記憶迷宮 'Orc's Memory'創立失敗，請再試一次", "create failure line");
    // Timeouts.
    d.handle(status("Endless Tower", now + 10, now + 5));
    d.handle(notify(2, 0));
    notices = d.take_notices();
    check(notices.size() == 1 && notices[0].text == "記憶迷宮因超過進場時間而取消了", "enter timeout line");
    check(d.take_traces().size() >= 8, "traces kept");
}

void test_window() {
    const auto font = TextRenderer::find_system_font();
    if (!font) {
        std::fprintf(stderr, "no system font: window part skipped\n");
        return;
    }
    TextRenderer text(*font);
    const auto m = twro_messages();
    MemorialData d;
    d.messages = &m;
    MemorialWindow w;
    const auto put = [](const ro::RasterImage&, float, float) {};
    const std::uint64_t now = 1'765'000'000u;
    w.draw(text, &d, now, put);
    check(!w.panel.place.visible, "hidden with no instance");
    d.handle(create("Endless Tower", 1));
    w.draw(text, &d, now, put);
    check(w.panel.place.visible && !w.centre_of(MemorialWindow::destroy), "waiting: shown, no Destroy");
    d.handle(status("Endless Tower", std::uint32_t(now + 14'400), std::uint32_t(now + 300)));
    w.draw(text, &d, now, put);
    const auto destroy = w.centre_of(MemorialWindow::destroy);
    check(destroy.has_value(), "made: Destroy button");
    if (!destroy) return;
    // Destroy asks first.
    check(w.mouse_down((*destroy)[0], (*destroy)[1], &d) && w.asking(), "Destroy asks");
    check(d.take_outbox().empty(), "nothing sent before yes");
    w.draw(text, &d, now, put);
    const auto no = w.centre_of(MemorialWindow::confirm_no);
    check(no.has_value(), "the question has 取消");
    if (no) w.mouse_down((*no)[0], (*no)[1], &d);
    check(!w.asking() && d.take_outbox().empty(), "取消 sends nothing");
    w.draw(text, &d, now, put);
    w.mouse_down((*destroy)[0], (*destroy)[1], &d);
    w.draw(text, &d, now, put);
    const auto yes = w.centre_of(MemorialWindow::confirm_yes);
    check(yes.has_value(), "the question has 確定");
    if (yes) w.mouse_down((*yes)[0], (*yes)[1], &d);
    check(d.take_outbox().size() == 1 && !w.asking(), "確定 sends 0x2cf");
    // The close box hides it; updates of the same instance leave it closed
    // (ZC_MEMORIALDUNGEON_INFO again on a map load, the idle limit), so it
    // never comes back over another window by itself.
    const auto close = w.panel.centre_of(ui::Panel::close);
    check(close.has_value(), "close box");
    if (close) w.mouse_down((*close)[0], (*close)[1], &d);
    w.draw(text, &d, now, put);
    check(!w.panel.place.visible, "closed");
    d.handle(notify(0, 0));
    w.draw(text, &d, now, put);
    check(!w.panel.place.visible, "an idle-limit update leaves it closed");
    d.handle(status("Endless Tower", std::uint32_t(now + 14'000), std::uint32_t(now + 200)));
    w.draw(text, &d, now, put);
    check(!w.panel.place.visible && !w.centre_of(MemorialWindow::destroy), "ZC_MEMORIALDUNGEON_INFO again leaves it closed");
    // /memorial shows it; open, updates redraw it; Esc closes it (the question first).
    std::string reply;
    check(w.command("/memorial", &d, reply), "/memorial");
    d.handle(status("Endless Tower", std::uint32_t(now + 13'000), std::uint32_t(now + 100)));
    w.draw(text, &d, now, put);
    check(w.panel.place.visible && w.centre_of(MemorialWindow::destroy), "open: the update redraws it");
    const auto again = w.centre_of(MemorialWindow::destroy);
    if (again) w.mouse_down((*again)[0], (*again)[1], &d);
    check(w.asking() && w.escape() && !w.asking() && w.panel.place.visible, "Esc says no to the question first");
    check(w.escape() && !w.panel.place.visible && !w.escape(), "then Esc closes it, then passes Esc on");
    // A new instance shows it again.
    d.handle(notify(3, 0));
    w.draw(text, &d, now, put);
    d.handle(create("Sealed Shrine", 2));
    w.draw(text, &d, now, put);
    check(w.panel.place.visible, "a new reservation shows it");
    d.handle(notify(3, 0));
    w.draw(text, &d, now, put);
    check(!w.panel.place.visible, "gone when destroyed");
}
} // namespace

int main() {
    test_decoders();
    test_countdown();
    test_flow();
    test_window();
    if (failures) {
        std::fprintf(stderr, "%d failure(s)\n", failures);
        return 1;
    }
    std::puts("memorial_test: ok");
    return 0;
}
