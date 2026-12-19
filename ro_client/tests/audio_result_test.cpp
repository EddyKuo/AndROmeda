// Audio::play_result stages without a device (docs/2-dev/21-client/215-mcp-checklist.md MCP-06): missing
// file, a file SDL cannot decode, volume 0, the 100 ms same-sound limit and
// "no device" for a good WAV. The device branches (played, stream_failed)
// need a sound card and are checked live.
#include "audio/audio.hpp"

#include <cstring>
#include <iostream>

static int failures = 0;
#define CHECK(cond)                                                                 \
    do {                                                                            \
        if (!(cond)) {                                                              \
            std::cerr << __FILE__ << ':' << __LINE__ << ": CHECK(" #cond ") failed\n"; \
            ++failures;                                                             \
        }                                                                           \
    } while (0)

// A 16-bit mono PCM WAV of `samples` silent samples at 22050 Hz.
static std::vector<std::byte> tiny_wav(std::uint32_t samples) {
    std::vector<std::byte> out;
    const auto put = [&](const void* data, std::size_t size) {
        const auto* p = static_cast<const std::byte*>(data);
        out.insert(out.end(), p, p + size);
    };
    const auto u32 = [&](std::uint32_t v) { put(&v, 4); };
    const auto u16 = [&](std::uint16_t v) { put(&v, 2); };
    const std::uint32_t data_size = samples * 2;
    put("RIFF", 4), u32(36 + data_size), put("WAVE", 4);
    put("fmt ", 4), u32(16), u16(1), u16(1), u32(22050), u32(22050 * 2), u16(2), u16(16);
    put("data", 4), u32(data_size);
    out.resize(out.size() + data_size);
    return out;
}

int main() {
    Audio audio(
        [](const std::string& path) -> std::optional<std::vector<std::byte>> {
            if (path == "data/wav/good.wav") return tiny_wav(100);
            if (path == "data/wav/broken.wav") return std::vector<std::byte>(40, std::byte{0x41});
            return std::nullopt;
        },
        true); // muted: no device
    using R = Audio::PlayResult;
    CHECK(Audio::path("x.wav") == "data/wav/x.wav");
    CHECK(audio.play_result("nothing.wav", 1, 0) == R::missing);
    CHECK(audio.play_result("broken.wav", 1, 0) == R::decode_failed);
    CHECK(audio.play_result("good.wav", 1, 0) == R::no_device);
    CHECK(audio.play_result("good.wav", 1, 50) == R::throttled_same); // C_SAME_SOUND_DELAY 100 ms
    CHECK(audio.play_result("good.wav", 1, 200) == R::no_device);
    CHECK(audio.play("good.wav", 1, 400)); // the bool wrapper keeps "true without a device"
    CHECK(!audio.play("nothing.wav", 1, 400));
    audio.set_volume(0);
    CHECK(audio.play_result("good.wav", 1, 1000) == R::volume_zero);
    CHECK(std::strcmp(Audio::name(R::throttled_max), "throttled_max") == 0);
    if (failures) {
        std::cerr << failures << " check(s) failed\n";
        return 1;
    }
    std::cout << "audio_result_test: ok\n";
    return 0;
}
