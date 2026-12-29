// plugins: argument table, tickets, evidence, deltas, pages, event numbers, text cleaning (266 §5, §7, §15, §16).
#include "plugin_fakes.hpp"
#include "plugins/plugin_ledger.hpp"
#include "plugins/plugin_stream.hpp"
#include "plugins/plugin_ui.hpp"

using namespace fakes;

static std::string args(const std::string& kind, const std::string& text) {
    auto json = J(text);
    return check_args(*find_action(kind), json);
}

static void strict_json() {
    CHECK(Json::parse_strict(R"({"a":1,"b":{"a":2}})"));
    CHECK(!Json::parse_strict(R"({"a":1,"a":2})"));
    CHECK(Json::parse(R"({"a":1,"a":2})")); // the MCP socket keeps its behaviour
    CHECK(!Json::parse_strict("\xEF\xBB\xBF{}"));
    CHECK(!Json::parse_strict("{\"a\":\"\xFF\"}"));
    CHECK(!Json::parse_strict("{\"a\":\"\xE4\xB8\"}"));
    CHECK(!Json::parse_strict("{\"a\":\"\xED\xA0\x80\"}"));
    CHECK(!Json::parse_strict(R"({"a":"\ud800"})"));
    CHECK(!Json::parse_strict(R"({"a":"\ud800\u0041"})"));
    CHECK(Json::parse_strict(R"({"a":"\ud83d\ude00"})"));
    CHECK(!Json::parse_strict(R"({"a":NaN})"));
    // A name that the server has cut in the middle of a character (ba_lib) still makes a readable message.
    CHECK(Json("\xE8\xB2\x93\xE8\xB2").dump() == "\"\xE8\xB2\x93\xEF\xBF\xBD\xEF\xBF\xBD\"");
    CHECK(Json("\xE8\xB2\x93\xF0\x9F\x98\x80\"").dump() == "\"\xE8\xB2\x93\xF0\x9F\x98\x80\\\"\"");
    CHECK(!Json::parse_strict(R"({"a":1e999})"));
    CHECK(Json::parse_strict("{\"a\":\"\xE4\xB8\xAD\"}"));
}

