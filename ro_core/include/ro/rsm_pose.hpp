#pragma once

#include "ro/rsm.hpp"

namespace ro {

using ModelMatrix = std::array<float, 16>;

struct ModelUvSample {
    std::int32_t material, type;
    float value;
};

struct ModelNodePose {
    ModelMatrix matrix;
    std::vector<ModelUvSample> uv;
};

// Converts wall-clock milliseconds to the file-native time sample_rsm takes.
[[nodiscard]] double rsm_time_from_ms(const RsmModel& model, double milliseconds);

// Samples file-native animation time (frames for modern RSM, milliseconds
// for legacy RSM). Matrices are column-major and remain in model space.
[[nodiscard]] std::vector<ModelNodePose> sample_rsm(const RsmModel& model,
                                                    double time, bool loop);

} // namespace ro
