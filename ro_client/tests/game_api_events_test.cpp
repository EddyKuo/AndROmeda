// Events made by comparing, evidence of who fights whom, and what the packet handlers write
// (ro_client/src/game_api: change_tracker, attack_evidence, feed_writer).
#include "game_api/attack_evidence.hpp"
#include "game_api/change_tracker.hpp"
#include "game_api/feed_writer.hpp"

#include <iostream>
#include <string>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (ok) return;
    std::cerr << "FAIL: " << what << '\n';
    ++failures;
}
} // namespace

int main() {
    using namespace client::game_api;
    using Side = AttackEvidence::Side;
    { // attacking us
        AttackEvidence e;
        check(!e.attacking_us("1:1", 0), "never seen: unknown");
        e.seen("1:1", 0);
        check(!e.attacking_us("1:1", 1000), "just come into sight: unknown");
        check(e.attacking_us("1:1", 2000) == false, "watched for a while: no");
        e.aimed_at("1:1", Side::us, 3000);
        check(e.attacking_us("1:1", 4000) == true, "it hit us");
        check(e.attacking_us("1:1", 13500) == false, "long ago");
        e.aimed_at("1:1", Side::us, 20000);
        e.aimed_at("1:1", Side::other, 21000);
        check(e.attacking_us("1:1", 21500) == false, "taken over by somebody else");
        e.lost("1:1");
        check(!e.attacking_us("1:1", 21500), "forgotten when it is gone");
    }
    { // engaged by others
        AttackEvidence e;
        e.seen("1:1", 0);
        check(!e.engaged_by_others("1:1", false, true, 1000), "fresh, with a stranger in sight: unknown");
        check(e.engaged_by_others("1:1", false, false, 1) == false, "fresh, and nobody else here: free at once");
        check(!e.engaged_by_others("1:1", true, false, 1), "fresh and hurt: unknown");
        check(e.engaged_by_others("1:1", false, true, 2000) == false, "nobody touches it");
        check(!e.engaged_by_others("1:1", true, true, 2000) && !e.engaged_by_others("1:1", true, false, 2000), "hurt by somebody unseen: unknown");
        e.hit_by("1:1", Side::us, 3000);
        check(e.engaged_by_others("1:1", true, true, 3500) == false, "hurt by us");
        check(e.engaged_by_others("1:1", true, true, 60000) == false, "hurt by us long ago");
        e.hit_by("1:1", Side::other, 61000);
        check(e.engaged_by_others("1:1", true, true, 62000) == true, "somebody else hits it");
        check(e.engaged_by_others("1:1", true, true, 72000) == false, "and gave up");
        e.hit_by("1:1", Side::unknown, 80000);
        check(!e.engaged_by_others("1:1", true, true, 81000), "a companion of unknown owner");
        AttackEvidence f;
        f.aimed_at("2:2", Side::other, 100);
        check(f.engaged_by_others("2:2", false, true, 200) == true, "it goes for somebody else");
        f.clear();
        check(!f.engaged_by_others("2:2", false, true, 300), "map change");
    }
    { // experience, level, zeny
        ChangeTracker t;
        ChangeTracker::Character c;
        c.base_level = 10, c.base_exp = 900, c.base_next = 1000, c.job_level = 5, c.job_exp = 10, c.job_next = 50, c.zeny = 100;
        check(t.character(c).empty(), "the first look only remembers");
        c.base_exp = 950;
        auto events = t.character(c);
        check(events.size() == 1 && events[0].type == "ExpGained" && events[0].data["base"].as_number() == 50 &&
                  events[0].data["job"].is_null(), "experience, the job's unknown is null");
        c.base_level = 11, c.base_exp = 30, c.base_next = 2000, c.zeny = 60;
        events = t.character(c);
        check(events.size() == 3 && events[0].data["base"].as_number() == 80, "experience across a level");
        check(events[1].type == "LevelUp" && events[1].data["kind"].as_string() == "base" && events[1].data["level"].as_number() == 11,
              "level up");
        check(events[2].type == "ZenyChanged" && events[2].data["delta"].as_number() == -40, "zeny spent");
        c.base_exp = 10;
        check(t.character(c).empty(), "a death's loss is no gain");
        c.zeny.reset();
        check(t.character(c).empty(), "a value that is not known makes no event");
        t.forget();
        c.base_exp = 999;
        check(t.character(c).empty(), "another character starts anew");
    }
    { // bag and link
        ChangeTracker t;
        check(t.bag({{501, 10}, {909, 1}}).empty() && t.has_bag(), "the first bag only remembers");
        const auto events = t.bag({{501, 7}, {512, 2}});
        check(events.size() == 3, "three kinds changed");
        check(events[0].data["itemId"].as_number() == 501 && events[0].data["delta"].as_number() == -3, "used three");
        check(events[1].data["delta"].as_number() == 2 && events[2].data["delta"].as_number() == -1, "new and gone");
        check(t.bag({{501, 7}, {512, 2}}).empty(), "nothing changed");
        check(t.link(true, "").empty() && t.link(true, "").empty(), "connected");
        const auto off = t.link(false, "closed");
        check(off.size() == 1 && off[0].type == "Disconnected" && off[0].data["reason"].as_string() == "closed", "link lost");
        check(t.link(true, "").at(0).type == "Reconnected", "link back");
    }
    { // dialog steps
        DialogTracker d;
        using Change = DialogTracker::Change;
        DialogTracker::View page{true, 5, 1, "next", "hello", {}};
        check(d.observe(page) == Change::opened && d.step() == 1, "opened");
        check(d.observe(page) == Change::none && d.step() == 1, "the same page");
        page.prompts = 2;
        check(d.observe(page) == Change::content && d.step() == 2, "an equal page asked again is another step");
        page.kind = "menu", page.options = {"a", "", "c"};
        check(d.observe(page) == Change::content && d.view().options.size() == 3, "options keep the empty ones");
        check(d.observe({}) == Change::closed && d.step() == 4, "closed");
        check(d.observe(page) == Change::opened && d.step() == 5, "steps never go back");
    }
    { // shop openings
        ShopTracker s;
        check(s.key().empty(), "closed: no key");
        s.observe({true, 9, "choose", {}});
        const auto key = s.key();
        const auto revision = s.revision();
        s.observe({true, 9, "buy", {{501, 0, 50, 0}}});
        check(!key.empty() && s.key() == key && s.revision() == revision + 1, "choosing keeps the key");
        s.observe({true, 9, "buy", {{501, 0, 45, 0}}});
        check(s.revision() == revision + 2, "a price changed");
        s.observe({});
        check(s.key().empty(), "closed");
        s.observe({true, 9, "choose", {}});
        check(s.key() != key, "another opening, another key");
    }
    { // what the handlers write
        EventFeed feed;
        UnitKeys units, floor;
        const auto tap = [&] { return FeedWriter(feed, units, floor, 100, 5); };
        std::uint64_t cursor = 0;
        tap().unit_seen(7);
        tap().unit_seen(7);
        auto events = feed.read(cursor);
        check(events.size() == 1 && events[0].type == "UnitSeen" && events[0].key == "7:1" && events[0].at_ms == 5, "seen once");
        tap().hit(100, 7, 55, false, true, 5, false);
        events = feed.read(cursor);
        check(events.size() == 2 && events[0].type == "_hit" && events[0].data["source"].as_number() == 100, "raw IDs for us");
        check(events[1].data["source"].as_string() == "self" && events[1].data["target"].as_string() == "7:1" &&
                  events[1].data["critical"].as_bool(), "keys for the plugin");
        tap().hit(8, 7, 0, true, false, 0, false);
        events = feed.read(cursor);
        check(events[1].data["source"].is_null() && events[1].data["skillId"].is_null(), "an unseen source is null");
        tap().hit(9000, 7, 5, false, false, 21, true, 100);
        events = feed.read(cursor);
        check(events[0].data["source"].as_number() == 9000 && events[1].data["source"].as_string() == "self",
              "a storm's hit is its caster's, the evidence keeps the unit");
        for (const auto& [type, reason] : {std::pair{0, "outOfSight"}, {1, "died"}, {2, "left"}, {3, "teleported"}}) {
            tap().unit_seen(20);
            const auto key = *units.key_of(20);
            (void)feed.read(cursor);
            tap().unit_vanished(20, type);
            events = feed.read(cursor);
            check(events.back().type == "UnitLost" && events.back().key == key &&
                      events.back().data["reason"].as_string() == reason, reason);
            check((events.size() == 2) == (type == 1) && !units.key_of(20), "a death comes with its own event");
        }
        tap().unit_seen(30);
        const auto body = *units.key_of(30);
        (void)feed.read(cursor);
        tap().unit_vanished(30, 1, true);
        events = feed.read(cursor);
        check(events.size() == 1 && events[0].type == "Death" && units.id_of(body) == 30u, "a dead player keeps the key");
        tap().unit_vanished(30, 0, true);
        check(feed.read(cursor).size() == 1 && !units.id_of(body), "until the body leaves");
        tap().unit_vanished(100, 1);
        events = feed.read(cursor);
        check(events.size() == 1 && events[0].key == "self", "our own death");
        tap().skill_refused(28, 1, 0, 0);
        events = feed.read(cursor);
        check(events[1].type == "SkillFailed" && events[1].data["reason"].as_string().starts_with("NotEnoughSp"), "why a skill failed");
        tap().item_seen(4);
        tap().map_changed("prontera", {1, 2});
        check(!units.key_of(7) && !floor.key_of(4), "a map change forgets every key");
        tap().unit_seen(7);
        check(*units.key_of(7) != "7:1", "the same unit seen again gets another key");
    }
    if (!failures) std::cout << "game_api_events_test: ok\n";
    return failures ? 1 : 0;
}