static void arguments() {
    CHECK(args("move_to", R"({"x":42,"y":39})").empty());
    CHECK(!args("move_to", R"({"x":42})").empty());
    CHECK(!args("move_to", R"({"x":42,"y":39,"z":1})").empty());
    CHECK(!args("move_to", R"({"x":4.5,"y":39})").empty());
    CHECK(!args("move_to", R"({"x":-1,"y":39})").empty());
    CHECK(!args("move_to", R"([1])").empty());
    CHECK(args("stop_attack", "{}").empty());
    CHECK(!args("stop_attack", R"({"x":1})").empty());
    auto potion = J(R"({"index":2,"itemId":501,"fingerprint":"f"})");
    CHECK(check_args(*find_action("use_item"), potion).empty() && potion["amount"].as_number() == 1);
    // Not said where: nowhere, not at 0, 0.
    CHECK(!potion.has("x") && !potion.has("y") && !potion.has("target"));
    CHECK(!args("use_item", R"({"index":2,"itemId":501,"fingerprint":"f","amount":2})").empty());
    CHECK(args("use_item", R"({"index":2,"itemId":12385,"fingerprint":"f","target":"7:1"})").empty());
    CHECK(args("use_item", R"({"index":2,"itemId":12384,"fingerprint":"f","x":21,"y":20})").empty());
    auto trip = J(R"({"map":"prontera","x":1,"y":2})");
    CHECK(check_args(*find_action("navigate"), trip).empty() && trip["maxZeny"].is_number() && !spends(*find_action("navigate"), trip));
    // What is not said has to pass the runner's own check too (game_api/action_args.cpp): 0 is no answer to yes or no.
    auto down = J("{}"), share = J(R"({"exp":"even"})");
    CHECK(check_args(*find_action("dismount"), down).empty() && down["all"].is_bool() && !down["all"].as_bool());
    CHECK(check_args(*find_action("party_share"), share).empty() && !share.has("items"));
    CHECK(args("shop_buy", R"({"shopKey":"k","revision":1,"items":[{"itemId":501,"amount":3,"unitPrice":50}],"maxTotal":150})").empty());
    CHECK(!args("shop_buy", R"({"shopKey":"k","revision":1,"items":[],"maxTotal":150})").empty());
    CHECK(!args("shop_buy", R"({"shopKey":"k","revision":1,"items":[{"itemId":501,"amount":3}],"maxTotal":150})").empty());
    CHECK(!args("shop_buy", R"({"shopKey":"k","revision":1,"items":[{"itemId":501,"amount":3,"unitPrice":50,"x":1}],"maxTotal":150})").empty());
    CHECK(!args("shop_buy", R"({"shopKey":"k","revision":1,"items":[{"itemId":501,"amount":3,"unitPrice":50}]})").empty());
    CHECK(!args("shop_open", R"({"shopKey":"k","mode":"steal"})").empty());
    CHECK(!args("dialog_text", "{\"step\":1,\"text\":\"a\\u0007b\"}").empty());
    CHECK(!find_action("drop_item") && !find_action("char.delete") && !find_action("chat"));
    CHECK(action_specs().size() == 60);
    const std::string gear = R"("index":7,"itemId":1201,"fingerprint":"f")";
    auto attempt = J("{" + gear + R"(,"material":984,"maxTotal":2000})");
    CHECK(check_args(*find_action("refine_do"), attempt).empty() && attempt["blessing"].is_bool() && !attempt["blessing"].as_bool());
    CHECK(!args("refine_do", "{" + gear + R"(,"material":984})").empty()); // never without a limit
    CHECK(args("card_insert", "{" + gear + R"(,"cardIndex":8,"cardItemId":4003})").empty() && !args("card_insert", "{" + gear + "}").empty());
    const auto rows = [](const std::string& list) { return args("barter_buy", R"({"shopKey":"k","revision":1,"rows":[)" + list + R"(],"maxTotal":0})"); };
    const std::string one = R"({"row":0,"itemId":984,"amount":2})";
    CHECK(rows(one).empty() && rows(one + R"(,{"row":1,"itemId":985,"amount":2})").empty());
    CHECK(!rows("").empty() && !rows(one + "," + one).empty() && !rows(one + R"(,{"row":1,"itemId":984,"amount":2})").empty());
    CHECK(spends(*find_action("refine_do"), attempt) && spends(*find_action("barter_buy"), Json()) && !spends(*find_action("refine_put"), Json()));
    CHECK(!permitted(*find_action("refine_do"), attempt, {"act.refine"}) && permitted(*find_action("refine_do"), attempt, {"act.refine", "read.bag"}));
    CHECK(!permitted(*find_action("card_insert"), Json(), {"act.item", "act.equip", "read.bag"}) && permitted(*find_action("card_insert"), Json(), {"act.refine", "read.bag"}));
    CHECK(!permitted(*find_action("refine_do"), attempt, {"act.item", "act.shop.buy", "read.bag"}) && permitted(*find_action("refine_close"), Json(), {"act.refine"}));
    const Permissions buy{"act.shop.buy"}, sell{"act.shop.sell"};
    CHECK(permitted(*find_action("shop_open"), J(R"({"mode":"buy"})"), buy) && !permitted(*find_action("shop_open"), J(R"({"mode":"sell"})"), buy));
    CHECK(!permitted(*find_action("shop_sell"), Json(), sell)); // also shows the bag: read.bag is missing
    CHECK(permitted(*find_action("shop_close"), Json(), sell));
    CHECK(permitted(*find_action("cast_unit"), J(R"({"target":"self"})"), {"act.skill"}) && !permitted(*find_action("cast_unit"), J(R"({"target":"5:1"})"), {"act.skill"}));
}

