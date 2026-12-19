#include "windows/navigation.hpp"

#include <algorithm>
#include <cctype>
#include <cmath>
#include <limits>
#include <map>
#include <optional>
#include <queue>
#include <set>
#include <tuple>

std::string normalize_map(std::string name) {
    for (auto& c : name) c = char(std::tolower(static_cast<unsigned char>(c)));
    for (const char* ext : {".gat", ".rsw", ".gnd"}) {
        if (name.ends_with(ext)) name.resize(name.size() - 4);
    }
    return name;
}

namespace {

constexpr int walk_link = 200;

bool service(int type) { return type >= 201 && type <= 205; }

double distance(int x1, int y1, int x2, int y2) { return std::hypot(double(x1 - x2), double(y1 - y2)); }

// Lexicographic cost of MapPathFinder.js isBetterConnection: hops, then
// service links count against a route, then the walked distance.
struct Cost {
    int hops = 0, services = 0;
    double walk = 0;
    bool operator<(const Cost& o) const { return std::tie(hops, services, walk) < std::tie(o.hops, o.services, o.walk); }
};

} // namespace

bool Navigator::start(const WorldInfoDb& db, const std::string& from_map, ro::GridPoint cell, const std::string& raw_to,
                      int to_x, int to_y, bool services, std::string display) {
    const std::string start = normalize_map(from_map), goal = normalize_map(raw_to);
    struct Node {
        Cost cost;
        int x = 0, y = 0;    // where the map was entered
        std::string prev;    // the map before
        std::size_t link = 0; // the link used to get here
    };
    std::map<std::string, Node> best;
    using Item = std::tuple<Cost, std::string>;
    const auto later = [](const Item& a, const Item& b) { return std::get<0>(b) < std::get<0>(a); };
    std::priority_queue<Item, std::vector<Item>, decltype(later)> open(later);
    best[start] = {{}, int(cell.x), int(cell.y), {}, 0};
    open.push(Item{Cost{}, start});
    std::set<std::string> done;
    while (!open.empty()) {
        const auto [cost, map] = open.top();
        open.pop();
        if (!done.insert(map).second) continue;
        if (map == goal) break;
        const auto here = best[map];
        const auto [first, last] = db.links_by_map.equal_range(map);
        for (auto it = first; it != last; ++it) {
            const auto& link = db.links[it->second];
            if (link.type != walk_link && !(services && service(link.type))) continue;
            if (allow && !allow(link)) continue;
            const std::string next = normalize_map(link.to_map);
            if (next.empty() || next == map || done.contains(next)) continue;
            Cost c = cost;
            c.hops += 1;
            c.services += service(link.type) ? 1 : 0;
            c.walk += distance(here.x, here.y, link.x, link.y);
            const auto found = best.find(next);
            if (found == best.end() || c < found->second.cost) {
                best[next] = {c, link.to_x, link.to_y, map, it->second};
                open.push({c, next});
            }
        }
    }
    if (!best.contains(goal)) return false;

    // Walk back from the goal.
    std::vector<Step> steps;
    {
        Step last;
        last.map = goal;
        if (to_x > 0 && to_y > 0) {
            last.x = to_x, last.y = to_y;
        } else {
            // No coordinates: arriving on the map is enough (roBrowserLegacy
            // NavigationEra.js getIncomingNavigationMapPoint takes the
            // incoming link's destination).
            last.x = best[goal].x, last.y = best[goal].y;
        }
        steps.push_back(last);
    }
    for (std::string map = goal; map != start;) {
        const auto& node = best[map];
        const auto& link = db.links[node.link];
        Step s;
        s.map = node.prev;
        s.x = link.x, s.y = link.y;
        s.to_map = map, s.to_x = link.to_x, s.to_y = link.to_y;
        s.type = link.type;
        if (service(link.type)) s.label = link.label;
        s.link = int(node.link);
        steps.push_back(s);
        map = node.prev;
    }
    std::ranges::reverse(steps);
    steps_ = std::move(steps);
    display_ = std::move(display);
    target_map_ = goal;
    target_x_ = to_x, target_y_ = to_y;
    services_ = services;
    arrived_ = false;
    current_ = 0;
    map_ = start;
    walk_from_ = walk_to_ = {~0u, ~0u};
    ++version;
    return true;
}

