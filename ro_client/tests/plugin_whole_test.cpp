// plugins: make_plugin_host() with nothing faked but the game: the real host and its socket, the real launcher
// and a child process, the consent, the saved grants and the attach file. Argument: ro_plugin_child.
#include "plugin_fakes.hpp"

#include "app/client_options.hpp"
#include "plugins/attach_host.hpp"
#include "plugins/make_plugin_host.hpp"
#include "plugins/plugin_permissions.hpp"
#include "plugins/plugin_process.hpp"
#include "plugins/private_file.hpp"

#include <chrono>
#include <filesystem>
#include <fstream>
#include <iterator>
#include <thread>

namespace fs = std::filesystem;
using namespace fakes;

#ifdef _WIN32
namespace {

std::string read(const fs::path& file) {
    std::ifstream in(file, std::ios::binary);
    return {std::istreambuf_iterator<char>(in), {}};
}

struct Client {
    std::unique_ptr<api::PluginHost> host;
    Game game;
    std::chrono::steady_clock::time_point begin = std::chrono::steady_clock::now();
    Client(const client::Options& options, const HostPlaces& places) : host(make_plugin_host(options, places, make_host)) {}
    template <class Done>
    bool until(Done done, int seconds = 15) {
        const auto end = std::chrono::steady_clock::now() + std::chrono::seconds(seconds);
        while (std::chrono::steady_clock::now() < end) {
            host->pump(game, 1000 + std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - begin).count());
            if (done()) return true;
            std::this_thread::sleep_for(std::chrono::milliseconds(2));
        }
        return false;
    }
    std::string state() const { return host->plugins().at(0).state; }
};

void whole(const fs::path& root, const fs::path& child) {
    const auto folder = root / path_from("外掛 程式") / "ro-test";
    fs::create_directories(folder);
    fs::copy_file(child, folder / "child.exe");
    std::ofstream(folder / "plugin.json") << R"({"id":"ro-test","name":"測試","version":"1.0.0","client_api":{"major":1},"args":["speak"],
        "executable":{"windows":"child.exe","linux":"child.exe","macos":"child.exe"},"permissions":["read.self","ui.panel"],"optional_permissions":["act.move"]})";
    const HostPlaces places{folder.parent_path(), root / "data", root / "data" / "p.plugins.json"};
    const auto heard = folder / "heard.txt";
    client::Options options;
    options.online = true, options.plugins = {"ro-test"};

    { // Not allowed yet: nothing runs, and the reason is in the player's words.
        Client c(options, places);
        CHECK(c.host && login_consent(c.host.get())->visible());
        c.until([] { return false; }, 1);
        CHECK(!fs::exists(heard) && !c.host->plugins().at(0).last_error.empty());
        CHECK(c.host->plugins().at(0).last_error.find(permission_label("read.self")) != std::string::npos);
        CHECK(c.host->plugins().at(0).last_error.find("read.self") == std::string::npos);
        login_consent(c.host.get())->refuse();
        c.until([] { return false; }, 1);
        CHECK(!fs::exists(heard) && c.host->plugins().at(0).permissions.empty());
    }
    { // Allowed on the login screen: the program starts and is let in.
        Client c(options, places);
        login_consent(c.host.get())->allow();
        CHECK(c.until([&] { return read(heard).find('\n') != std::string::npos; }));
        const auto line = read(heard);
        CHECK(line.starts_with("{") && J(line.substr(0, line.find('\n')))["ok"].as_bool());
        c.host->stop("ro-test");
        CHECK(c.until([&] { return c.state() != "Quiescing" && c.state() != "Observing"; }));
        CHECK(read(heard).find("plugin.shutdown") != std::string::npos);
        fs::remove(heard);
        c.host->start("ro-test");
        CHECK(c.until([&] { return read(heard).find('\n') != std::string::npos; })); // and once more
        c.host->shutdown();
    }
    remove_file(heard);
    { // The grant was saved: started without a question.
        Client c(options, places);
        CHECK(!login_consent(c.host.get())->visible());
        CHECK(c.until([&] { return read(heard).find('\n') != std::string::npos; }));
        c.host->shutdown();
    }
    remove_file(heard);
    const auto attach_file = root / path_from("接 頭.json");
    const auto outside = [&] { // an outside program that reads the file, as ro-agent --launch does
        const auto info = J(read(attach_file));
        Manifest manifest;
        manifest.id = "ro-test", manifest.entrypoint = "child.exe", manifest.folder = folder, manifest.args = {"speak"};
        std::string error;
        return make_launcher(root / "outside")->launch(manifest, {std::uint16_t(info["port"].as_number()), info["token"].as_string(), info["instanceId"].as_string(),
                                                       info["pluginId"].as_string(), "", ""}, error);
    };
    options.plugin_attach = path_utf8(attach_file);
    { // --plugin-attach FILE: nothing is launched; the file lets one program in and is then gone.
        Client c(options, places);
        CHECK(c.until([&] { return fs::exists(attach_file); }) && !fs::exists(heard));
        const auto program = outside();
        CHECK(program && c.until([&] { return read(heard).find("\"ok\":true") != std::string::npos; }));
        CHECK(c.until([&] { return !fs::exists(attach_file); }));
        c.host->shutdown();
    }
    CHECK(!fs::exists(attach_file));
    remove_file(heard);
    options.plugin_attach.clear(), options.plugins.clear();
    { // The same from the window, for a client that was started without flags.
        Client c(options, places);
        c.until([] { return false; }, 1);
        CHECK(!fs::exists(heard)); // installed is not running
        dynamic_cast<AttachHost&>(*c.host).offer_attach("ro-test");
        fs::path offered;
        CHECK(c.until([&] {
            for (const auto& entry : fs::directory_iterator(places.root / "runtime" / "instances")) {
                if (entry.path().extension() == ".connect") offered = entry.path();
            }
            return !offered.empty();
        }));
        CHECK(J(read(offered))["pluginId"].as_string() == "ro-test" && !fs::exists(heard));
        c.host->stop("ro-test");
        CHECK(c.until([&] { return !fs::exists(offered); })); // no longer waiting: no file
        c.host->shutdown();
    }
}

} // namespace

int main(int argc, char** argv) {
    if (argc < 2) return 2;
    const auto root = fs::absolute(path_from("plugin_whole_test 檔案"));
    fs::remove_all(root);
    try {
        whole(root, fs::absolute(argv[1]));
    } catch (const std::exception& error) {
        std::cerr << "exception: " << error.what() << '\n';
        ++failures;
    }
    std::error_code ignored;
    fs::remove_all(root, ignored);
    if (!failures) std::cout << "plugin whole ok\n";
    return failures ? 1 : 0;
}
#else
int main() { return 0; } // starting programs is implemented for Windows only
#endif
