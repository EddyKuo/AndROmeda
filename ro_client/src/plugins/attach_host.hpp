// plugins: what the plugin window can ask of a host that has connection files (make_plugin_host.cpp) on
// top of game_api::PluginHost: wait for a program that somebody else starts (262 §2 mode 3).
#pragma once

#include <string>

namespace client::plugins {

class AttachHost {
public:
    virtual ~AttachHost() = default;
    // The player's click, or a program that asks for the place of the same plugin (InstanceFiles::take_request).
    // Ends with the program connected, or with PluginHost::stop(id).
    virtual void offer_attach(const std::string& id) = 0;
    // The player's "start": this client launches the program, also after the plugin waited for an outside one. In a
    // client that was itself started by such a program (--plugin-attach, --plugin-ipc-file) it waits for that one
    // again: a second copy, with other settings, would keep it out.
    virtual void start_own(const std::string& id) = 0;
};

} // namespace client::plugins