void Navigator::stop() {
    steps_.clear();
    display_.clear();
    target_map_.clear();
    current_ = -1;
    arrived_ = false;
    walk_.clear();
    ++version;
}

void Navigator::update(const WorldInfoDb& db, const std::string& raw_map, ro::GridPoint cell) {
    if (steps_.empty()) return;
    const std::string map = normalize_map(raw_map);
    if (map != map_) {
        map_ = map;
        int index = -1;
        for (std::size_t i = 0; i < steps_.size(); ++i) {
            if (steps_[i].map == map) index = int(i);
        }
        if (index < 0) {
            // Off the route (another warp, a teleport): plan again from here
            // (Navigation.js requestNavigationRecalculateFromPlayer).
            const auto display = display_;
            if (!start(db, map, cell, target_map_, target_x_, target_y_, services_, display)) {
                current_ = -1;
                ++version;
            }
            return;
        }
        current_ = index;
        walk_from_ = {~0u, ~0u};
        ++version;
    }
    // Arrived: on the last map, within 3 cells of the goal (or anywhere on
    // it without coordinates). 推論: roBrowserLegacy clears the footsteps as
    // the hero passes them; the 3-cell radius is this client's own.
    if (!arrived_ && current_ == int(steps_.size()) - 1) {
        const auto& last = steps_.back();
        const bool no_goal = target_x_ <= 0 || target_y_ <= 0;
        if (no_goal || distance(int(cell.x), int(cell.y), last.x, last.y) <= 3) {
            arrived_ = true;
            ++version;
        }
    }
}

namespace {

// A portal cell itself is often not walkable: the nearest walkable cell
// around it (within 3 cells), or nothing.
std::optional<ro::GridPoint> approach(const ro::GatMap& gat, int gx, int gy) {
    if (gx < 0 || gy < 0 || gx >= int(gat.width()) || gy >= int(gat.height())) return std::nullopt;
    const ro::GridPoint goal{std::uint32_t(gx), std::uint32_t(gy)};
    if (gat.tile(goal).walkable()) return goal;
    std::optional<ro::GridPoint> target;
    double nearest = std::numeric_limits<double>::max();
    for (int dy = -3; dy <= 3; ++dy) {
        for (int dx = -3; dx <= 3; ++dx) {
            const int x = gx + dx, y = gy + dy;
            if (x < 0 || y < 0 || x >= int(gat.width()) || y >= int(gat.height())) continue;
            if (!gat.tile({std::uint32_t(x), std::uint32_t(y)}).walkable()) continue;
            const double d = std::hypot(dx, dy);
            if (d < nearest) nearest = d, target = ro::GridPoint{std::uint32_t(x), std::uint32_t(y)};
        }
    }
    return target;
}

} // namespace

// Walkable areas joined by 4-neighbour steps. GatMap::find_path takes a
// diagonal only when both straight neighbours are walkable, so two cells have
// a walk between them exactly when they share a region here.
void Navigator::label_regions(const ro::GatMap& gat) {
    // The same GatMap address can come back for the next map: key on the name too.
    if (regions_of_ == &gat && regions_map_ == map_ && regions_.size() == std::size_t(gat.width()) * gat.height()) return;
    regions_of_ = &gat;
    regions_map_ = map_;
    const std::size_t w = gat.width(), h = gat.height();
    regions_.assign(w * h, -1);
    int next = 0;
    std::vector<std::size_t> stack;
    for (std::size_t start = 0; start < w * h; ++start) {
        if (regions_[start] >= 0 || !gat.tile({std::uint32_t(start % w), std::uint32_t(start / w)}).walkable()) continue;
        regions_[start] = next;
        stack.push_back(start);
        while (!stack.empty()) {
            const std::size_t c = stack.back();
            stack.pop_back();
            const std::size_t x = c % w, y = c / w;
            const auto visit = [&](std::size_t nx, std::size_t ny) {
                const std::size_t n = ny * w + nx;
                if (regions_[n] >= 0 || !gat.tile({std::uint32_t(nx), std::uint32_t(ny)}).walkable()) return;
                regions_[n] = next;
                stack.push_back(n);
            };
            if (x > 0) visit(x - 1, y);
            if (x + 1 < w) visit(x + 1, y);
            if (y > 0) visit(x, y - 1);
            if (y + 1 < h) visit(x, y + 1);
        }
        ++next;
    }
}

