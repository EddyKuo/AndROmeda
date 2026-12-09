#pragma once

// fx-proc: every group of ported rustnarok-client prims (fx_prims/*.hpp).

#include "effects/fx_proc_types.hpp"

#include <memory>
#include <vector>

namespace fx_proc {
[[nodiscard]] std::vector<std::unique_ptr<Prim>> make_prims();
// Whether any group draws this effect ID.
[[nodiscard]] bool prims_handle(int id);
} // namespace fx_proc