static void evidence() {
    const auto& buy = *find_action("shop_buy");
    const auto order = J(R"({"items":[{"itemId":501,"amount":3,"unitPrice":50}],"maxTotal":150})");
    const Belongings before{true, 1000, {{501, 2}}, {}};
    CHECK(compare(buy, order, before, {true, 850, {{501, 5}}, {}}) == Evidence::happened);
    CHECK(compare(buy, order, before, before) == Evidence::nothing_changed);
    CHECK(compare(buy, order, before, {true, 850, {{501, 2}}, {}}) == Evidence::mixed);
    CHECK(compare(buy, order, before, {true, 1000, {{501, 5}}, {}}) == Evidence::mixed);
    CHECK(compare(buy, order, before, {}) == Evidence::none);
    const auto item = J(R"({"itemId":501,"amount":1})");
    CHECK(compare(*find_action("use_item"), item, before, {true, 1000, {{501, 1}}, {}}) == Evidence::happened);
    CHECK(compare(*find_action("use_item"), item, before, {true, 1000, {{501, 4}}, {}}) == Evidence::mixed);
    CHECK(compare(*find_action("cart_take"), item, {true, 0, {}, {{501, 1}}}, {true, 0, {{501, 1}}, {}}) == Evidence::happened);
    CHECK(compare(*find_action("move_to"), Json(), before, before) == Evidence::none);
    // The material tells whether the smith tried; how it ended shows in the bag, and is not told by the ticket.
    const auto& refine = *find_action("refine_do");
    const auto attempt = J(R"({"index":7,"itemId":1201,"material":984,"maxTotal":2000})");
    const Belongings ready{true, 5000, {{1201, 1}, {984, 3}}, {}};
    CHECK(compare(refine, attempt, ready, {true, 3000, {{1201, 1}, {984, 2}}, {}}) == Evidence::happened);
    CHECK(compare(refine, attempt, ready, {true, 3000, {{984, 2}}, {}}) == Evidence::happened);
    CHECK(compare(refine, attempt, ready, ready) == Evidence::nothing_changed);
    const auto card = J(R"({"index":7,"itemId":2302,"cardIndex":8,"cardItemId":4003})");
    CHECK(compare(*find_action("card_insert"), card, {true, 0, {{4003, 1}, {2302, 1}}, {}}, {true, 0, {{2302, 1}}, {}}) == Evidence::happened);
    const auto swap = J(R"({"rows":[{"row":0,"itemId":984,"amount":2}],"maxTotal":0})");
    CHECK(compare(*find_action("barter_buy"), swap, {true, 0, {{756, 10}}, {}}, {true, 0, {{984, 2}}, {}}) == Evidence::happened);
    CHECK(compare(*find_action("barter_buy"), swap, {true, 0, {{756, 10}}, {}}, {true, 0, {{756, 10}}, {}}) == Evidence::nothing_changed);
}

static void tickets() {
    Ledger ledger;
    Ticket t;
    t.operation_id = "a1";
    t.plugin = "p";
    t.character = "c";
    t.spec = find_action("use_item");
    auto& kept = ledger.add(t);
    CHECK(ledger.by_operation("c", "p", "a1") == &kept && !ledger.by_operation("c", "q", "a1") && !ledger.by_operation("d", "p", "a1"));
    CHECK(ledger.settle(kept, State::Sent, "", 10) && ledger.settle(kept, State::Unknown, "Timeout", 20));
    CHECK(ledger.unsettled("c", Lock::item) == &kept && !ledger.unsettled("c", Lock::money) && ledger.open_count("p") == 0);
    ledger.forget_old(1e9, 1000);
    CHECK(ledger.by_id(kept.action.ticket_id)); // unknown ones stay
    CHECK(ledger.settle(kept, State::Confirmed, "", 30));
    CHECK(!ledger.settle(kept, State::Rejected, "", 40) && kept.state == State::Confirmed); // one outcome only
    ledger.forget_old(1000, 1000);
    CHECK(ledger.by_operation("c", "p", "a1"));
    ledger.forget_old(1031, 1000);
    CHECK(!ledger.by_operation("c", "p", "a1") && !ledger.by_id("t1"));
}

static SectionPtr records(std::map<std::string, std::string> r) { return std::make_shared<SectionText>(SectionText{true, true, "", std::move(r)}); }