int Navigator::region(const ro::GatMap& gat, ro::GridPoint cell) const {
    if (cell.x >= gat.width() || cell.y >= gat.height()) return -1;
    return regions_[std::size_t(cell.y) * gat.width() + cell.x];
}

// No walk from the hero to the step's goal on this map: the map is split
// into areas joined only by portals back into the same map (prt_maze01..03,
// the Labyrinth Forest, whose rooms are linked by warps in rAthena
// npc/warps/dungeons/prt_maze.txt). A Dijkstra over those portals, by
// straight-line walk plus a fixed cost per warp; returns the portal cell to
// walk to first.
std::optional<ro::GridPoint> Navigator::via_portal(const ro::GatMap& gat, const WorldInfoDb& db, ro::GridPoint hero,
                                                   ro::GridPoint target) {
    label_regions(gat);
    const int goal_region = region(gat, target);
    if (goal_region < 0) return std::nullopt;
    struct Portal {
        ro::GridPoint enter, leave;
    };
    std::vector<Portal> portals;
    const auto [first, last] = db.links_by_map.equal_range(map_);
    for (auto it = first; it != last; ++it) {
        const auto& link = db.links[it->second];
        if (link.type != walk_link || normalize_map(link.to_map) != map_) continue;
        if (allow && !allow(link)) continue;
        const auto enter = approach(gat, link.x, link.y);
        const auto leave = approach(gat, link.to_x, link.to_y);
        if (enter && leave) portals.push_back({*enter, *leave});
    }
    // Nodes: the hero (index n) and where each portal leaves you (0..n-1).
    constexpr double warp_cost = 10; // 推論: any warp costs more than a few steps
    const std::size_t n = portals.size();
    std::vector<double> cost(n + 1, std::numeric_limits<double>::max());
    std::vector<int> first_portal(n + 1, -1);
    std::vector<bool> done(n + 1, false);
    const auto at = [&](std::size_t i) { return i == n ? hero : portals[i].leave; };
    cost[n] = 0;
    double best = std::numeric_limits<double>::max();
    int best_first = -1;
    for (;;) {
        std::size_t u = n + 1;
        for (std::size_t i = 0; i <= n; ++i) {
            if (!done[i] && cost[i] < std::numeric_limits<double>::max() && (u > n || cost[i] < cost[u])) u = i;
        }
        if (u > n || cost[u] >= best) break;
        done[u] = true;
        const auto here = at(u);
        const int r = region(gat, here);
        if (r == goal_region) {
            const double total = cost[u] + distance(int(here.x), int(here.y), int(target.x), int(target.y));
            if (total < best) best = total, best_first = first_portal[u];
        }
        for (std::size_t v = 0; v < n; ++v) {
            if (done[v] || region(gat, portals[v].enter) != r) continue;
            const double c = cost[u] + warp_cost +
                             distance(int(here.x), int(here.y), int(portals[v].enter.x), int(portals[v].enter.y));
            if (c < cost[v]) cost[v] = c, first_portal[v] = u == n ? int(v) : first_portal[u];
        }
    }
    if (best_first < 0) return std::nullopt;
    return portals[std::size_t(best_first)].enter;
}

const std::vector<ro::GridPoint>& Navigator::walk(const ro::GatMap& gat, ro::GridPoint hero, const WorldInfoDb& db) {
    if (current_ < 0 || current_ >= int(steps_.size())) {
        walk_.clear();
        return walk_;
    }
    const auto& step = steps_[std::size_t(current_)];
    ro::GridPoint goal{std::uint32_t(std::max(0, step.x)), std::uint32_t(std::max(0, step.y))};
    if (hero == walk_from_ && goal == walk_to_) return walk_;
    walk_from_ = hero, walk_to_ = goal;
    walk_.clear();
    if (goal.x >= gat.width() || goal.y >= gat.height() || hero.x >= gat.width() || hero.y >= gat.height()) return walk_;
    const auto target = approach(gat, int(goal.x), int(goal.y));
    if (!target) return walk_;
    walk_ = gat.find_path(hero, *target);
    if (walk_.empty()) {
        if (const auto portal = via_portal(gat, db, hero, *target)) walk_ = gat.find_path(hero, *portal);
    }
    return walk_;
}
