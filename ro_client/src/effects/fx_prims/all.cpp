#include "effects/fx_prims/all.hpp"

#include "effects/fx_prims/group_a.hpp"
#include "effects/fx_prims/group_b.hpp"
#include "effects/fx_prims/group_c.hpp"
#include "effects/fx_prims/group_d.hpp"
#include "effects/fx_prims/group_e.hpp"
#include "effects/fx_prims/group_f.hpp"
#include "effects/fx_prims/group_g.hpp"
#include "effects/fx_prims/group_h.hpp"
#include "effects/fx_prims/group_i.hpp"

#include <algorithm>

namespace fx_proc {

std::vector<std::unique_ptr<Prim>> make_prims() {
    std::vector<std::unique_ptr<Prim>> out;
    out.push_back(make_group_a());
    out.push_back(make_group_b());
    out.push_back(make_group_c());
    out.push_back(make_group_d());
    out.push_back(make_group_e()); // fx-rest
    out.push_back(make_group_f()); // status-fx
    out.push_back(make_group_g()); // Cold Slower (791)
    out.push_back(make_group_h()); // Reverberation (1569, 1594)
    out.push_back(make_group_i()); // client batch 11: 310, 991, 1002
    return out;
}

bool prims_handle(int id) {
    static const auto prims = make_prims();
    return std::ranges::any_of(prims, [id](const auto& prim) { return prim->handles(id); });
}

} // namespace fx_proc