static void streams() {
    Stream s("s1", {"units"});
    CHECK(s.update("units", records({{"50:79", "{}"}}), {}).form == Part::Form::records);
    auto same = s.update("units", records({{"50:79", "{}"}}), 1);
    CHECK(same.form == Part::Form::unchanged && same.revision == 1);
    auto delta = s.update("units", records({{"50:82", "{}"}}), 1);
    CHECK(delta.form == Part::Form::delta && delta.base_revision == 1 && delta.revision == 2);
    CHECK(delta.removed == std::vector<std::string>{"50:79"} && delta.keys == std::vector<std::string>{"50:82"});
    CHECK(s.update("units", records({{"50:82", "{}"}}), 1).form == Part::Form::records); // it says it has an older one
    CHECK(s.update("units", records({{"50:82", "{}"}}), 7).form == Part::Form::records);
    auto away = s.update("units", section_text(std::nullopt), 2);
    std::string big;
    CHECK(away.form == Part::Form::value && paginate({away}, 1000, 1000, big)->front() == R"({"units":{"mode":"full","revision":3,"data":null}})");
    CHECK(s.update("units", records({}), 3).form == Part::Form::records); // from unknown to known and empty

    std::map<std::string, std::string> many;
    for (int i = 0; i < 200; ++i) many["k" + std::to_string(i)] = "{\"v\":\"" + std::string(50, 'x') + "\"}";
    Stream wide("s2", {"bag", "self"});
    const std::vector<Part> parts{wide.update("bag", records(many), {}), wide.update("self", std::make_shared<SectionText>(SectionText{true, false, R"({"hp":1})", {}}), {})};
    for (const std::size_t first : {std::size_t(1000), std::size_t(30), std::size_t(0)}) {
        const auto pages = paginate(parts, first, 1000, big);
        CHECK(pages && pages->size() > 5);
        std::set<std::string> seen;
        int self = 0;
        for (std::size_t i = 0; i < pages->size(); ++i) {
            CHECK((*pages)[i].size() <= std::max<std::size_t>(i ? 1000 : first, 2));
            const auto page = J((*pages)[i]);
            for (const auto& [key, value] : page["bag"]["data"].as_object()) CHECK(seen.insert(key).second);
            self += page.has("self");
        }
        CHECK(seen.size() == 200 && self == 1);
    }
    many["huge"] = "\"" + std::string(2000, 'x') + "\"";
    Stream huge("s3", {"bag"});
    CHECK(!paginate({huge.update("bag", records(many), {})}, 1000, 1000, big) && big == "bag huge");
}

static void event_numbers() {
    EventQueue q;
    std::uint64_t up_to = 0;
    q.push("", "\"type\":\"A\"", false);
    q.push("read.bag", "\"type\":\"B\"", true);
    q.push("", "\"type\":\"C\"", false);
    CHECK(q.wake_after(0) && !q.wake_after(2));
    CHECK(J(q.text_after(0, 1000, up_to)).as_array().size() == 3 && up_to == 3);
    CHECK(J(q.text_after(1, 10, up_to)).as_array().size() == 1 && up_to == 2); // at least one, so it always gets on
    CHECK(q.acknowledge(1) && !q.acknowledge(0) && !q.acknowledge(4));
    CHECK(q.restart([](const std::string& p) { return p.empty(); }) == 1); // read.bag was taken away
    CHECK(q.text_after(1, 1000, up_to) == R"([{"seq":2,"type":"C"}])" && q.last() == 2);
    for (std::size_t i = 0; i <= EventQueue::max_events; ++i) q.push("", "\"type\":\"D\"", false);
    CHECK(q.gap() && !q.acknowledge(q.last()));
    q.restart([](const std::string&) { return true; });
    CHECK(!q.gap() && q.acknowledge(q.delivered()));
}

