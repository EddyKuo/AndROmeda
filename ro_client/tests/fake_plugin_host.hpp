// A game_api::PluginHost for the tests: shows what it is given and remembers what it is told.
#pragma once

#include "game_api/host_api.hpp"
#include "plugins/attach_host.hpp"

#include <algorithm>
#include <string>
#include <vector>

struct FakePluginHost final : client::game_api::PluginHost, client::plugins::AttachHost {
    using Json = client::control::Json;
    std::vector<client::game_api::PluginRow> rows;
    std::vector<client::game_api::Panel> shown;
    client::game_api::Limits money;
    std::string source;
    Json marks;
    std::vector<std::string> calls;
    std::vector<std::string> commands, keys; // registered by a plugin
    mutable int reads = 0;

    void pump(client::game_api::GamePort&, double) override {}
    void player_acted(client::game_api::Input) override {}
    void emergency_stop() override { calls.push_back("emergency"); }
    void shutdown() override {}
    std::vector<client::game_api::PluginRow> plugins() const override { return ++reads, rows; }
    void start(const std::string& id) override { calls.push_back("start " + id); }
    void stop(const std::string& id) override { calls.push_back("stop " + id); }
    void pause(const std::string& id) override { calls.push_back("pause " + id); }
    void offer_attach(const std::string& id) override { calls.push_back("attach " + id); }
    void start_own(const std::string& id) override { calls.push_back("start " + id); }
    void confirm_active(const std::string& id, bool accept) override { calls.push_back((accept ? "accept " : "refuse ") + id); }
    void set_permission(const std::string& id, const std::string& name, bool on) override {
        calls.push_back(id + " " + name + (on ? " on" : " off"));
        for (auto& row : rows) {
            if (row.id != id) continue;
            std::erase(row.permissions, name);
            if (on) row.permissions.push_back(name);
        }
    }
    client::game_api::Limits limits() const override { return money; }
    void set_limits(const client::game_api::Limits& limits) override { money = limits, calls.push_back("limits"); }
    std::string settings_source() const override { return source; }
    std::vector<client::game_api::Panel> panels() const override { return shown; }
    void panel_control(const std::string& plugin, const std::string& panel, const std::string& control, std::uint64_t revision,
                       const std::string& value) override {
        calls.push_back(plugin + "/" + panel + "/" + control + " r" + std::to_string(revision) + " '" + value + "'");
    }
    Json overlay() const override { return marks; }
    bool local_command(const std::string& line) override {
        const auto name = line.substr(1, line.find(' ') - 1);
        if (std::ranges::find(commands, name) == commands.end()) return false;
        calls.push_back("command " + line);
        return true;
    }
    bool key_pressed(const std::string& key, bool by_hand) override {
        if (std::ranges::find(keys, key) == keys.end()) return false;
        calls.push_back((by_hand ? "key " : "script key ") + key);
        return true;
    }
};
