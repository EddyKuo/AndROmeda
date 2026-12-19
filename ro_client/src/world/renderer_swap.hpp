#pragma once
// The renderer swap of world.cpp enter() as a template, so the failure paths
// are unit-tested without OpenGL (ro_client/tests/renderer_swap_test.cpp).
//
// review client#1: a map that fails to load leaves the old map drawn, never a
// null renderer (the frame code dereferences World::renderer without a
// check). With the HD pack the old renderer is freed before the new one is
// built (hd_pack.hpp: two maps' HD textures at once peaked at 2.3-2.5 GB),
// so on failure it has to be built again. That rebuild can fail for the same
// reason the new map did (memory, the GL driver), so it is tried with the HD
// layer first and then without it.

#include <exception>
#include <memory>

namespace renderer_swap {

// Builds the next renderer with build_new(). When `release_first`, `current`
// is reset before that. If build_new() throws and `current` was released,
// rebuild_old(true), then rebuild_old(false) (true: with the HD layer as
// set; false: without it) refill `current`, and the exception from
// build_new() is rethrown. Without `release_first`, `current` is left alone.
template<class Renderer, class BuildNew, class RebuildOld>
[[nodiscard]] std::unique_ptr<Renderer> build(std::unique_ptr<Renderer>& current, bool release_first,
                                              BuildNew&& build_new, RebuildOld&& rebuild_old) {
    if (release_first) current.reset();
    try {
        return build_new();
    } catch (...) {
        if (release_first) {
            for (const bool with_hd : {true, false}) {
                try {
                    current = rebuild_old(with_hd);
                    break;
                } catch (...) {
                    // try the next way; the error that is reported is build_new()'s
                }
            }
        }
        throw;
    }
}

} // namespace renderer_swap
