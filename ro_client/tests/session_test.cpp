// Login worker channel and command-line checks (review client#18, #19, full A9).
#include "app/client_options.hpp"
#include "app/frame_step.hpp"
#include "net/login_channel.hpp"

#include <chrono>
#include <cmath>
#include <limits>
#include <future>
#include <iostream>
#include <stdexcept>
#include <string>
#include <thread>
#include <vector>

namespace {

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

// review client#19: a PIN request made after the window closed must not wait.
void test_channel() {
    {
        login_channel::Channel channel;
        channel.cancel();
        auto worker = std::async(std::launch::async, [&] { return channel.ask("ask", 1, 7); });
        require(worker.wait_for(std::chrono::seconds(5)) == std::future_status::ready,
                "a request after cancel() returns at once");
        require(worker.get().empty() && !channel.request, "an empty answer, nothing queued");
    }
    {
        // A request queued (not shown) when the window closes gets "".
        login_channel::Channel channel;
        auto worker = std::async(std::launch::async, [&] { return channel.ask("ask", 1, 7); });
        for (int i = 0; i < 500; ++i) {
            {
                std::lock_guard lock(channel.mutex);
                if (channel.request) break;
            }
            std::this_thread::sleep_for(std::chrono::milliseconds(10));
        }
        channel.cancel();
        require(worker.wait_for(std::chrono::seconds(5)) == std::future_status::ready, "the queued request is answered");
        require(worker.get().empty(), "with an empty PIN");
    }
    {
        // The screen answers a shown request as before.
        login_channel::Channel channel;
        auto worker = std::async(std::launch::async, [&] { return channel.ask("ask", 1, 7); });
        std::shared_ptr<login_channel::PinRequest> shown;
        for (int i = 0; i < 500 && !shown; ++i) {
            {
                std::lock_guard lock(channel.mutex);
                if (channel.request) {
                    shown = channel.request;
                    shown->shown = true;
                    channel.request.reset();
                }
            }
            if (!shown) std::this_thread::sleep_for(std::chrono::milliseconds(10));
        }
        require(shown && shown->seed == 7, "the request arrives");
        shown->answer.set_value("1234");
        require(worker.get() == "1234", "the typed PIN goes back");
    }
}

client::Options parse(std::vector<std::string> args) {
    args.insert(args.begin(), "ro_client");
    std::vector<char*> argv;
    for (auto& arg : args) argv.push_back(arg.data());
    const auto options = client::parse(int(argv.size()), argv.data());
    require(options.has_value(), "parsed");
    return *options;
}

bool refused(std::vector<std::string> args) {
    try {
        parse(std::move(args));
        return false;
    } catch (const std::invalid_argument&) {
        return true;
    }
}

// review client#18 / full A9.
void test_options() {
    const auto plain = parse({"--map", "prontera"});
    require(plain.web_host == "127.0.0.1" && plain.web_port == 8888, "default --web-server");
    const auto camera = parse({"--pitch", "40", "--distance", "60", "--yaw", "-30"});
    require(camera.pitch == 40 && camera.distance == 60, "usual camera values pass");
    require(refused({"--pitch", "90"}) && refused({"--pitch", "-90"}) && refused({"--pitch", "nan"}), "--pitch +-90 refused");
    require(refused({"--distance", "0"}) && refused({"--distance", "-5"}), "--distance <= 0 refused");
    require(parse({"--shop-test", "buy:501:3"}).shop_test == "buy:501:3", "--shop-test buy");
    require(!parse({"--shop-test", "sell:909:10"}).shop_test.empty(), "--shop-test sell");
    require(refused({"--shop-test", "buy:501"}) && refused({"--shop-test", "buy"}) &&
                refused({"--shop-test", "trade:501:3"}) && refused({"--shop-test", "buy:abc:3"}) &&
                refused({"--shop-test", "buy:501:"}),
            "--shop-test format checked");
    const auto web = parse({"--web-server", "10.0.0.2:8080"});
    require(web.web_host == "10.0.0.2" && web.web_port == 8080, "--web-server split once");
    require(refused({"--web-server", "localhost"}) && refused({"--web-server", "localhost:abc"}) &&
                refused({"--web-server", "localhost:0"}) && refused({"--web-server", "localhost:70000"}) &&
                refused({"--web-server", ":8080"}),
            "--web-server checked");
}

// review client#11 (user decision 2026-12-08): what only animates takes at
// most 250 ms a frame; walking keeps the whole step (not clamped here).
void test_frame_step() {
    using frame_step::animation;
    require(animation(16.7) == 16.7, "an ordinary frame is unchanged");
    require(animation(250) == 250, "the cap itself is kept");
    require(animation(5000) == 250, "a 5 s stall animates 250 ms");
    require(animation(0) == 0 && animation(-30) == 0, "no step and a clock going back give 0");
    require(animation(std::nan("")) == 0 && animation(std::numeric_limits<double>::infinity()) == 0,
            "NaN and infinity give 0");
    // Over a 5 s stall and 4 normal frames, the map clock moves 250 + 4 x 16
    // ms while the walking clock moves the full 5064 ms.
    double walk = 0, anim = 0;
    for (const double ms : {5000.0, 16.0, 16.0, 16.0, 16.0}) {
        walk += ms;
        anim += animation(ms);
    }
    require(walk == 5064 && anim == 314, "walking keeps the stall, animation does not");
}

} // namespace

int main() {
    try {
        test_channel();
        test_options();
        test_frame_step();
    } catch (const std::exception& error) {
        std::cerr << "FAIL: " << error.what() << '\n';
        return 1;
    }
    std::cout << "session tests passed\n";
    return 0;
}
