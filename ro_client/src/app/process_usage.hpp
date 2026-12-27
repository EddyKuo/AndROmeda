#pragma once

// What the operating system has given this process. Zeros where it is not known (other systems than Windows).
#include <cstdint>

namespace client {

struct ProcessUsage {
    std::uint64_t private_bytes = 0, working_set = 0; // memory
    std::uint64_t gpu_bytes = 0;                      // of this process on the graphics card, with what the driver keeps
    unsigned handles = 0, gdi_objects = 0, user_objects = 0, threads = 0;
};

[[nodiscard]] ProcessUsage process_usage();

} // namespace client
