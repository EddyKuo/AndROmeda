// The action runner over a game of plain values: every refusal before sending and every outcome after it
// (266 §15).
#include "action_fake_hands.hpp"

#include "game_api/action_args.hpp"
#include "game_api/action_runner.hpp"

using namespace client::game_api;
using Json = client::control::Json;

namespace {

int failures = 0;
void check(bool ok, const std::string& what, const std::string& got = {}) {
    if (ok) return;
    ++failures;
    std::cerr << "FAILED: " << what << (got.empty() ? "" : " (got: " + got + ")") << '\n';
}

Json args(const std::string& text) {
    auto json = Json::parse(text);
    if (!json) {
        std::cerr << "bad test JSON: " << text << '\n';
        std::exit(2);
    }
    return *json;
}

struct Rig {
    FakeHands game;
    ActionRunner runner;
    int tickets = 0;
    Rig() { runner.attach(&game); }

    Action action(const std::string& kind, const std::string& json) {
        Action a;
        a.ticket_id = "t" + std::to_string(++tickets);
        a.kind = kind;
        a.args = args(json);
        return a;
    }
    // Refused with this code, by check() and by start() alike, and nothing sent.
    void refused(const std::string& kind, const std::string& json, const std::string& code, const std::string& what) {
        const auto a = action(kind, json);
        const auto before = game.sent.size();
        const auto checked = runner.check(a), started = runner.start(a);
        check(checked.verdict == Verdict::refused && checked.reason.starts_with(code), what + ": check", checked.reason);
        check(started.verdict == Verdict::refused && started.reason.starts_with(code), what + ": start", started.reason);
        check(game.sent.size() == before, what + ": nothing is sent", game.last());
    }
    void no_op(const std::string& kind, const std::string& json, const std::string& what) {
        const auto before = game.sent.size();
        const auto got = runner.start(action(kind, json));
        check(got.verdict == Verdict::no_op, what, got.reason);
        check(game.sent.size() == before, what + ": nothing is sent", game.last());
    }
    Action go(const std::string& kind, const std::string& json, const std::string& what) {
        const auto a = action(kind, json);
        const auto before = game.sent.size();
        const auto checked = runner.check(a);
        check(checked.verdict == Verdict::dispatched, what + ": check", checked.reason);
        check(game.sent.size() == before, what + ": check sends nothing", game.last());
        const auto got = runner.start(a);
        check(got.verdict == Verdict::dispatched, what, got.reason);
        return a;
    }
    void tick(double ms = 16) {
        game.now += ms;
        runner.tick();
    }
    void expect(const Action& a, Progress progress, const std::string& reason, const std::string& what) {
        const auto got = runner.poll(a);
        check(got.progress == progress && got.reason.starts_with(reason), what,
              std::to_string(int(got.progress)) + " " + got.reason);
    }
    void waiting(const Action& a, const std::string& what) {
        const auto got = runner.poll(a);
        check(got.progress == Progress::waiting && got.reason.empty(), what,
              std::to_string(int(got.progress)) + " " + got.reason);
    }
    void sent(const std::string& wanted, const std::string& what) { check(game.last() == wanted, what, game.last()); }
};

Item item(std::uint16_t index, std::uint32_t id, std::uint8_t type, std::uint16_t amount = 1) {
    Item i;
    i.index = index, i.item_id = id, i.type = type, i.amount = amount;
    return i;
}
std::string line(const Item& i, int amount = 0) {
    return "{\"index\":" + std::to_string(i.index) + ",\"itemId\":" + std::to_string(i.item_id) + ",\"fingerprint\":\"" +
           item_fingerprint(i) + "\"" + (amount ? ",\"amount\":" + std::to_string(amount) : "") + "}";
}

const auto confirmed = Progress::confirmed, rejected = Progress::rejected, cancelled = Progress::cancelled,
           unknown = Progress::unknown, pending = Progress::waiting;

void arguments() {
    Rig r;
    r.refused("delete_character", "{}", "Unsupported", "an action nobody has");
    r.refused("guild_storage_take", "{}", "Unsupported", "guild storage has no action");
    r.refused("move_to", R"({"x":1})", "InvalidParams", "a missing key");
    r.refused("move_to", R"({"x":1,"y":2,"speed":9})", "InvalidParams", "a key that is not listed");
    r.refused("move_to", R"({"x":1.5,"y":2})", "InvalidParams", "half a cell");
    r.refused("move_to", R"({"x":-1,"y":2})", "InvalidParams", "a cell below the map");
    r.refused("move_to", R"({"x":"1","y":2})", "InvalidParams", "text for a number");
    r.refused("set_sitting", R"({"sitting":1})", "InvalidParams", "a number for a bool");
    r.refused("shop_buy", R"({"shopKey":"s","revision":1,"items":[],"maxTotal":5})", "InvalidParams", "an empty order");
    r.refused("shop_buy", R"({"shopKey":"s","revision":1,"items":[{"itemId":501,"amount":1}],"maxTotal":5})", "InvalidParams",
              "an order without a price");
    r.refused("dialog_text", R"({"step":1,"text":"a\nb"})", "InvalidParams", "control characters");
    for (const auto& kind : action_kinds()) {
        check(kind.find("delete") == std::string::npos && kind.find("guild") == std::string::npos &&
                  kind.find("chat") == std::string::npos && kind.find("trade") == std::string::npos &&
                  kind.find("mail") == std::string::npos,
              "no entry for what is forbidden", kind);
    }
    r.game.me.ready = false;
    r.refused("move_to", R"({"x":51,"y":50})", "NotReady", "before the map is there");
    r.runner.attach(nullptr);
    r.refused("move_to", R"({"x":51,"y":50})", "NotReady", "without a session");
}

void walking() {
    Rig r;
    r.no_op("move_to", R"({"x":50,"y":50})", "already there");
    r.game.walls = {{60, 50}};
    r.refused("move_to", R"({"x":60,"y":50})", "NoPath", "a wall");
    r.refused("move_to", R"({"x":58,"y":50,"maxSteps":7})", "NoPath: too far round", "eight cells, seven allowed");
    r.no_op("move_to", R"({"x":50,"y":50,"maxSteps":0})", "0 is any length: what the plugin host puts in for a key left out");
    r.game.me.dead = true;
    r.refused("move_to", R"({"x":51,"y":50})", "Dead", "a dead character");
    r.game.me.dead = false, r.game.me.sitting = true;
    r.refused("move_to", R"({"x":51,"y":50})", "Sitting", "a sitting character");
    r.game.me.sitting = false, r.game.me.manual = true;
    r.refused("move_to", R"({"x":51,"y":50})", "ManualInput", "the player holds the walk button");
    r.refused("respawn", "{}", "ManualInput", "nothing new while the player steers or types");
    r.refused("dialog_next", R"({"step":1})", "ManualInput", "a dialog neither");
    r.no_op("stop_attack", "{}", "ending something is still allowed");
    r.game.me.manual = false;

    auto a = r.go("move_to", R"({"x":80,"y":50})", "a long walk");
    r.sent("walk 64,50", "it goes in pieces");
    r.tick();
    r.waiting(a, "not there yet");
    r.game.me.x = 62;
    r.tick(400);
    r.sent("walk 76,50", "the next piece before the first one ends");
    r.game.me.x = 75;
    r.tick(400);
    r.sent("walk 80,50", "the last piece");
    r.game.me.x = 80, r.game.me.walking = false;
    r.tick();
    r.expect(a, confirmed, "", "arriving settles it");

    a = r.go("move_to", R"({"x":90,"y":50})", "a second walk");
    const auto b = r.go("move_to", R"({"x":70,"y":50})", "another one while it walks");
    r.expect(a, cancelled, "Superseded", "the new walk replaces the old one");
    check(r.runner.cancel(b), "a walk can be cancelled");
    r.expect(b, cancelled, "Cancelled", "and is");
    const auto count = r.game.sent.size();
    r.game.me.x = 70;
    r.tick(2000);
    check(r.game.sent.size() == count, "no further piece after cancelling");

    // The server does not walk: shorter pieces, then the truth.
    r.game.me.walking = false;
    a = r.go("move_to", R"({"x":100,"y":50})", "a walk the server ignores");
    for (const char* piece : {"walk 77,50", "walk 73,50", "walk 71,50"}) {
        r.game.me.walking = false;
        r.tick(1000);
        r.sent(piece, "a shorter piece");
    }
    r.game.me.walking = false;
    r.tick(1000);
    r.expect(a, rejected, "NoPath", "never confirmed because a call returned");

    // One cell away and no answer: the server may have us on the goal already.
    r.game.me.walking = false;
    a = r.go("move_to", R"({"x":71,"y":50})", "a step the server ignores");
    r.game.me.walking = false;
    r.tick(1000);
    r.sent("walk 70,50", "to the cell we think we are on, which the server answers if it has us elsewhere");
    r.waiting(a, "not there yet");
    r.game.me.walking = false;
    r.tick(400);
    r.sent("walk 71,50", "then the goal again");
    r.game.me.walking = false;
    r.tick(1000);
    r.expect(a, confirmed, "", "still no answer: somebody stands there");

    // The player's own click.
    a = r.go("move_to", R"({"x":100,"y":50})", "a walk");
    r.game.walk({20, 20});
    r.tick();
    r.expect(a, cancelled, "Superseded", "the player's order counts");
    const auto after = r.game.sent.size();
    r.runner.stop_automation(false);
    check(r.game.sent.size() == after, "taking over does not undo the player's order", r.game.last());

    r.game.me.walking = false;
    a = r.go("move_to", R"({"x":71,"y":50})", "into a portal");
    ++r.game.me.moves;
    r.tick();
    r.expect(a, confirmed, "", "the portal took the character");
    a = r.go("move_to", R"({"x":100,"y":50})", "a long walk again");
    ++r.game.me.moves;
    r.tick();
    r.expect(a, rejected, "MapChanged", "another map far from the goal");
}

void sitting() {
    Rig r;
    r.no_op("set_sitting", R"({"sitting":false})", "standing already");
    r.game.skills[1] = {2};
    r.refused("set_sitting", R"({"sitting":true})", "NotLearned", "basic skill 2");
    r.game.skills[1].level = 9;
    const auto a = r.go("set_sitting", R"({"sitting":true})", "sit down");
    r.tick();
    r.waiting(a, "until the server says so");
    r.game.me.sitting = true;
    r.tick();
    r.expect(a, confirmed, "", "sitting");
    r.no_op("set_sitting", R"({"sitting":true})", "never toggles back");
    (void)r.go("set_sitting", R"({"sitting":false})", "stand up");
    r.sent("stand", "stand");
}

void attacking() {
    Rig r;
    r.refused("attack", R"({"target":"m1"})", "TargetLost", "nothing there");
    r.game.units["m1"] = {UnitNow::Kind::monster, 100, 53, 50, true, true};
    r.game.units["m2"] = {UnitNow::Kind::monster, 101, 47, 50, true, true};
    r.game.units["n1"] = {UnitNow::Kind::npc, 200, 52, 50, true, false};
    r.refused("attack", R"({"target":"n1"})", "InvalidTarget", "an NPC");
    r.game.walls = {{53, 50}};
    r.refused("attack", R"({"target":"m1"})", "NoPath", "a monster behind a wall");
    r.game.walls.clear();
    auto a = r.go("attack", R"({"target":"m1"})", "attack");
    r.no_op("attack", R"({"target":"m1"})", "already attacking it");
    r.game.push("_hit", {{"source", 7}, {"target", 100}, {"amount", 5}, {"miss", false}, {"skillId", 0}});
    r.tick();
    r.waiting(a, "somebody else's hit says nothing");
    r.game.push("_hit", {{"source", 1}, {"target", 100}, {"amount", 0}, {"miss", true}, {"skillId", 0}});
    r.tick();
    r.expect(a, confirmed, "", "the first swing settles it, a miss too");
    // The server ends a standing attack without a word (a stun, a map setting): no swing for long, so ask again.
    r.tick(2000);
    r.no_op("attack", R"({"target":"m1"})", "a slow weapon");
    r.tick(1000);
    r.game.me.walking = true;
    r.tick();
    r.no_op("attack", R"({"target":"m1"})", "still on the way to it");
    r.game.me.walking = false;
    r.tick();
    a = r.go("attack", R"({"target":"m1"})", "the swings have ended");
    r.no_op("attack", R"({"target":"m1"})", "asked again a moment ago");
    r.game.push("_hit", {{"source", 1}, {"target", 100}, {"amount", 5}, {"miss", false}, {"skillId", 0}});
    r.tick();
    r.expect(a, confirmed, "", "and they go on");
    r.runner.stop_automation(false);
    r.sent("stop_attack", "a settled ticket's repeat attack ends too");
    check(r.game.me.target == 0, "no target is left");

    a = r.go("attack", R"({"target":"m1"})", "attack again");
    r.game.order_.chase_given_up = true;
    r.tick();
    r.expect(a, rejected, "OutOfRange", "the chase gave up");
    a = r.go("attack", R"({"target":"m1"})", "once more");
    r.game.units.erase("m1");
    r.tick();
    r.expect(a, rejected, "TargetLost", "it is gone");
    r.game.units["m1x"] = {UnitNow::Kind::monster, 102, 52, 50, true, true};
    a = r.go("attack", R"({"target":"m2"})", "the other");
    r.game.attack(555); // the player clicks another monster
    const auto count = r.game.sent.size();
    r.runner.stop_automation(false);
    check(r.game.sent.size() == count && r.game.me.target == 555, "the player's own attack goes on", r.game.last());
    r.game.me.target = 0;
    (void)r.go("attack", R"({"target":"m1x"})", "a third");
    r.game.attack(102); // the player clicks the very same monster
    const auto same = r.game.sent.size();
    r.runner.stop_automation(false);
    check(r.game.sent.size() == same && r.game.me.target == 102, "the player's click on the same monster stays", r.game.last());
    r.game.me.target = 0;
    const auto none = r.runner.start(r.action("stop_attack", "{}"));
    check(none.verdict == Verdict::no_op, "nothing to stop");
    (void)r.go("attack", R"({"target":"m2"})", "attack");
    check(r.runner.start(r.action("stop_attack", "{}")).verdict == Verdict::done, "stop_attack is done at once");
}

void casting() {
    using namespace ro::protocol;
    Rig r;
    r.game.units["m1"] = {UnitNow::Kind::monster, 100, 53, 50, true, true};
    r.game.units["p1"] = {UnitNow::Kind::player, 300, 52, 50, true, false};
    const std::string bolt = R"({"skillId":19,"level":5,"target":"m1"})";
    r.refused("cast_unit", bolt, "NotLearned", "a skill that is not there");
    r.game.skills[19] = {5, inf_attack, 20, 9, 0, false};
    r.game.skills[28] = {10, inf_support, 40, 9, 0, false};
    r.game.skills[21] = {10, inf_ground, 30, 9, 0, false};
    r.game.skills[8] = {3, 0, 0, 0, 0, false};
    r.game.skills[45] = {3, inf_self, 10, 0, 0, false};
    r.refused("cast_unit", R"({"skillId":19,"level":6,"target":"m1"})", "NotLearned", "a level too high");
    r.refused("cast_unit", R"({"skillId":8,"level":1,"target":"self"})", "InvalidParams", "a passive");
    r.refused("cast_unit", R"({"skillId":21,"level":1,"target":"m1"})", "InvalidParams", "a ground skill at a unit");
    r.refused("cast_ground", R"({"skillId":19,"level":1,"x":50,"y":51})", "InvalidParams", "a bolt at the ground");
    r.refused("cast_unit", R"({"skillId":19,"level":5,"target":"p1"})", "InvalidTarget", "an attack at a player");
    r.refused("cast_unit", R"({"skillId":19,"level":5,"target":"m9"})", "TargetLost", "nobody");
    r.game.skills[19].ready_in_ms = 700;
    r.refused("cast_unit", bolt, "Cooldown", "still cooling down");
    r.game.skills[19].ready_in_ms = 0;
    r.game.me.sp = 19;
    r.refused("cast_unit", bolt, "NotEnoughSp", "too little SP");
    r.game.me.sp = 100;
    r.refused("cast_ground", R"({"skillId":21,"level":1,"x":120,"y":50})", "OutOfRange", "too far to walk up");

    auto a = r.go("cast_unit", bolt, "a bolt");
    r.sent("cast 19:5 on 100", "the packet");
    r.game.push("_cast_started", {{"source", 1}, {"skillId", 19}, {"target", 100}, {"x", 0}, {"y", 0}, {"castMs", 1000}});
    r.tick();
    r.waiting(a, "casting");
    r.game.push("_skill_used", {{"source", 1}, {"skillId", 19}, {"target", 100}, {"ok", true}});
    r.tick();
    r.expect(a, confirmed, "", "it went off");

    a = r.go("cast_unit", bolt, "a second bolt");
    r.game.push("_cast_started", {{"source", 1}, {"skillId", 19}, {"target", 100}, {"x", 0}, {"y", 0}, {"castMs", 1000}});
    r.tick();
    r.game.push("_cast_stopped", {{"source", 1}, {"skillId", 0}});
    r.tick();
    r.expect(a, rejected, "Interrupted", "broken off");

    // Spell Fist goes into the bolt that is being cast; the server ends the bolt after it (rathena spellfist.cpp).
    r.game.skills[2445] = {10, inf_self, 40, 0, 0, false};
    const std::string fist = R"({"skillId":2445,"level":10,"target":"self"})";
    r.game.me.attack_motion_ms = 400;
    a = r.go("cast_unit", bolt, "a bolt for the fist");
    r.game.push("_cast_started", {{"source", 1}, {"skillId", 19}, {"target", 100}, {"x", 0}, {"y", 0}, {"castMs", 1000}});
    r.game.me.casting = true;
    r.tick();
    r.refused("cast_unit", bolt, "Casting", "another bolt into the first");
    r.refused("cast_unit", R"({"skillId":45,"level":1,"target":"self"})", "Casting", "any other skill into it");
    const auto b = r.go("cast_unit", fist, "the fist into the bolt");
    r.sent("cast 2445:10 on 1", "at once, whatever the motion of the cast");
    r.game.push("_skill_used", {{"source", 1}, {"skillId", 2445}, {"target", 1}, {"ok", true}});
    r.game.push("_cast_stopped", {{"source", 1}, {"skillId", 0}});
    r.game.me.casting = false;
    r.tick();
    r.expect(b, confirmed, "", "the fist is ready");
    r.expect(a, rejected, "Interrupted", "and the bolt over");
    r.game.me.attack_motion_ms = 0;
    r.tick(1000);

    a = r.go("cast_unit", bolt, "without the ammunition it needs");
    r.game.push("_cast_started", {{"source", 1}, {"skillId", 19}, {"target", 100}, {"x", 0}, {"y", 0}, {"castMs", 300}});
    r.tick(400);
    r.game.push("_no_ammunition", {});
    r.tick();
    r.expect(a, rejected, "ServerRefused: no ammunition", "the cast was over, but nothing came of it");

    a = r.go("cast_unit", bolt, "refused by the server");
    r.game.push("_skill_failed", {{"skillId", 19}, {"cause", 4}, {"btype", 0}, {"itemId", 0}});
    r.tick();
    r.expect(a, rejected, "Cooldown", "the server's cause");

    a = r.go("cast_unit", bolt, "dropped silently");
    r.tick(1900);
    r.waiting(a, "it may still come");
    r.tick(200);
    r.expect(a, rejected, "Timeout", "the SP is still there: nothing was cast");
    a = r.go("cast_unit", bolt, "at one that is dying");
    r.tick();
    r.waiting(a, "the server may still answer");
    r.game.units["m1"].alive = false;
    r.tick();
    r.expect(a, rejected, "TargetLost", "it is dead: no answer will come");
    r.game.units["m1"].alive = true;
    a = r.go("cast_unit", bolt, "no answer, but SP went");
    r.game.me.sp = 80;
    r.tick(9000);
    r.waiting(a, "the host decides what is unknown");
    check(!r.runner.cancel(a), "too late to cancel a skill that was sent");
    r.waiting(a, "it stays open");
    ++r.game.me.moves;
    r.tick();
    r.expect(a, unknown, "MapChanged", "the map went first");

    (void)r.go("cast_unit", R"({"skillId":45,"level":3,"target":"m1"})", "a self skill");
    r.sent("cast 45:3 on 1", "a self skill always lands on the caster");
    r.tick(5000);

    r.game.approach = true;
    a = r.go("cast_ground", R"({"skillId":21,"level":1,"x":70,"y":50})", "a ground skill to walk up for");
    r.expect(a, pending, "Approaching", "not sent yet");
    r.refused("move_to", R"({"x":40,"y":50})", "Busy", "no second walk while it approaches");
    r.refused("cast_unit", bolt, "Busy", "no second skill while it approaches");
    check(r.runner.cancel(a), "an approach can be cancelled");
    r.expect(a, cancelled, "Cancelled", "so nothing was cast");
    r.sent("drop_approach", "the approach is dropped");

    a = r.go("cast_ground", R"({"skillId":21,"level":1,"x":70,"y":50})", "again");
    r.game.order_.ground_skill = false;
    ++r.game.order_.sent;
    r.tick();
    r.waiting(a, "sent on arriving");
    a = r.action("cast_ground", R"({"skillId":21,"level":1,"x":70,"y":50})");
    check(r.runner.start(a).verdict == Verdict::dispatched, "a third");
    r.game.order_.ground_skill = false;
    r.tick();
    r.expect(a, rejected, "OutOfRange", "it stopped short");
}

// rathena drops a skill inside the delay of an attack or a skill without a word.
void casting_after_an_attack() {
    using namespace ro::protocol;
    Rig r;
    r.game.me.attack_motion_ms = 300;
    r.game.units["m1"] = {UnitNow::Kind::monster, 100, 51, 50, true, true};
    r.game.skills[19] = {5, inf_attack, 20, 9, 0, false};
    const std::string bolt = R"({"skillId":19,"level":5,"target":"m1"})";
    const auto swing = [&] {
        r.game.push("_hit", {{"source", 1}, {"target", 100}, {"amount", 9}, {"miss", false}, {"skillId", 0}});
        r.tick();
    };
    const auto went_off = [&](const Action& a) {
        r.game.push("_hit", {{"source", 1}, {"target", 100}, {"amount", 9}, {"miss", false}, {"skillId", 19}});
        r.tick();
        r.expect(a, confirmed, "", "it went off");
    };

    (void)r.go("attack", R"({"target":"m1"})", "attack");
    swing();
    auto a = r.go("cast_unit", bolt, "a bolt right after a blow");
    r.sent("attack 100", "is held back");
    r.expect(a, pending, "Approaching", "not sent yet");
    r.tick(390);
    r.sent("attack 100", "the motion and the server's 100 ms are not over");
    r.tick(60);
    r.sent("cast 19:5 on 100", "then it is sent");
    r.waiting(a, "and waits for its answer");
    went_off(a);

    // A blow that comes after the request says that the server dropped it.
    r.tick(2000);
    a = r.go("cast_unit", bolt, "a bolt between two blows");
    const auto asked = r.game.sent.size();
    swing();
    check(r.game.sent.size() == asked, "not asked again at once");
    r.tick(450);
    check(r.game.sent.size() == asked + 1 && r.game.last() == "cast 19:5 on 100", "asked again after the blow", r.game.last());
    r.tick(400);
    check(r.game.sent.size() == asked + 1, "without a blow it is not asked again");
    went_off(a);

    // At the highest ASPD the next blow comes before the delay of the last one is over (rathena
    // unit_set_attackdelay), so the attack has to stop first.
    r.tick(2000);
    r.game.me.target = 100;
    r.game.me.attack_motion_ms = 70;
    swing();
    const auto fast = r.game.sent.size();
    a = r.go("cast_unit", bolt, "a bolt between fast blows");
    check(r.game.sent.size() == fast, "held back", r.game.last());
    r.tick(140);
    swing();
    r.sent("stop_attack", "another blow: the attack stops");
    r.tick(220);
    r.sent("cast 19:5 on 100", "and then the skill goes");
    went_off(a);
    r.game.me.attack_motion_ms = 300;

    // After a combo step the server says how long it takes no skill, and then takes one for 300 ms.
    r.tick(2000);
    swing();
    r.game.me.skill_from_ms = r.game.now + 700;
    r.tick();
    a = r.go("cast_unit", bolt, "the next step of a combo");
    const auto before = r.game.sent.size();
    r.tick(690);
    check(r.game.sent.size() == before, "too early for the next step");
    r.tick(60);
    check(r.game.sent.size() == before + 1 && r.game.last() == "cast 19:5 on 100", "in time for it", r.game.last());
    went_off(a);

    // The player's own order goes first.
    r.tick(2000);
    swing();
    a = r.go("cast_unit", bolt, "held back once more");
    r.game.walk({40, 50});
    r.tick(400);
    r.expect(a, cancelled, "Superseded", "the player walked away");
    r.sent("walk 40,50", "nothing was cast");
    r.game.me.walking = false;

    swing();
    a = r.go("cast_unit", bolt, "held back");
    check(r.runner.cancel(a), "it can be cancelled");
    r.tick(400);
    r.expect(a, cancelled, "Cancelled", "and is not cast");

    // The target dies while the cast is held back, or on its way to the server.
    swing();
    a = r.go("cast_unit", bolt, "at a dying monster");
    r.game.units["m1"].alive = false;
    r.tick();
    r.expect(a, rejected, "TargetLost", "dead before it was sent");
    r.game.units["m1"].alive = true;
    r.tick(2000);
    a = r.go("cast_unit", bolt, "at the next");
    r.game.units.erase("m1");
    r.tick();
    r.expect(a, rejected, "TargetLost", "no answer will come");
}

void teleporting() {
    Rig r;
    r.refused("teleport", R"({"choice":"random"})", "NotLearned", "without the skill");
    r.game.skills[26] = {1, ro::protocol::inf_self, 10, 0, 0, false};
    r.refused("teleport", R"({"choice":"save"})", "NotLearned", "the save point needs level 2");
    r.refused("teleport", R"({"choice":"home"})", "InvalidParams", "an unknown choice");
    r.refused("cast_unit", R"({"skillId":26,"level":1,"target":"self"})", "InvalidParams", "cast_unit would leave the menu open");
    r.game.skills[26].level = 2;
    auto a = r.go("teleport", R"({"choice":"save"})", "to the save point");
    r.sent("cast 26:2 on 1", "level 2 for the save point");
    check(r.runner.expects_map_change(), "a map change now is ours");
    r.game.warp = WarpMenuNow{{"Random", "prontera"}};
    r.tick();
    r.sent("warp 1", "the second place");
    r.waiting(a, "until the map changes");
    ++r.game.me.moves;
    r.tick();
    r.expect(a, confirmed, "", "there");
    check(!r.runner.expects_map_change(), "nothing more is expected");

    // Taken over between the cast and the menu: the menu is closed, not left behind.
    a = r.go("teleport", R"({"choice":"random"})", "to somewhere");
    r.runner.stop_automation(false);
    r.waiting(a, "the server may still ask");
    r.game.warp = WarpMenuNow{{"Random"}};
    r.tick();
    r.sent("warp cancel", "the menu is answered with cancel");
    r.expect(a, cancelled, "Cancelled", "no teleport");

    a = r.go("teleport", R"({"choice":"random"})", "while a blow stops us");
    r.sent("cast 26:1 on 1", "asked for");
    r.tick(300);
    auto casts = r.game.sent.size();
    r.waiting(a, "the menu may be on its way");
    r.tick(400);
    check(r.game.sent.size() == casts + 1, "asked for again, once");
    r.sent("cast 26:1 on 1", "the server had dropped it");
    r.game.warp = WarpMenuNow{{"Random"}};
    r.tick();
    r.sent("warp 0", "now it opened");
    ++r.game.me.moves;
    r.tick();
    r.expect(a, confirmed, "", "away");
    a = r.go("teleport", R"({"choice":"random"})", "right after a blow of ours");
    r.game.push("_skill_failed", {{"skillId", 26}, {"cause", 4}, {"btype", 0}, {"itemId", 0}});
    r.tick();
    r.waiting(a, "too soon is no refusal");
    casts = r.game.sent.size();
    r.tick(700);
    check(r.game.sent.size() == casts + 1, "asked for again");
    ++r.game.me.moves;
    r.tick();
    r.expect(a, confirmed, "", "away after all");
    a = r.go("teleport", R"({"choice":"random"})", "where no menu ever comes");
    for (int i = 0; i < 60; ++i) r.tick(100);
    r.expect(a, rejected, "ServerRefused: no menu came", "in the end it gives up");

    a = r.go("teleport", R"({"choice":"random"})", "on a map without teleport");
    r.game.push("_skill_failed", {{"skillId", 26}, {"cause", 0}, {"btype", 0}, {"itemId", 0}});
    r.tick();
    r.expect(a, rejected, "ServerRefused", "refused");
    r.game.warp = WarpMenuNow{{"Random"}};
    r.tick();
    r.sent("warp cancel", "a menu that comes anyway is closed");
    a = r.go("teleport", R"({"choice":"random"})", "on a map that lets nobody teleport");
    r.game.push("_teleport_barred", {});
    r.tick();
    r.expect(a, rejected, "ServerRefused: no teleport on this map", "told at once, not after waiting for a menu");
    r.tick(20000);
    r.game.warp = WarpMenuNow{{"Random"}};
    const auto count = r.game.sent.size();
    r.tick();
    check(r.game.sent.size() == count, "a menu the player asked for is theirs");
}

void picking_up() {
    Rig r;
    r.refused("pick_up", R"({"key":"i1"})", "TargetLost", "nothing lies there");
    r.game.floor["i1"] = {900, 501, 55, 50, 3, false, true};
    r.refused("pick_up", R"({"key":"i1"})", "Busy", "the server has the request already");
    r.game.floor["i1"].asked = false;
    r.game.me.weight = r.game.me.max_weight;
    r.refused("pick_up", R"({"key":"i1"})", "Overweight", "too heavy already");
    r.game.me.weight = r.game.me.max_weight - 100;
    r.game.weights[501] = 70;
    r.refused("pick_up", R"({"key":"i1"})", "Overweight", "three of them are too heavy");
    r.game.me.weight = 0;
    r.game.approach = true;
    auto a = r.go("pick_up", R"({"key":"i1"})", "pick up");
    r.expect(a, pending, "Approaching", "walking up");
    r.game.push("_pickup_ack", {{"result", 0}, {"index", 3}, {"itemId", 501}, {"amount", 3}, {"unit", 900}});
    r.tick();
    r.expect(a, pending, "Approaching", "an item that came before the request is another one");
    r.game.order_.pickup = 0;
    ++r.game.order_.sent;
    r.tick();
    r.waiting(a, "asked for");
    r.game.floor.erase("i1");
    r.tick(100);
    r.waiting(a, "it left the floor");
    r.game.push("_pickup_ack", {{"result", 0}, {"index", 3}, {"itemId", 501}, {"amount", 3}, {"unit", 900}});
    r.tick();
    r.expect(a, confirmed, "", "it is ours");
    check(r.runner.poll(a).result["delta"].as_number() == 3, "how many came");

    r.game.floor["i1"] = {901, 501, 55, 50, 1, false};
    r.game.approach = false;
    a = r.go("pick_up", R"({"key":"i1"})", "another");
    r.game.push("_pickup_ack", {{"result", 6}, {"index", 0}, {"itemId", 0}, {"amount", 0}, {"unit", 901}});
    r.tick();
    r.expect(a, rejected, "ServerRefused", "not ours to take yet");
    a = r.go("pick_up", R"({"key":"i1"})", "and once more");
    r.tick();
    r.game.floor.erase("i1");
    r.tick(400);
    r.waiting(a, "the answer may follow");
    r.tick(200);
    r.expect(a, rejected, "TargetLost", "somebody else took it");
    r.game.floor["i1"] = {902, 501, 55, 50, 1, true};
    r.refused("pick_up", R"({"key":"i1"})", "ServerRefused", "refused before");
}

void items() {
    using namespace ro::protocol;
    Rig r;
    auto potion = item(2, 501, it_healing, 10);
    r.game.bag_[2] = potion;
    r.game.names[501] = "Red Potion";
    r.refused("use_item", R"({"index":2,"itemId":502,"fingerprint":"x"})", "StaleFingerprint", "another item");
    r.refused("use_item", R"({"index":2,"itemId":501,"fingerprint":"0000000000000000"})", "StaleFingerprint", "a changed item");
    auto a = r.go("use_item", line(potion), "a potion");
    r.sent("use 2", "used");
    r.game.push("_item_use_ack", {{"index", 2}, {"itemId", 501}, {"ok", true}, {"left", 9}});
    r.tick();
    r.expect(a, confirmed, "", "the server says so");
    check(r.runner.poll(a).result["delta"].as_number() == -1 && r.runner.poll(a).result["left"].as_number() == 9, "what it cost");
    a = r.go("use_item", line(potion), "refused");
    r.game.push("_item_use_ack", {{"index", 2}, {"itemId", 501}, {"ok", false}, {"left", 0}});
    r.tick();
    r.expect(a, rejected, "ServerRefused", "refused by the server");
    a = r.go("use_item", line(potion), "no answer");
    r.tick(60000);
    r.waiting(a, "never settled by the clock");
    r.runner.attach(nullptr);
    r.expect(a, unknown, "SessionLost", "nobody knows whether it was used");
    r.runner.attach(&r.game);
    r.game.cooldowns[501] = 400;
    r.refused("use_item", line(potion), "Cooldown", "an item delay");

    // What casts a skill is aimed by whoever uses it: at a unit or at a cell, never both.
    const auto stone = item(3, 12385, it_usable, 5);
    r.game.bag_[3] = stone;
    r.game.names[12385] = "Rainbow Ruby";
    r.game.units["m1"] = {UnitNow::Kind::monster, 100, 53, 50, true, true};
    const auto aimed = [&](const std::string& more) {
        auto args = line(stone);
        args.insert(args.rfind('}'), "," + more);
        return args;
    };
    a = r.go("use_item", aimed(R"("target":"m1")"), "at a monster");
    r.sent("use 3 on 100", "aimed at it");
    r.game.push("_item_use_ack", {{"index", 3}, {"itemId", 12385}, {"ok", true}, {"left", 5}});
    r.tick();
    r.expect(a, confirmed, "", "it is taken when the spell is cast");
    a = r.go("use_item", aimed(R"("x":52,"y":51)"), "at a cell");
    r.sent("use 3 at 52,51", "aimed there");
    r.game.push("_item_use_ack", {{"index", 3}, {"itemId", 12385}, {"ok", true}, {"left", 5}});
    r.tick();
    r.expect(a, confirmed, "", "the same");
    r.refused("use_item", aimed(R"("target":"m9")"), "TargetLost", "nobody there");
    r.refused("use_item", aimed(R"("x":52)"), "InvalidParams", "half a cell");
    r.refused("use_item", aimed(R"("x":52,"y":51,"target":"m1")"), "InvalidParams", "both");

    const auto refuse_use = [&](Item i, const std::string& name, const std::string& what) {
        r.game.bag_[i.index] = i;
        r.game.names[i.item_id] = name;
        r.refused("use_item", line(i), "ProtectedItem", what);
    };
    refuse_use(item(5, 616, it_usable), "Old Card Album", "an album");
    refuse_use(item(6, 999001, it_usable), "Mystic Card Box", "a card box a server added");
    refuse_use(item(7, 999002, it_usable), "\xe5\x8d\xa1\xe7\x89\x87\xe5\x86\x8a", "the same in Chinese");
    refuse_use(item(8, 4001, it_card), "Poring Card", "a card");
    auto junk = item(9, 909, it_etc);
    r.game.bag_[9] = junk;
    r.refused("use_item", line(junk), "InvalidParams", "loot");

    auto sword = item(10, 1101, it_weapon);
    sword.equipment = true, sword.location = 2;
    r.game.bag_[10] = sword;
    a = r.go("equip", line(sword), "put it on");
    r.game.push("_wear_ack", {{"index", 10}, {"ok", true}, {"result", 0}});
    r.tick();
    r.expect(a, confirmed, "", "worn");
    a = r.go("equip", line(sword), "refused");
    r.game.push("_wear_ack", {{"index", 10}, {"ok", false}, {"result", 2}});
    r.tick();
    r.expect(a, rejected, "ServerRefused", "refused");
    r.refused("equip_ammo", line(sword), "InvalidParams", "a sword is no ammunition");
    r.no_op("unequip", line(sword), "not worn");
    sword.damaged = true;
    r.game.bag_[10] = sword;
    r.refused("equip", line(sword), "Damaged", "a broken one");
    sword.damaged = false, sword.bind_on_equip = 1;
    r.game.bag_[10] = sword;
    r.refused("equip", line(sword), "ProtectedItem", "it would bind");
    sword.bind_on_equip = 0, sword.wear_state = 2;
    r.game.bag_[10] = sword;
    r.no_op("equip", line(sword), "worn already");
    a = r.go("unequip", line(sword), "take it off");
    r.game.push("_unwear_ack", {{"index", 10}, {"ok", true}});
    r.tick();
    r.expect(a, confirmed, "", "off");
    auto arrow = item(11, 1750, it_ammo, 500);
    r.game.bag_[11] = arrow;
    r.refused("equip", line(arrow), "InvalidParams", "arrows have their own action");
    a = r.go("equip_ammo", line(arrow), "arrows");
    r.game.push("_ammo_ack", {{"index", 11}});
    r.tick();
    r.expect(a, confirmed, "", "arrows on");

    r.no_op("dismount", "{}", "not mounted");
    r.game.halter = true;
    r.refused("dismount", "{}", "Unsupported", "the packet would drop the cart instead");
    r.game.halter = false, r.game.mount = true;
    a = r.go("dismount", "{}", "dismount");
    r.game.mount = false;
    r.tick();
    r.expect(a, confirmed, "", "on foot");

    // The falcon and the cart only when all of it is to go: one request for the mount and the bird, another for the cart.
    r.game.bird = r.game.cart_.there = true;
    r.no_op("dismount", "{}", "a cart alone stays");
    a = r.go("dismount", R"({"all":true})", "everything off");
    r.tick();
    r.expect(a, Progress::waiting, "", "the bird is still there");
    r.game.bird = false;
    r.tick();
    r.expect(a, Progress::waiting, "", "now the cart was asked for");
    r.game.cart_.there = false;
    r.tick();
    r.expect(a, confirmed, "", "nothing left");
    r.no_op("dismount", R"({"all":true})", "nothing on");
}

void banking() {
    Rig r;
    r.game.me.zeny = 500;
    r.refused("bank_deposit", R"({"zeny":501})", "NotEnoughZeny", "more than we have");
    r.refused("bank_withdraw", R"({"zeny":1})", "NotReady", "nobody has asked for the balance");
    auto a = r.go("bank_look", "{}", "look");
    r.tick();
    r.expect(a, Progress::waiting, "", "no answer yet");
    r.game.bank_ = {true, 40, 0, 0, 1};
    r.tick();
    r.expect(a, confirmed, "", "the balance");
    r.refused("bank_withdraw", R"({"zeny":41})", "NotEnoughZeny", "more than is there");
    a = r.go("bank_deposit", R"({"zeny":500})", "all of it");
    r.game.bank_ = {true, 40, 0, 0, 2};
    r.tick();
    r.expect(a, Progress::waiting, "", "only the balance was told");
    r.game.bank_ = {true, 540, 1, 0, 2};
    r.tick();
    r.expect(a, confirmed, "", "in the bank");
    a = r.go("bank_withdraw", R"({"zeny":540})", "out again");
    r.game.bank_ = {true, 540, 2, 2, 2};
    r.tick();
    r.expect(a, Progress::rejected, "ServerRefused", "refused");
}

void identifying() {
    using namespace ro::protocol;
    Rig r;
    auto bow = item(12, 1705, it_weapon);
    bow.equipment = true, bow.identified = false;
    r.game.bag_[12] = bow;
    r.refused("identify", line(bow), "NotReady", "the magnifier comes first");
    r.no_op("pick_cancel", "{}", "no list is open");
    r.game.pick = ItemPickNow{"card", {12}};
    r.refused("identify", line(bow), "NotReady", "a list of another kind");
    r.game.pick = ItemPickNow{"identify", {13}};
    r.refused("identify", line(bow), "StaleStep", "the list came before the bow");
    r.game.pick = ItemPickNow{"identify", {12, 13}};
    r.refused("identify", R"({"index":12,"itemId":1705,"fingerprint":"0000000000000000"})", "StaleFingerprint", "a changed item");
    auto a = r.go("identify", line(bow), "a bow");
    r.sent("pick 12", "picked from the list");
    r.game.push("_identify_ack", {{"index", 13}, {"ok", true}});
    r.tick();
    r.waiting(a, "the answer for another thing");
    r.game.push("_identify_ack", {{"index", 12}, {"ok", true}});
    r.tick();
    r.expect(a, confirmed, "", "the server says so");
    r.game.pick = ItemPickNow{"identify", {12}};
    a = r.go("identify", line(bow), "refused");
    r.game.push("_identify_ack", {{"index", 12}, {"ok", false}});
    r.tick();
    r.expect(a, rejected, "ServerRefused", "it could not be made out");
    r.game.pick = ItemPickNow{"identify", {12}};
    a = r.go("identify", line(bow), "the map changes");
    ++r.game.me.moves;
    r.tick();
    r.expect(a, rejected, "MapChanged", "the server forgot the list");
    r.game.bag_[12].identified = true;
    r.game.pick = ItemPickNow{"identify", {12}};
    r.no_op("identify", line(r.game.bag_[12]), "known already");

    r.game.me.manual = true;
    check(r.runner.start(r.action("pick_cancel", "{}")).verdict == Verdict::done, "closing goes on beside the player's hands");
    r.sent("pick cancel", "the server is told, or it drops every other skill");
    r.game.me.manual = false;

    // The skill shows no cast; the list is its answer, and its SP goes then.
    r.game.skills[40] = {1, 4, 10};
    a = r.go("cast_unit", R"({"skillId":40,"level":1,"target":"self"})", "Item Appraisal");
    r.game.me.sp -= 10;
    r.tick();
    r.waiting(a, "no list yet");
    r.game.pick = ItemPickNow{"identify", {12}};
    r.tick();
    r.expect(a, confirmed, "", "the list is there");
}

// The lists of Arrow Crafting, of forging and brewing, and of cooking.
void making() {
    Rig r;
    r.game.bag_[5] = item(5, 990, 3, 4);
    r.refused("make", R"({"item":990})", "NotReady", "no list is open");
    r.no_op("make_cancel", "{}", "nor is there one to close");

    r.game.skills[147] = {1, 4, 10};
    auto a = r.go("cast_unit", R"({"skillId":147,"level":1,"target":"self"})", "Arrow Crafting");
    r.game.me.sp -= 10;
    r.tick();
    r.waiting(a, "no list yet");
    r.game.making = MakeNow{"arrow", {990}};
    r.tick();
    r.expect(a, confirmed, "", "the list is its answer");

    r.refused("make", R"({"item":991})", "StaleStep", "not in the list");
    a = r.go("make", R"({"item":990})", "red blood");
    r.sent("make 990", "picked from the list");
    r.tick();
    r.waiting(a, "the server says nothing about arrows, so the bag has to");
    r.game.bag_[5].amount = 3;
    r.tick();
    r.expect(a, confirmed, "", "one is gone");
    check(r.runner.poll(a).result["itemId"].as_number() == 990 && r.runner.poll(a).result["made"].as_bool(), "what came of it");

    // A list that was there before the skill says nothing about it.
    r.game.making = MakeNow{"arrow", {990}};
    a = r.go("cast_unit", R"({"skillId":147,"level":1,"target":"self"})", "with a list left open");
    r.tick();
    r.waiting(a, "the server drops it");
    r.game.me.manual = true;
    check(r.runner.start(r.action("make_cancel", "{}")).verdict == Verdict::done, "closing goes on beside the player's hands");
    r.sent("make cancel", "the server is told, or it drops every other skill");
    r.game.me.manual = false;

    r.game.making = MakeNow{"produce", {501, 502}};
    a = r.go("make", R"({"item":501})", "a potion");
    r.game.push("_make_ack", {{"itemId", 502}, {"ok", true}});
    r.tick();
    r.waiting(a, "the answer for another thing");
    r.game.push("_make_ack", {{"itemId", 501}, {"ok", true}});
    r.tick();
    r.expect(a, confirmed, "", "brewed");
    r.game.making = MakeNow{"cooking", {12041}};
    a = r.go("make", R"({"item":12041})", "a meal");
    r.game.push("_make_ack", {{"itemId", 12041}, {"ok", false}});
    r.tick();
    r.expect(a, confirmed, "", "done, and burnt");
    check(!r.runner.poll(a).result["made"].as_bool(true), "the materials are gone all the same");

    r.game.making = MakeNow{"arrow", {990}};
    a = r.go("make", R"({"item":990})", "the map changes");
    ++r.game.me.moves;
    r.tick();
    r.expect(a, rejected, "MapChanged", "the server forgot the list");
    r.game.making = MakeNow{"arrow", {990}};
    r.game.me.dead = true;
    r.refused("make", R"({"item":990})", "Dead", "nobody makes arrows then");
}

void navigation() {
    Rig r;
    r.game.route = false;
    r.refused("navigate", R"({"map":"izlude","x":0,"y":0})", "NoPath", "no free route");
    r.refused("navigate", R"({"map":"izlude","x":-1,"y":-1})", "InvalidParams", "0, 0 is anywhere, as the host has it (plugin_actions.cpp)");
    r.game.route = true;
    const auto paid = r.action("navigate", R"({"map":"izlude","x":0,"y":0,"maxZeny":600})");
    check(r.runner.price_of(paid).known && r.runner.price_of(paid).zeny == 600, "the price is its limit");
    auto a = r.go("navigate", R"({"map":"izlude","x":0,"y":0})", "somewhere on the map");
    r.sent("navigate izlude 0", "no zeny unless allowed");
    check(r.runner.navigating() && r.runner.expects_map_change(), "under way");
    r.refused("move_to", R"({"x":51,"y":50})", "Busy", "no walk of its own meanwhile");
    r.game.me.zeny -= 600;
    r.game.nav = {NavNow::End::arrived, false, {}};
    r.tick();
    r.expect(a, confirmed, "", "arrived");
    check(r.runner.poll(a).result["spent"].as_number() == 600, "what it cost");
    a = r.go("navigate", R"({"map":"izlude","x":1,"y":1})", "again");
    r.game.nav = {NavNow::End::budget, false, "800"};
    r.tick();
    r.expect(a, rejected, "BudgetExceeded: 800", "too expensive on the way");
    a = r.go("navigate", R"({"map":"izlude","x":1,"y":1})", "again");
    const auto b = r.go("navigate", R"({"map":"geffen","x":1,"y":1})", "elsewhere");
    r.expect(a, cancelled, "Superseded", "the new trip replaces it");
    r.runner.stop_automation(false);
    check(!r.game.nav.active, "taking over ends the trip");
    r.expect(b, cancelled, "Cancelled", "and its ticket");
    a = r.go("navigate", R"({"map":"izlude","x":1,"y":1})", "again");
    check(r.runner.start(r.action("cancel_navigation", "{}")).verdict == Verdict::done, "cancel_navigation is done at once");
    r.expect(a, cancelled, "Superseded", "the trip is over");
    r.no_op("cancel_navigation", "{}", "nothing to cancel");
    r.game.nav = {NavNow::End::none, true, {}};
    r.refused("navigate", R"({"map":"izlude","x":1,"y":1})", "Busy", "the player's own GPS is not taken over");
}

void dialogs() {
    using Kind = DialogNow::Kind;
    Rig r;
    r.game.units["n1"] = {UnitNow::Kind::npc, 200, 55, 50, true, false};
    r.game.units["n2"] = {UnitNow::Kind::npc, 201, 90, 50, true, false};
    r.refused("dialog_talk", R"({"target":"n2"})", "OutOfRange", "too far to talk");
    auto a = r.go("dialog_talk", R"({"target":"n1"})", "talk");
    r.game.dialog_ = {Kind::next, true, 200, 5, {}, {}, "Hi"};
    r.tick();
    r.expect(a, confirmed, "", "the NPC answered");
    r.refused("dialog_talk", R"({"target":"n1"})", "Busy", "already talking");
    r.refused("dialog_next", R"({"step":4})", "StaleStep", "an old page");
    r.refused("dialog_choose", R"({"step":5,"option":0,"text":"Yes"})", "StaleStep", "no menu here");
    a = r.go("dialog_next", R"({"step":5})", "next");
    r.game.dialog_ = {Kind::waiting, true, 200, 6, {}, {}, ""};
    r.tick();
    r.waiting(a, "the NPC is still writing");
    r.game.dialog_ = {Kind::menu, true, 200, 7, {"\xe6\x98\xaf", "No"}, {"Yes", "No"}, ""};
    r.tick();
    r.expect(a, confirmed, "", "the next page");
    r.refused("dialog_choose", R"({"step":7,"option":0,"text":"No"})", "StaleStep", "the text must match the number");
    r.refused("dialog_choose", R"({"step":7,"option":2,"text":"No"})", "InvalidParams", "no such option");
    (void)r.go("dialog_choose", R"({"step":7,"option":1,"text":"No"})", "as shown");
    (void)r.go("dialog_choose", R"({"step":7,"option":0,"text":"Yes"})", "as the server sent it");
    r.sent("choose 0", "the choice");
    r.game.dialog_ = {Kind::number, true, 200, 8, {}, {}, ""};
    r.refused("dialog_close", R"({"step":7})", "StaleStep", "an old step");
    (void)r.go("dialog_number", R"({"step":8,"value":12})", "a number");
    r.game.dialog_ = {Kind::close, true, 200, 9, {}, {}, ""};
    r.tick();
    a = r.go("dialog_close", R"({"step":9})", "close");
    r.tick();
    r.waiting(a, "a script may take its fee after the window");
    r.tick(600);
    r.expect(a, confirmed, "", "closed");
    check(r.runner.poll(a).result["spent"].as_number() == 0, "free");

    // Fees nobody named: what went is what the player's cap is counted with.
    const auto fee = [&](std::int64_t zeny, const std::string& what) {
        r.game.me.zeny -= zeny;
        r.tick();
        r.expect(a, confirmed, "", what);
        check(r.runner.poll(a).result["spent"].as_number() == double(zeny), what + ": the fee",
              std::to_string(r.runner.poll(a).result["spent"].as_number()));
    };
    r.game.me.zeny = 5000;
    r.game.dialog_ = {Kind::menu, true, 200, 10, {"Yes"}, {"Yes"}, ""};
    a = r.go("dialog_choose", R"({"step":10,"option":0,"text":"Yes"})", "an answer that costs");
    r.game.dialog_ = {Kind::next, true, 200, 11, {}, {}, ""};
    fee(1200, "a page after paying");
    a = r.go("dialog_next", R"({"step":11})", "a page that costs");
    ++r.game.me.moves;
    r.game.dialog_ = {};
    fee(600, "a paid warp");
    r.game.dialog_ = {Kind::number, true, 200, 12, {}, {}, ""};
    a = r.go("dialog_number", R"({"step":12,"value":3})", "a number that costs");
    r.game.dialog_ = {Kind::close, true, 200, 13, {}, {}, ""};
    fee(300, "a donation");
    a = r.go("dialog_close", R"({"step":13})", "close, then the fee");
    r.game.dialog_ = {};
    r.tick();
    r.waiting(a, "nothing taken yet");
    fee(50, "a fee after the window");

    // A smith may open the refining window without a word, or right behind the last page (close2; refineui).
    a = r.go("dialog_talk", R"({"target":"n1"})", "talk to a smith");
    r.game.refine_.open = true;
    r.tick();
    r.expect(a, confirmed, "", "the refining window is the answer");
    r.game.refine_ = {};
    r.game.dialog_ = {Kind::close, true, 200, 14, {}, {}, ""};
    a = r.go("dialog_close", R"({"step":14})", "close the smith's page");
    r.game.refine_.open = true;
    r.tick();
    r.expect(a, confirmed, "", "no fee is waited for once the window is there");
}

void rooms() {
    Rig r;
    r.game.rooms = {{77, {77, false}}, {78, {78, true}}};
    r.refused("room_enter", R"({"room":78})", "ServerRefused", "a password");
    r.refused("room_enter", R"({"room":79})", "TargetLost", "a player's, or none");
    r.no_op("room_leave", "{}", "in no room");
    auto a = r.go("room_enter", R"({"room":77})", "from afar");
    r.sent("room 77", "its room");
    r.tick();
    r.waiting(a, "until the server says so");
    r.game.push("_room_refused", {{"result", 0}});
    r.tick();
    r.expect(a, rejected, "ServerRefused", "full");
    a = r.go("room_enter", R"({"room":77})", "again");
    r.game.me.room = 77;
    r.tick();
    r.expect(a, confirmed, "", "inside");
    r.no_op("room_enter", R"({"room":77})", "inside already");
    r.refused("move_to", R"({"x":60,"y":50})", "Busy", "nobody walks in a chat room");
    a = r.go("room_leave", "{}", "leave");
    r.sent("leave room", "leave");
    r.game.me.room = 0;
    r.tick();
    r.expect(a, confirmed, "", "outside");
    a = r.go("room_enter", R"({"room":77})", "the last one the room waited for");
    ++r.game.me.moves;
    r.tick();
    r.expect(a, confirmed, "", "taken off at once");
}

void parties() {
    Rig r;
    r.refused("party_create", R"({"name":"Team"})", "NotLearned", "a novice who cannot do it yet");
    r.game.skills[1].level = 6;
    r.refused("party_create", R"({"name":"Team"})", "NotLearned", "one level is missing");
    r.game.skills[1].level = 7;
    r.refused("party_create", R"({"name":"012345678901234567890123"})", "InvalidParams", "24 bytes");
    r.refused("party_share", R"({"exp":"even"})", "NotInParty", "nothing to share");
    r.refused("party_invite", R"({"name":"Mate"})", "NotInParty", "nothing to join");
    auto a = r.go("party_create", R"({"name":"Team"})", "found one");
    r.sent("party Team", "its name");
    r.tick();
    r.waiting(a, "until the server says so");
    r.game.push("_party_made", {{"result", 1}});
    r.tick();
    r.expect(a, rejected, "NameTaken", "somebody else has that name");
    a = r.go("party_create", R"({"name":"Team"})", "again");
    r.game.push("_party_made", {{"result", 0}});
    r.tick();
    r.expect(a, confirmed, "", "made");
    a = r.go("party_create", R"({"name":"Team"})", "a server that wants another basic skill");
    r.game.push("_skill_failed", {{"skillId", 1}, {"cause", 0}});
    r.tick();
    r.expect(a, rejected, "NotLearned", "too low for the server");

    r.game.party_ = {"Team", false, 0, {"Me", "Boss"}, {}};
    r.no_op("party_create", R"({"name":"Team"})", "in it already");
    r.refused("party_create", R"({"name":"Other"})", "InParty", "one at a time");
    r.refused("party_invite", R"({"name":"Mate"})", "NotPartyLeader", "a member asks nobody");
    r.refused("party_share", R"({"exp":"even"})", "NotPartyLeader", "a member shares nothing out");
    r.game.party_.leader = true;
    r.refused("party_share", R"({"exp":"all"})", "InvalidParams", "a word nobody knows");
    a = r.go("party_share", R"({"exp":"even"})", "share");
    r.sent("share evenly", "the option");
    r.game.push("_party_options", {{"exp", 2}});
    r.tick();
    r.expect(a, rejected, "LevelsTooFar", "more than 15 levels apart");
    a = r.go("party_share", R"({"exp":"even"})", "share again");
    r.game.push("_party_options", {{"exp", 1}});
    r.game.party_.exp = 1;
    r.tick();
    r.expect(a, confirmed, "", "shared");
    r.no_op("party_share", R"({"exp":"even"})", "shared already");
    r.refused("party_share", R"({"exp":"even","items":"mine"})", "InvalidParams", "another word nobody knows");
    a = r.go("party_share", R"({"exp":"even","items":"even"})", "share what lies there");
    r.sent("share evenly, items too", "all options");
    r.game.push("_party_options", {{"exp", 1}});
    r.game.party_.items = 1;
    r.tick();
    r.expect(a, confirmed, "", "items are shared");
    r.no_op("party_share", R"({"exp":"even","items":"even"})", "both shared already");
    r.refused("party_leave", R"({"party":"Other"})", "StaleStep", "not the one that was meant");
    a = r.go("party_leave", R"({"party":"Team"})", "leave");
    r.sent("leave party", "leaving");
    const auto before_leaving = r.game.party_;
    r.game.party_ = {};
    r.tick();
    r.expect(a, confirmed, "", "in no party");
    r.no_op("party_leave", R"({"party":"Team"})", "in none");
    r.game.party_ = before_leaving;

    r.no_op("party_invite", R"({"name":"Boss"})", "is in it");
    a = r.go("party_invite", R"({"name":"Mate"})", "ask");
    r.sent("invite Mate", "by name");
    r.refused("party_invite", R"({"name":"Third"})", "Busy", "one after the other");
    r.game.push("_party_answer", {{"name", "Somebody"}, {"result", 1}});
    r.tick();
    r.waiting(a, "an answer the player's own invitation got");
    r.game.push("_party_answer", {{"name", "Mate"}, {"result", 2}});
    r.tick();
    r.expect(a, confirmed, "", "joins");
    for (const auto& [result, code] : std::vector<std::pair<int, std::string>>{
             {0, "InParty"}, {1, "Declined"}, {3, "PartyFull"}, {4, "ServerRefused"}, {5, "Declined"}, {8, "ServerRefused"}}) {
        a = r.go("party_invite", R"({"name":"Mate"})", "ask");
        r.game.push("_party_answer", {{"name", "Mate"}, {"result", result}});
        r.tick();
        r.expect(a, rejected, code, "refused with " + std::to_string(result));
    }
    a = r.go("party_invite", R"({"name":"Mate"})", "ask somebody who is not there");
    r.game.push("_party_answer", {{"name", ""}, {"result", 7}});
    r.tick();
    r.expect(a, rejected, "Offline", "an answer without a name");
    a = r.go("party_invite", R"({"name":"Mate"})", "ask");
    check(r.runner.cancel(a), "nobody waits for ever");
    a = r.go("party_invite", R"({"name":"Mate"})", "ask again");
    r.game.party_.members.push_back("Mate");
    r.tick();
    r.expect(a, confirmed, "", "seen in the list");

    r.game.party_ = {};
    r.refused("party_answer", R"({"party":"Team","accept":true})", "StaleStep", "nobody asked");
    r.game.party_.invitation = "Other";
    r.refused("party_answer", R"({"party":"Team","accept":true})", "StaleStep", "another party asks");
    r.game.party_.invitation = "Team";
    a = r.go("party_answer", R"({"party":"Team","accept":true})", "join");
    r.sent("join", "yes");
    r.tick();
    r.waiting(a, "until the list comes");
    r.game.party_.name = "Team";
    r.tick();
    r.expect(a, confirmed, "", "in it");
    r.game.party_.invitation = "Other";
    r.refused("party_answer", R"({"party":"Other","accept":true})", "InParty", "one at a time");
    const auto no = r.action("party_answer", R"({"party":"Other","accept":false})");
    check(r.runner.start(no).verdict == Verdict::done, "nobody tells anything about a no");
    r.sent("decline", "no");
}

void trading() {
    using namespace ro::protocol;
    Rig r;
    const std::string buy = R"({"shopKey":"s1","revision":3,"items":[{"itemId":501,"amount":10,"unitPrice":48}],"maxTotal":480})";
    r.refused("shop_buy", buy, "StaleStep", "no shop");
    r.game.shop_ = {true, "s1", "choose", 3, {}, {}};
    auto a = r.go("shop_open", R"({"shopKey":"s1","mode":"buy"})", "open the list");
    r.game.shop_.mode = "buy";
    r.game.shop_.buy = {{501, 48}, {502, 200}};
    r.tick();
    r.expect(a, confirmed, "", "the list is there");
    r.no_op("shop_open", R"({"shopKey":"s1","mode":"buy"})", "open already");
    r.refused("shop_buy", R"({"shopKey":"s2","revision":3,"items":[{"itemId":501,"amount":1,"unitPrice":48}],"maxTotal":48})",
              "StaleStep", "another shop");
    r.refused("shop_buy", R"({"shopKey":"s1","revision":2,"items":[{"itemId":501,"amount":1,"unitPrice":48}],"maxTotal":48})",
              "StaleStep", "an old list");
    r.refused("shop_buy", R"({"shopKey":"s1","revision":3,"items":[{"itemId":501,"amount":1,"unitPrice":40}],"maxTotal":48})",
              "BudgetExceeded", "dearer than quoted");
    r.refused("shop_buy", R"({"shopKey":"s1","revision":3,"items":[{"itemId":501,"amount":10,"unitPrice":48}],"maxTotal":479})",
              "BudgetExceeded", "over the limit");
    r.game.me.zeny = 479;
    r.refused("shop_buy", buy, "NotEnoughZeny", "too poor");
    r.game.me.zeny = 1000;
    check(r.runner.price_of(r.action("shop_buy", buy)).zeny == 480, "the price from the shop's own list");
    a = r.go("shop_buy", buy, "buy");
    r.sent("buy 501x10", "the order");
    r.refused("shop_buy", buy, "Busy", "one order at a time");
    check(!r.runner.cancel(a), "an order cannot be taken back");
    r.game.me.zeny -= 480;
    r.game.bag_[2] = item(2, 501, it_healing, 10);
    r.game.push("_buy_result", {{"code", 0}});
    r.tick();
    r.expect(a, confirmed, "", "bought");
    check(r.runner.poll(a).result["spent"].as_number() == 480 && r.runner.poll(a).result["delta"].as_number() == 10, "for how much");
    r.game.me.zeny = 1000;
    a = r.go("shop_buy", buy, "refused");
    r.game.push("_buy_result", {{"code", 2}});
    r.tick();
    r.expect(a, rejected, "Overweight", "the server's reason");

    r.game.shop_.mode = "sell";
    const auto sell = [](const Item& i, int n) {
        return R"({"shopKey":"s1","revision":3,"items":[)" + line(i, n) + "]}";
    };
    const auto junk = item(9, 909, it_etc, 20);
    r.game.bag_[9] = junk;
    r.game.shop_.sell = {{9, 3}};
    r.refused("shop_sell", sell(junk, 5), "ProtectedItem", "nothing is known about it");
    r.game.names[909] = "Jellopy";
    r.game.quest = {909};
    r.refused("shop_sell", sell(junk, 5), "ProtectedItem", "a quest needs it");
    r.game.quest.clear();
    r.refused("shop_sell", sell(junk, 21), "StaleFingerprint", "more than there are");
    a = r.go("shop_sell", sell(junk, 5), "sell");
    r.game.me.zeny += 15;
    r.game.push("_sell_result", {{"code", 0}});
    r.tick();
    r.expect(a, confirmed, "", "sold");
    check(r.runner.poll(a).result["earned"].as_number() == 15, "for how much");

    r.game.names[1101] = "Sword";
    r.game.shop_.sell[10] = 50;
    const auto keep = [&](const char* what, auto change) {
        auto i = item(10, 1101, it_weapon);
        i.equipment = true, i.location = 2;
        change(i);
        r.game.bag_[10] = i;
        r.refused("shop_sell", sell(i, 1), "ProtectedItem", what);
    };
    keep("worn", [](Item& i) { i.wear_state = 2; });
    keep("refined", [](Item& i) { i.refine = 1; });
    keep("with a card", [](Item& i) { i.cards[2] = 4001; });
    keep("bound", [](Item& i) { i.bind_on_equip = 2; });
    keep("with a random option", [](Item& i) { i.option_count = 1; });
    keep("refined, not identified", [](Item& i) { i.identified = false, i.refine = 1; });
    keep("graded", [](Item& i) { i.grade = 1; });
    keep("rented", [](Item& i) { i.expire_time = 1; });
    keep("a favourite", [](Item& i) { i.favorite = true; });
    // Gear drops unidentified, and a shop takes it. Other things that are not identified are none of a plugin's business.
    auto found = item(10, 1101, it_weapon);
    found.equipment = true, found.location = 2, found.identified = false;
    r.game.bag_[10] = found;
    a = r.go("shop_sell", sell(found, 1), "sell");
    r.game.me.zeny += 25;
    r.game.push("_sell_result", {{"code", 0}});
    r.tick();
    r.expect(a, confirmed, "", "plain gear, not identified");
    // A potion that we have made has our name on it, and may go; that of somebody else may not.
    auto potion = item(10, 504, it_healing, 3);
    potion.cards = {0x00fe, 0, 0x49f1, 0x0002};
    r.game.names[504] = "White Potion";
    r.game.bag_[10] = potion;
    r.refused("shop_sell", sell(potion, 3), "ProtectedItem", "nobody knows who we are");
    r.game.me.char_id = 0x000349f1;
    r.refused("shop_sell", sell(potion, 3), "ProtectedItem", "made by somebody else");
    r.game.me.char_id = 0x000249f1;
    a = r.go("shop_sell", sell(potion, 3), "sell");
    r.game.me.zeny += 1800;
    r.game.push("_sell_result", {{"code", 0}});
    r.tick();
    r.expect(a, confirmed, "", "our own potions");
    keep("made by us, but no potion", [](Item& i) { i.cards = {0x00fe, 0, 0x49f1, 0x0002}; });
    keep("forged by us", [](Item& i) { i.cards = {0x00ff, 0, 0x49f1, 0x0002}; });
    auto unknown = junk;
    unknown.identified = false;
    r.game.bag_[9] = unknown;
    r.refused("shop_sell", sell(unknown, 1), "ProtectedItem", "not identified and no gear");
    check(r.runner.start(r.action("shop_close", "{}")).verdict == Verdict::done, "closing is done at once");
}

// A smith's window: what the server would drop without a word is refused, and a try is settled once the client shows it.
void refining() {
    using namespace ro::protocol;
    Rig r;
    constexpr int oridecon = 984, blessing = 6635;
    auto knife = item(7, 1201, it_weapon);
    knife.equipment = true, knife.location = 2, knife.refine = 7;
    r.game.bag_[7] = knife;
    const auto put = [&] { return line(r.game.bag_[7]); };
    const auto attempt = [&](const std::string& more = R"("maxTotal":2000)", int material = 984) {
        return put().substr(0, put().size() - 1) + ",\"material\":" + std::to_string(material) + "," + more + "}";
    };
    r.refused("refine_put", put(), "NotReady", "no window");
    r.refused("refine_do", attempt(), "NotReady", "no window to refine in");
    r.no_op("refine_close", "{}", "nothing to close");
    r.game.refine_.open = true;
    r.refused("move_to", R"({"x":51,"y":50})", "Busy", "the server lets nobody walk meanwhile");
    r.refused("equip", put(), "Busy", "nor change clothes");
    r.refused("navigate", R"({"map":"geffen","x":1,"y":2})", "Busy", "nor travel");

    const auto unfit = [&](const char* code, const char* what, auto change) {
        change(r.game.bag_[7]);
        r.refused("refine_put", put(), code, what);
        r.game.bag_[7] = knife;
    };
    unfit("NotReady: it is worn", "worn", [](Item& i) { i.wear_state = 2; });
    unfit("NotReady: it is not identified", "not identified", [](Item& i) { i.identified = false; });
    unfit("InvalidTarget", "a potion", [](Item& i) { i.type = it_healing; });
    unfit("InvalidTarget", "a pet's egg", [](Item& i) { i.type = it_armor, i.cards[0] = 0x100; });
    unfit("Damaged", "damaged", [](Item& i) { i.damaged = true; });
    unfit("ProtectedItem: a favourite", "a favourite", [](Item& i) { i.favorite = true; });

    auto a = r.go("refine_put", put(), "put it in");
    r.sent("refine put 7", "asked for its materials");
    r.refused("refine_put", put(), "Busy", "one at a time");
    r.tick();
    r.waiting(a, "no list yet");
    auto& window = r.game.refine_;
    const auto list = [&](int fee = 2000) {
        window.index = std::uint16_t(7), window.materials = {{oridecon, fee}}, window.blessing = 1, window.cannot_refine = false;
        ++window.lists;
    };
    list();
    r.tick();
    r.expect(a, confirmed, "", "the list came");
    r.no_op("refine_put", put(), "in it already");

    r.refused("refine_do", attempt(R"("maxTotal":2000)", 985), "StaleStep", "a material that is not offered");
    r.refused("refine_do", attempt(), "MissingItem: item 984", "none of it");
    r.game.bag_[8] = item(8, oridecon, it_etc, 3);
    r.refused("refine_do", attempt(R"("maxTotal":1999)"), "BudgetExceeded", "dearer than allowed");
    r.refused("refine_do", attempt(R"("maxTotal":2000,"blessing":true)"), "MissingItem: item 6635", "no blessing");
    window.blessing = 0;
    r.refused("refine_do", attempt(R"("maxTotal":2000,"blessing":true)"), "InvalidTarget", "none may be used at this level");
    window.blessing = 2;
    r.game.me.zeny = 1999;
    r.refused("refine_do", attempt(), "NotEnoughZeny", "too poor");
    r.game.me.zeny = 10000;
    window.index = std::uint16_t(9);
    r.refused("refine_do", attempt(), "StaleStep", "another thing lies in it");
    window.index = std::uint16_t(7);
    r.game.bag_[7].favorite = true; // the player may have put it in, or marked it since
    r.refused("refine_do", attempt(), "ProtectedItem: a favourite", "a favourite in the window");
    r.game.bag_[7].favorite = false;
    r.game.bag_[8].favorite = true;
    r.refused("refine_do", attempt(), "ProtectedItem: it might take slot 8", "a favourite heap of the metal");
    r.game.bag_[8].favorite = false;
    r.game.bag_[9] = item(9, blessing, it_etc, 2);
    r.game.bag_[9].favorite = true;
    r.refused("refine_do", attempt(R"("maxTotal":2000,"blessing":true)"), "ProtectedItem: it might take slot 9", "favourite blessings");
    check(r.runner.check(r.action("refine_do", attempt())).verdict != Verdict::refused, "without them it goes on");
    r.game.bag_.erase(9);
    auto quote = r.runner.price_of(r.action("refine_do", attempt()));
    check(quote.known && quote.zeny == 2000, "the fee from the list");
    check(!r.runner.price_of(r.action("refine_do", attempt(R"("maxTotal":2000)", 985))).known, "no fee for what is not offered");

    // Success: settled with the new list, so that the next try is planned with what is true by then.
    a = r.go("refine_do", attempt(), "refine");
    r.sent("refine 7 with 984", "without a blessing");
    r.refused("refine_do", attempt(), "Busy", "one try at a time");
    check(!r.runner.cancel(a), "a try cannot be taken back");
    r.game.me.zeny -= 2000;
    r.game.push("_refine_ack", {{"index", 9}, {"result", 1}, {"refine", 0}});
    r.tick();
    r.waiting(a, "somebody else's thing");
    r.game.push("_refine_ack", {{"index", 7}, {"result", 0}, {"refine", 8}});
    r.game.bag_[7].refine = 8;
    r.tick();
    r.waiting(a, "the new list is still to come");
    list();
    r.tick();
    r.expect(a, confirmed, "", "refined");
    auto result = r.runner.poll(a).result;
    check(result["result"].as_string() == "success" && result["refine"].as_number() == 8 && result["spent"].as_number() == 2000, "how it ended", result.dump());

    const auto end = [&](int code, int refine, const char* word, const std::string& args) {
        const auto ticket = r.go("refine_do", args, word);
        r.game.me.zeny -= 2000;
        r.game.push("_refine_ack", {{"index", 7}, {"result", code}, {"refine", refine}});
        if (code == 1) r.game.bag_.erase(7);
        else list();
        r.tick();
        r.expect(ticket, confirmed, "", word); // the server answered: that is what the ticket was for
        const auto said = r.runner.poll(ticket).result;
        check(said["result"].as_string() == word && said["spent"].as_number() == 2000, word, said.dump());
        check(code == 1 ? said["refine"].is_null() : said["refine"].as_number() == refine, "its level then", said.dump());
        r.game.me.zeny = 10000;
    };
    r.game.bag_[9] = item(9, blessing, it_etc, 2);
    end(3, 8, "failed", attempt(R"("maxTotal":2000,"blessing":true)"));
    r.sent("refine 7 with 984 and blessings 1", "as many as the list asks for");
    end(2, 7, "downgraded", attempt());
    r.game.bag_[7].refine = 7;
    end(1, 0, "broken", attempt());

    // The fee could not be paid after all; and no answer at all.
    r.game.bag_[7] = knife;
    a = r.go("refine_do", attempt(), "too poor by now");
    r.game.push("_buy_result", {{"code", 1}});
    r.tick();
    r.expect(a, rejected, "NotEnoughZeny", "the server says so");
    a = r.go("refine_do", attempt(), "no answer");
    r.tick(60000);
    r.waiting(a, "never settled by the clock");
    ++r.game.me.moves;
    window = {};
    r.tick();
    r.expect(a, unknown, "MapChanged", "the map changed: nobody knows");

    // The last level: an empty list.
    window.open = true;
    a = r.go("refine_put", put(), "put it in");
    window.cannot_refine = true;
    ++window.lists;
    r.tick();
    r.expect(a, rejected, "InvalidTarget", "cannot be refined any further");
    a = r.go("refine_put", put(), "put it in");
    window.open = false;
    r.tick();
    r.expect(a, rejected, "NotReady", "somebody closed the window");
    window.open = true;
    r.game.me.manual = true;
    check(r.runner.start(r.action("refine_close", "{}")).verdict == Verdict::done, "closing is done at once, whoever steers");
    r.sent("refine close", "closed");
}

void inserting_cards() {
    using namespace ro::protocol;
    Rig r;
    auto shirt = item(7, 2302, it_armor);
    shirt.equipment = true, shirt.location = equip::armor;
    auto card = item(8, 4003, it_card);
    card.location = equip::armor;
    r.game.bag_[7] = shirt, r.game.bag_[8] = card;
    r.game.slots[2302] = 1;
    const auto order = [&](int index = 8, int id = 4003) {
        const auto gear = line(r.game.bag_[7]);
        return gear.substr(0, gear.size() - 1) + ",\"cardIndex\":" + std::to_string(index) + ",\"cardItemId\":" + std::to_string(id) + "}";
    };
    const auto unfit = [&](const char* code, const char* what, auto change) {
        change(r.game.bag_[7], r.game.bag_[8]);
        r.refused("card_insert", order(), code, what);
        r.game.bag_[7] = shirt, r.game.bag_[8] = card;
    };
    unfit("NotReady: it is worn", "worn", [](Item& gear, Item&) { gear.wear_state = 16; });
    unfit("NotReady: it is not identified", "not identified", [](Item& gear, Item&) { gear.identified = false; });
    unfit("InvalidTarget: no free slot", "full", [](Item& gear, Item&) { gear.cards[0] = 4001; });
    unfit("InvalidTarget: no free slot", "forged", [](Item& gear, Item&) { gear.cards[0] = 0xff; });
    unfit("InvalidTarget: the card does not go there", "a card for weapons", [](Item&, Item& c) { c.location = equip::hand_r; });
    unfit("InvalidTarget: not a weapon or armour", "not a thing to wear", [](Item& gear, Item&) { gear.type = it_etc; });
    unfit("StaleFingerprint", "no card", [](Item&, Item& c) { c.type = it_etc; });
    unfit("ProtectedItem: a favourite", "a favourite to put it in", [](Item& gear, Item&) { gear.favorite = true; });
    unfit("ProtectedItem: a favourite", "a favourite card", [](Item&, Item& c) { c.favorite = true; });
    r.refused("card_insert", order(9), "StaleFingerprint", "a slot with nothing in it");
    r.refused("card_insert", order(8, 4004), "StaleFingerprint", "another card");

    auto a = r.go("card_insert", order(), "insert");
    r.sent("card 8 into 7", "sent at once");
    r.game.push("_card_ack", {{"index", 7}, {"cardIndex", 8}, {"ok", true}});
    r.tick();
    r.expect(a, confirmed, "", "it is in");
    r.game.bag_[8].location = 0; // picked up a moment ago
    a = r.go("card_insert", order(), "a card nobody knows the place of");
    r.game.push("_card_ack", {{"index", 7}, {"cardIndex", 8}, {"ok", false}});
    r.tick();
    r.expect(a, rejected, "ServerRefused", "the server's to say");
    r.game.slots.clear();
    (void)r.go("card_insert", order(), "without a table of slots the server decides");

    // Two sides, and a weapon for the left hand.
    auto ring = item(1, 2601, it_armor), dagger = item(2, 1201, it_weapon), any = item(3, 4027, it_card);
    ring.location = equip::acc_l, dagger.location = equip::hand_r | equip::hand_l;
    any.location = equip::acc_l | equip::acc_r;
    check(card_fits(ring, any), "a card for either accessory");
    any.location = equip::acc_r;
    ring.location = equip::acc_l | equip::acc_r;
    check(!card_fits(ring, any), "a card for the right one only");
    any.location = equip::hand_l;
    check(!card_fits(dagger, any), "a shield's card");
    any.location = equip::hand_r;
    check(card_fits(dagger, any), "a weapon's card");
}

void bartering() {
    using namespace ro::protocol;
    Rig r;
    constexpr int stone = 756, oridecon = 984;
    r.game.weights = {{stone, 200}, {oridecon, 200}, {1201, 400}};
    const auto order = [](const std::string& rows, int most = 0, const char* key = "b1", int revision = 4) {
        return R"({"shopKey":")" + std::string(key) + R"(","revision":)" + std::to_string(revision) + R"(,"rows":[)" + rows +
               R"(],"maxTotal":)" + std::to_string(most) + "}";
    };
    const std::string two = R"({"row":3,"itemId":984,"amount":2})";
    r.refused("barter_buy", order(two), "StaleStep", "no shop");
    r.game.shop_ = {true, "b1", "barter", 4, {}, {}, {}};
    r.game.shop_.barter = {{3, oridecon, 0, -1, {{stone, 5, 0}}}, {5, 1010, 50000, 4, {{oridecon, 3, 0}}}, {6, 2302, 0, -1, {{1201, 1, 0}}}};
    r.refused("barter_buy", order(two, 0, "b2"), "StaleStep", "another shop");
    r.refused("barter_buy", order(two, 0, "b1", 3), "StaleStep", "an old list");
    r.refused("barter_buy", order(R"({"row":5,"itemId":984,"amount":1})"), "StaleStep: row 5", "the row is something else");
    r.refused("barter_buy", order(R"({"row":4,"itemId":984,"amount":1})"), "StaleStep: row 4", "no such row");
    r.refused("barter_buy", order(two + "," + two), "InvalidParams", "a row twice: the server would drop it all");
    r.refused("barter_buy", order(two), "MissingItem: item 756", "nothing to give");
    r.refused("shop_open", R"({"shopKey":"b1","mode":"buy"})", "StaleStep", "it is no shop to buy in");
    r.refused("move_to", R"({"x":51,"y":50})", "Busy", "the server lets nobody walk meanwhile");
    r.game.bag_[2] = item(2, stone, it_etc, 9);
    r.refused("barter_buy", order(two), "MissingItem: item 756", "one too few");
    r.game.bag_[2].amount = 12;
    r.game.me.weight = r.game.me.max_weight; // five are given for each one: it gets lighter
    auto a = r.go("barter_buy", order(two), "exchange");
    r.sent("barter row 3x2", "the server's number of the row");
    r.refused("barter_buy", order(two), "Busy", "one order at a time");
    r.game.push("_buy_result", {{"code", 0}});
    r.tick();
    r.expect(a, confirmed, "", "exchanged");
    check(r.runner.poll(a).result["spent"].as_number() == 0, "for no Zeny");
    a = r.go("barter_buy", order(two), "refused");
    r.game.push("_buy_result", {{"code", 14}});
    r.tick();
    r.expect(a, rejected, "MissingItem", "the server's reason");
    r.game.me.weight = 0;

    const std::string dear = R"({"row":5,"itemId":1010,"amount":2})";
    r.game.bag_[3] = item(3, oridecon, it_etc, 30);
    r.game.me.zeny = 99999;
    check(r.runner.price_of(r.action("barter_buy", order(dear, 200000))).zeny == 100000, "the Zeny on top");
    r.refused("barter_buy", order(dear, 99999), "BudgetExceeded", "over the limit");
    r.refused("barter_buy", order(dear, 100000), "NotEnoughZeny", "too poor");
    r.game.me.zeny = 1000000;
    r.refused("barter_buy", order(R"({"row":5,"itemId":1010,"amount":5})", 1000000), "MissingItem: only 4", "not so many in stock");
    r.game.bag_[3].favorite = true;
    r.refused("barter_buy", order(dear, 100000), "ProtectedItem: it might take slot 3", "a favourite stack");
    r.game.bag_[4] = item(4, oridecon, it_etc, 30);
    r.refused("barter_buy", order(dear, 100000), "ProtectedItem: it might take slot 3", "a favourite stack beside another one");
    r.game.bag_.erase(4), r.game.bag_[3].favorite = false;
    r.game.quest.insert(oridecon);
    r.refused("barter_buy", order(dear, 100000), "ProtectedItem: a quest needs item 984", "what a quest asks for");
    r.game.quest.clear();
    a = r.go("barter_buy", order(dear, 100000), "with Zeny");
    r.game.me.zeny -= 100000;
    r.game.push("_buy_result", {{"code", 0}});
    r.tick();
    check(r.runner.poll(a).result["spent"].as_number() == 100000, "for how much");

    // The server takes any one of the kind: not when that could be the good one.
    const std::string swap = R"({"row":6,"itemId":2302,"amount":1})";
    auto knife = item(7, 1201, it_weapon);
    knife.equipment = true, knife.location = 2, knife.wear_state = 2;
    r.game.bag_[7] = knife;
    r.refused("barter_buy", order(swap), "MissingItem: item 1201", "what is worn does not count");
    r.game.bag_[7].wear_state = 0;
    auto good = knife;
    good.index = 8, good.wear_state = 0, good.refine = 7;
    r.game.bag_[8] = good;
    r.refused("barter_buy", order(swap), "ProtectedItem", "a refined one beside it");
    r.game.bag_.erase(8);
    (void)r.go("barter_buy", order(swap), "a plain one");
    r.game.shop_.barter.clear();
    check(!r.runner.price_of(r.action("barter_buy", order(dear, 200000))).known, "no price without the row");
    check(r.runner.start(r.action("shop_close", "{}")).verdict == Verdict::done, "closing is done at once");
}

// Some requests get no answer at all, and no answer names its order. The server does what one connection asks for one
// after the other: with its answer to a later request for the time, that of the order cannot come any more.
void without_an_answer() {
    using namespace ro::protocol;
    const auto silent = [](const std::string& kind, auto prepare) {
        Rig r;
        const std::string order = prepare(r.game);
        r.game.time_ = {5, 5};
        const auto a = r.go(kind, order, kind);
        r.game.time_ = {6, 5};
        r.tick(9900);
        r.waiting(a, kind + ": no answer yet");
        r.tick(200); // the host gives up about now
        check(!r.runner.cancel(a), kind + ": the server has it");
        r.game.time_.answered = 6;
        r.tick();
        r.waiting(a, kind + ": the time was asked for before");
        r.refused(kind, order, "Busy", kind + ": a late answer could still be taken for another order's");
        r.game.time_ = {7, 6};
        r.tick(60000);
        r.waiting(a, kind + ": a silent connection says nothing");
        r.game.time_ = {7, 7};
        r.tick();
        r.expect(a, unknown, "Timeout", kind + ": whether it was done, nobody knows");
        // Whether another one may be sent is for the host to say, which has the money locked.
        const auto b = r.go(kind, order, kind + ": room for another one");
        r.game.push(kind == "shop_sell" ? "_sell_result" : "_buy_result", {{"code", 1}});
        r.tick();
        r.expect(b, rejected, "", kind + ": the answer is the new one's");
        r.expect(a, unknown, "Timeout", kind + ": and not the old one's");

        const auto late = r.go(kind, order, kind + " again");
        r.tick(11000);
        r.game.push(kind == "shop_sell" ? "_sell_result" : "_buy_result", {{"code", 1}});
        r.game.time_ = {8, 8};
        r.tick();
        r.expect(late, rejected, "", kind + ": an answer that is only late still counts");
    };
    silent("shop_buy", [](FakeHands& game) {
        game.shop_ = {true, "s1", "buy", 3, {{501, 48}}, {}, {}};
        return std::string(R"({"shopKey":"s1","revision":3,"items":[{"itemId":501,"amount":10,"unitPrice":48}],"maxTotal":480})");
    });
    silent("shop_sell", [](FakeHands& game) {
        const auto junk = item(9, 909, it_etc, 20);
        game.bag_[9] = junk, game.names[909] = "Jellopy";
        game.shop_ = {true, "s1", "sell", 3, {}, {{9, 3}}, {}};
        return R"({"shopKey":"s1","revision":3,"items":[)" + line(junk, 5) + "]}";
    });
    silent("barter_buy", [](FakeHands& game) {
        game.bag_[2] = item(2, 756, it_etc, 12);
        game.shop_ = {true, "b1", "barter", 4, {}, {}, {{3, 984, 0, -1, {{756, 5, 0}}}}};
        return std::string(R"({"shopKey":"b1","revision":4,"rows":[{"row":3,"itemId":984,"amount":2}],"maxTotal":0})");
    });
    silent("refine_do", [](FakeHands& game) {
        auto knife = item(7, 1201, it_weapon);
        knife.equipment = true, knife.location = 2;
        game.bag_[7] = knife, game.bag_[8] = item(8, 984, it_etc, 3);
        game.refine_ = {true, false, std::uint16_t(7), {{984, 2000}}, 0, 1};
        return line(knife).substr(0, line(knife).size() - 1) + R"(,"material":984,"maxTotal":2000})";
    });

    // A card that the server does not take: it says nothing, and the card is where it was.
    Rig r;
    auto shirt = item(7, 2302, it_armor);
    shirt.equipment = true, shirt.location = equip::armor;
    auto card = item(8, 4003, it_card);
    card.location = equip::armor;
    r.game.bag_[7] = shirt, r.game.bag_[8] = card;
    const auto order = line(shirt).substr(0, line(shirt).size() - 1) + R"(,"cardIndex":8,"cardItemId":4003})";
    auto a = r.go("card_insert", order, "insert");
    r.tick(60000);
    r.waiting(a, "the clock says nothing about a card");
    r.game.time_ = {1, 1};
    r.tick();
    r.expect(a, rejected, "NoEffect", "not taken");
    a = r.go("card_insert", order, "insert");
    r.tick(11000);
    r.game.bag_.erase(8);
    r.game.time_ = {2, 2};
    r.tick();
    r.expect(a, unknown, "Timeout", "it is gone, and nobody knows where to");
}

// What the server holds open keeps the character from most else, so a plugin that has to stop does not leave it behind.
void stopping_with_a_window_open() {
    using namespace ro::protocol;
    using Kind = DialogNow::Kind;
    struct Window {
        const char *name, *closed;
        void (*open)(FakeHands&);
        const char *kind, *order; // what a plugin does to get it
    };
    const char* glass = "use_item";
    const Window windows[] = {
        {"the list of what to identify", "pick cancel", [](FakeHands& g) { g.pick = ItemPickNow{"identify", {12}}; }, glass, ""},
        {"the list of what to make", "make cancel", [](FakeHands& g) { g.making = MakeNow{"arrow", {990}}; }, "cast_unit",
         R"({"skillId":147,"level":1,"target":"self"})"},
        {"the refining window", "refine close", [](FakeHands& g) { g.refine_.open = true; }, "dialog_talk", R"({"target":"n1"})"},
        {"the barter shop", "shop close", [](FakeHands& g) { g.shop_ = {true, "b1", "barter", 4, {}, {}, {}}; }, "dialog_talk", R"({"target":"n1"})"},
    };
    const auto prepare = [](Rig& r) {
        r.game.units["n1"] = {UnitNow::Kind::npc, 200, 55, 50, true, false};
        r.game.skills[147] = {1, 4, 10};
        r.game.bag_[3] = item(3, 611, it_usable, 5);
        r.game.dialog_ = {Kind::next, false, 0, 0, {}, {}, ""};
        r.tick();
    };
    const auto closed = [](const Rig& r) {
        return std::ranges::count_if(r.game.sent, [](const std::string& s) { return s.ends_with(" cancel") || s.ends_with(" close"); });
    };
    for (const auto& w : windows) {
        const std::string name = w.name;
        const auto ask = [&](Rig& r) { (void)r.go(w.kind, *w.order ? w.order : line(r.game.bag_[3]), name + ": asked for"); };
        {
            Rig r;
            prepare(r);
            ask(r);
            w.open(r.game);
            r.tick();
            check(closed(r) == 0, name + ": stays open while the plugin goes on", r.game.last());
            r.runner.stop_automation(true);
            r.sent(w.closed, name + ": the server is told");
            r.runner.stop_automation(true); // the emergency stop does it twice
            r.tick();
            check(closed(r) == 1, name + ": told once", r.game.last());
        }
        {
            Rig r;
            prepare(r);
            ask(r);
            r.runner.stop_automation(true); // before the answer is there
            check(r.runner.leaving(), name + ": it may still come");
            r.tick();
            w.open(r.game);
            r.tick();
            r.sent(w.closed, name + ": comes behind the stop");
            r.tick(6000);
            check(closed(r) == 1 && !r.runner.leaving(), name + ": and that was all", r.game.last());
        }
        {
            Rig r;
            prepare(r);
            ask(r);
            w.open(r.game);
            r.tick();
            r.runner.stop_automation(false);
            r.tick();
            check(closed(r) == 0, name + ": the player is there, and has it now", r.game.last());
            r.runner.stop_automation(true);
            check(closed(r) == 0, name + ": still theirs", r.game.last());
        }
        {
            Rig r;
            prepare(r);
            w.open(r.game); // by hand, before the plugin does anything
            r.tick();
            (void)r.go("use_item", line(r.game.bag_[3]), name + ": something on the side");
            r.tick();
            r.runner.stop_automation(true);
            r.tick();
            check(closed(r) == 0, name + ": opened by the player", r.game.last());
        }
        {
            Rig r;
            prepare(r);
            ask(r);
            r.runner.stop_automation(true);
            r.runner.stop_automation(false); // the player goes on by hand
            w.open(r.game);
            r.tick();
            check(closed(r) == 0, name + ": opened by the player after the stop", r.game.last());
        }
        {
            Rig r;
            prepare(r);
            ask(r);
            r.runner.stop_automation(true);
            r.tick();
            ask(r);
            w.open(r.game);
            r.tick();
            check(closed(r) == 0, name + ": wanted again", r.game.last());
        }
    }

    // Not while something is being paid for: first the answer.
    Rig r;
    prepare(r);
    auto knife = item(7, 1201, it_weapon);
    knife.equipment = true, knife.location = 2;
    r.game.bag_[7] = knife, r.game.bag_[8] = item(8, 984, it_etc, 3);
    (void)r.go("dialog_talk", R"({"target":"n1"})", "talk to the smith");
    r.game.refine_ = {true, false, std::uint16_t(7), {{984, 2000}}, 0, 1};
    r.tick();
    const auto a = r.go("refine_do", line(knife).substr(0, line(knife).size() - 1) + R"(,"material":984,"maxTotal":2000})", "refine");
    r.runner.stop_automation(true);
    r.tick(9000);
    check(closed(r) == 0 && r.runner.leaving(), "the try is not over", r.game.last());
    r.game.push("_refine_ack", {{"index", 7}, {"result", 0}, {"refine", 1}});
    ++r.game.refine_.lists;
    r.tick();
    r.expect(a, confirmed, "", "refined");
    r.sent("refine close", "and then the window");
    r.tick();
    check(closed(r) == 1 && !r.runner.leaving(), "once", r.game.last());
}

void repairing() {
    using namespace ro::protocol;
    using Kind = DialogNow::Kind;
    const std::string greeting = "[Repairman]", offer = "Each repair costs 5000 Zeny. So to repair all of them would cost ^FF000010000^000000 Zeny!";
    const auto visit = [&](std::int64_t most, const std::string& what, auto after) {
        Rig r;
        r.game.me.zeny = 50000;
        r.game.units["n1"] = {UnitNow::Kind::npc, 200, 52, 50, true, false};
        r.no_op("repair", R"({"target":"n1","maxTotal":10000})", "nothing is broken");
        for (std::uint16_t i = 10; i < 12; ++i) {
            r.game.bag_[i] = item(i, 1101, it_weapon);
            r.game.bag_[i].damaged = true;
        }
        const auto a = r.go("repair", "{\"target\":\"n1\",\"maxTotal\":" + std::to_string(most) + "}", what);
        r.expect(a, pending, "Approaching", what + ": nothing is paid yet");
        r.game.dialog_ = {Kind::menu, true, 200, 1, {}, {"Actually, I do have some items...", "None at the moment."}, greeting};
        r.tick(400);
        r.tick(400);
        r.sent("choose 0", what + ": the first menu");
        r.game.dialog_ = {Kind::next, true, 200, 2, {}, {}, offer};
        r.tick(10);
        r.tick(400);
        r.sent("next", what + ": reads on");
        r.game.dialog_ = {Kind::menu, true, 200, 3, {}, {"Yes", "No"}, ""};
        r.tick(10);
        r.tick(400);
        after(r, a);
    };
    visit(10000, "repair", [&](Rig& r, const Action& a) {
        r.sent("choose 0", "the price is within the limit");
        r.waiting(a, "paid for");
        check(!r.runner.cancel(a), "too late to cancel");
        r.game.me.zeny -= 10000;
        r.game.dialog_ = {Kind::close, true, 200, 4, {}, {}, "Done"};
        r.tick(10);
        r.tick(400);
        r.waiting(a, "the list of items follows");
        for (auto& [index, i] : r.game.bag_) i.damaged = false;
        r.tick(400);
        r.expect(a, confirmed, "", "repaired");
        r.sent("close", "the dialog is closed");
        check(r.runner.poll(a).result["spent"].as_number() == 10000, "what it cost");
    });
    visit(9999, "too dear", [&](Rig& r, const Action& a) {
        r.expect(a, rejected, "BudgetExceeded: 10000", "one zeny over the limit");
        r.sent("close", "the dialog is closed");
    });
    visit(10000, "refused", [&](Rig& r, const Action& a) {
        r.game.dialog_ = {Kind::close, true, 200, 4, {}, {}, "Not enough"};
        r.tick(10);
        r.tick(400);
        r.expect(a, rejected, "ServerRefused", "nothing was paid");
    });
}

void storage() {
    using namespace ro::protocol;
    Rig r;
    const auto junk = item(9, 909, it_etc, 20);
    r.game.bag_[9] = junk;
    r.refused("storage_put", line(junk, 5), "NotReady", "closed");
    r.game.storage_ = {true, false, 3, 600};
    r.refused("storage_put", line(junk, 5), "ProtectedItem", "a guild's storage");
    r.game.storage_ = {true, true, 600, 600};
    r.refused("storage_put", line(junk, 5), "BagFull", "full");
    r.game.storage_.used = 3;
    r.refused("storage_put", line(junk, 21), "StaleFingerprint", "more than there are");
    r.refused("cart_put", line(junk, 5), "NotReady", "no cart");
    auto a = r.go("storage_put", line(junk, 5), "put five away");
    r.game.bag_[9].amount = 15;
    r.tick();
    r.waiting(a, "both sides must agree");
    r.game.storage_items_[1] = item(1, 909, it_etc, 5);
    r.tick();
    r.expect(a, confirmed, "", "stored");
    const auto kept = r.game.storage_items_[1];
    r.game.me.weight = r.game.me.max_weight;
    r.game.weights[909] = 10;
    r.refused("storage_take", line(kept, 5), "Overweight", "too heavy");
    r.game.me.weight = 0;
    a = r.go("storage_take", line(kept, 5), "take them back");
    r.game.storage_.open = false;
    r.tick();
    r.expect(a, rejected, "ServerRefused", "the storage closed first");
    r.no_op("storage_close", "{}", "closed already");
    r.game.cart_ = {true, 1, 100, 0, 80000};
    a = r.go("cart_put", line(r.game.bag_[9], 15), "into the cart");
    r.game.push("_cart_refused", {{"result", 0}});
    r.tick();
    r.expect(a, rejected, "Overweight: the cart", "refused");
}

void points() {
    Rig r;
    r.game.stats[13] = {10, 2, 5};
    r.refused("allocate_stat", R"({"stat":"pow","amount":1})", "InvalidParams", "no traits");
    auto a = r.go("allocate_stat", R"({"stat":"str","amount":3})", "three points");
    r.sent("stat 13", "one at a time");
    r.game.stats[13] = {11, 2, 3};
    r.tick();
    check(r.game.sent.size() == 2, "the second");
    r.game.stats[13] = {12, 2, 1};
    r.tick();
    r.expect(a, rejected, "NotEnoughPoints", "no point for the third");
    check(r.runner.poll(a).result["delta"].as_number() == 2, "two were raised");
    r.refused("allocate_stat", R"({"stat":"str","amount":1})", "NotEnoughPoints", "none left");
    r.game.skills[5] = {3, 1, 8, 1, 0, true};
    r.refused("allocate_skill", R"({"skillId":5})", "NotEnoughPoints", "no skill point");
    r.game.me.skill_points = 1;
    a = r.go("allocate_skill", R"({"skillId":5})", "raise a skill");
    r.game.skills[5].level = 4;
    r.tick();
    r.expect(a, confirmed, "", "raised");
    r.game.skills[5].upgradable = false;
    r.refused("allocate_skill", R"({"skillId":5})", "NotLearned", "at its limit");
}

void companions() {
    Rig r;
    r.refused("pet_feed", "{}", "NotReady", "no pet");
    r.game.companions["pet"] = {true, true, false, 400, 100};
    auto a = r.go("pet_feed", "{}", "feed it");
    r.game.push("_pet_fed", {{"ok", false}, {"itemId", 531}});
    r.tick();
    r.expect(a, rejected, "MissingItem", "no food");
    r.game.companions["homunculus"] = {true, true, false, 500, 79};
    r.game.skills[244] = {1, ro::protocol::inf_self, 50, 0, 0, false};
    r.refused("homunculus_rest", "{}", "NotReady", "below 80% HP");
    r.game.companions["homunculus"].hp_percent = 90;
    a = r.go("homunculus_rest", "{}", "put it to rest");
    r.game.companions["homunculus"].resting = true;
    r.tick();
    r.expect(a, confirmed, "", "resting");
    r.no_op("homunculus_rest", "{}", "resting already");
    r.game.units["m1"] = {UnitNow::Kind::monster, 100, 53, 50, true, true};
    r.refused("companion_attack", R"({"which":"homunculus","target":"m1"})", "NotReady", "it is not out");
    r.refused("companion_attack", R"({"which":"pet","target":"m1"})", "InvalidParams", "a pet does not fight on command");
    r.game.companions["mercenary"] = {true, true, false, 600, 100};
    a = r.go("companion_attack", R"({"which":"mercenary","target":"m1"})", "the mercenary attacks");
    r.game.push("_hit", {{"source", 600}, {"target", 100}, {"amount", 5}, {"miss", false}, {"skillId", 0}});
    r.tick();
    r.expect(a, confirmed, "", "it hit");
    a = r.go("mercenary_dismiss", "{}", "its contract ends");
    r.tick();
    r.expect(a, confirmed, "", "it is gone");
    r.no_op("mercenary_dismiss", "{}", "there is none");
}

void dying() {
    Rig r;
    r.refused("respawn", "{}", "NotReady", "alive");
    auto a = r.go("move_to", R"({"x":60,"y":50})", "a walk");
    r.game.me.dead = true;
    r.tick();
    r.expect(a, rejected, "Dead", "it ends with the character");
    a = r.go("respawn", "{}", "respawn");
    r.game.me.dead = false;
    r.tick();
    r.expect(a, confirmed, "", "alive again");
    const auto never = r.action("move_to", R"({"x":60,"y":50})");
    r.expect(never, unknown, "", "a ticket nobody started");
}

} // namespace

void quest_texts() {
    check(quest_text_names("bring <ITEM>[x]<INFO>6542</INFO></ITEM>", 6542, ""), "an item link");
    check(!quest_text_names("bring <ITEM>[x]<INFO>6542</INFO></ITEM>", 542, ""), "another item's link");
    check(quest_text_names("bring 3 ^0000ffJell^000000opy", 909, "jellopy"), "the name, coloured in parts");
    check(!quest_text_names("talk to ^0000ffKafra^000000", 909, "Jellopy"), "a quest without items");
    check(!quest_text_names("anything", 909, ""), "no name to look for");
}

int main() {
    arguments();
    quest_texts();
    walking();
    sitting();
    attacking();
    casting();
    casting_after_an_attack();
    teleporting();
    picking_up();
    items();
    identifying();
    making();
    banking();
    navigation();
    dialogs();
    rooms();
    parties();
    trading();
    refining();
    inserting_cards();
    bartering();
    without_an_answer();
    stopping_with_a_window_open();
    repairing();
    storage();
    points();
    companions();
    dying();
    if (failures) {
        std::cerr << failures << " checks failed\n";
        return 1;
    }
    std::cout << "action runner: all checks passed\n";
    return 0;
}
