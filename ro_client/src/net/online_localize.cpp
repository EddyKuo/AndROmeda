#include "net/online_localize.hpp"

#include "locale/server_words.hpp"
#include "net/online.hpp"

namespace client {

void localize_server_words(Online& online) {
    const auto* table = online.twro_text;
    const auto change = [](std::string& text, std::string chinese) {
        if (text == chinese) return false;
        text = std::move(chinese);
        return true;
    };
    bool quests = false;
    for (auto& [id, quest] : online.window_data.quests) {
        for (auto& goal : quest.objectives) {
            if (goal.mob_id && server_words::any_monster(table, goal.mob_id, goal.sent)) goal.mob_id = 0, quests = true; // no Poring is meant
            quests |= change(goal.mob_name,
                             server_words::hunting_target(table, goal.mob_id, goal.sent, online.world_info.map_title));
        }
    }
    if (quests) ++online.window_data.quest_version;

    // The own companions' windows have the name in a packet of its own; the unit in sight has it in Chinese.
    const auto mate = [&](std::uint32_t id, std::string& text) {
        const auto unit = online.actors().find(id);
        return unit != online.actors().end() && unit->second.server_name == text && change(text, unit->second.info.name);
    };
    auto& own = online.window_data;
    if (mate(own.pet.gid, own.pet.name)) ++own.pet_version;
    if (mate(own.homun.gid, own.homun.name)) ++own.homun_version;
    if (mate(own.merc.gid, own.merc.name)) ++own.merc_version;

    auto& instance = online.memorial.instance;
    if (change(instance.name, server_words::name(table, instance.name))) ++online.memorial.version;

    auto& world = online.world_info;
    bool clan = change(world.clan.name, server_words::name(table, world.clan.name));
    clan |= change(world.clan.master, server_words::name(table, world.clan.master));
    for (auto* names : {&world.clan.allies, &world.clan.antagonists}) {
        for (auto& one : *names) clan |= change(one, server_words::name(table, one));
    }
    if (clan) ++world.clan_version;
    if (world.sense && world.sense->name.empty() && table) {
        if (const auto* chinese = table->monster(world.sense->job)) {
            world.sense->name = *chinese;
            ++world.sense_version;
        }
    }

    // A letter of the server itself has its words in msgstringtable; one of a player stays as it was written.
    auto& mail = online.mail_refine;
    const auto letter = [&](std::string& sender, std::string& title) {
        if (!server_words::of_the_server(sender, title)) return false;
        const bool changed = change(title, server_words::letter(title, online.messages));
        return change(sender, server_words::name(table, server_words::message_tags(sender, online.messages))) || changed;
    };
    bool letters = false;
    for (auto& one : mail.mails) letters |= letter(one.sender, one.title);
    if (letters) ++mail.list_version;
    if (mail.opened.known) {
        const bool ours = server_words::of_the_server(mail.opened.sender, mail.opened.title);
        bool opened = letter(mail.opened.sender, mail.opened.title);
        // "(no message)" stands in any letter that was sent without words.
        if (ours || mail.opened.body == "(no message)") opened |= change(mail.opened.body, server_words::letter(mail.opened.body, online.messages));
        if (opened) ++mail.opened_version;
    }
}

} // namespace client