static void screen() {
    CHECK(clean_text("a\nb\x1b[31m\x7f", 100) == "a b [31m ");
    CHECK(clean_text("\xE2\x80\xAE\xE4\xB8\xAD\xE6\x96\x87\xE2\x80\x8B", 100) == "\xE4\xB8\xAD\xE6\x96\x87");
    CHECK(clean_text("\xE4\xB8\xAD\xE6\x96\x87", 5) == "\xE4\xB8\xAD");
    api::Panel panel;
    CHECK(check_panel(J(R"({"panelId":"main","title":"T\u000aX","controls":[{"id":"go","type":"button","label":"Go"},{"id":"m","type":"select","label":"M","options":["a","b"]}]})"), panel).empty());
    CHECK(panel.title == "T X");
    CHECK(!check_panel(J(R"({"panelId":"ma in","title":"T"})"), panel).empty());
    CHECK(!check_panel(J(R"({"panelId":"m","title":"T","controls":[{"id":"a","type":"slider","label":"x"}]})"), panel).empty());
    CHECK(!check_panel(J(R"({"panelId":"m","title":"T","controls":[{"id":"a","type":"button","label":"x"},{"id":"a","type":"button","label":"x"}]})"), panel).empty());
    const auto controls = J(R"([{"id":"go","type":"button"},{"id":"m","type":"select","options":["a","b"]},{"id":"t","type":"toggle"}])");
    CHECK(check_control_value(controls, "go", "").empty() && !check_control_value(controls, "go", "x").empty());
    CHECK(check_control_value(controls, "m", "b").empty() && !check_control_value(controls, "m", "c").empty());
    CHECK(check_control_value(controls, "t", "true").empty() && !check_control_value(controls, "nope", "").empty());
    Json out;
    {
        Json now = J(R"([{"id":"go","type":"button"},{"id":"on","type":"toggle"},{"id":"plan","type":"select","options":["a","b"]}])");
        const auto before = now.dump();
        for (const char* bad : {R"({"on":"true"})", R"({"plan":"c"})", R"({"go":true})", R"({"nobody":true})", R"([1])"}) CHECK(!check_values(J(bad), now).empty() && now.dump() == before);
        CHECK(check_values(Json(), now).empty() && now.dump() == before);
        CHECK(check_values(J(R"({"on":true,"plan":"b"})"), now).empty() && now.as_array()[1]["value"].as_bool() && now.as_array()[2]["value"].as_string() == "b");
    }
    CHECK(check_rows(J(R"([{"type":"text","text":"a\u0009b"},{"type":"pair","label":"HP","value":3,"tone":"bad"},{"type":"bar","label":"HP","value":null,"max":10},
                          {"type":"table","columns":["a","b"],"rows":[["1",2]]},{"type":"controls","ids":["go"]}])"), controls, out).empty());
    CHECK(out.as_array().size() == 5 && out.as_array()[0]["text"].as_string() == "a b" && out.as_array()[2]["value"].is_null());
    for (const char* bad : {R"([{"type":"html","text":"x"}])", R"([{"type":"text"}])", R"([{"type":"text","text":"x","tone":"pink"}])", R"([{"type":"controls","ids":["other"]}])",
                            R"([{"type":"table","columns":["a"],"rows":[["1","2"]]}])", R"({})"}) CHECK(!check_rows(J(bad), controls, out).empty());
    CHECK(check_marks(J(R"([{"shape":"cell","x":1,"y":2},{"shape":"circle","x":1,"y":2,"radius":9,"label":"r","tone":"warn"},{"shape":"path","cells":[[1,2],[3,4]]}])"), out).empty());
    CHECK(out.as_array().size() == 3 && out.as_array()[0]["tone"].as_string() == "normal");
    for (const char* bad : {R"([{"shape":"circle","x":1,"y":2}])", R"([{"shape":"path"}])", R"([{"shape":"cell","x":1}])", R"([{"shape":"path","cells":[[1]]}])"}) CHECK(!check_marks(J(bad), out).empty());

    CHECK(command_name("/Agent") == "agent" && command_name("a b").empty() && command_name("").empty());
    const auto line = split_command("/agent profile  \"my plan\" x");
    CHECK(line.name == "agent" && line.args == (std::vector<std::string>{"profile", "my plan", "x"}));
    CHECK(split_command("hello /agent").name.empty());
    CHECK(key_text("shift+Ctrl + f9") == "Ctrl+Shift+F9" && key_text("Alt+Ctrl+X") == key_text("ctrl+alt+x") && key_text("F6") == "F6");
    CHECK(key_text("Ctrl").empty() && key_text("Ctrl++") == "Ctrl++" && key_text("").empty() && key_text("A+B").empty());
}

int main() {
    strict_json();
    arguments();
    evidence();
    tickets();
    streams();
    event_numbers();
    screen();
    if (!failures) std::cout << "plugin logic ok\n";
    return failures ? 1 : 0;
}
