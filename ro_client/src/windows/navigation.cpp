#include "windows/navigation.hpp"

#include <algorithm>
#include <cctype>
#include <cmath>
#include <functional>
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


// 推論: a warp inside a map costs as much as walking 10 cells (via_portal's warp_cost).
constexpr double warp_cost = 10;

// gps-regions: each way out of the (map, region) node: a link to another
// map arrives in its to_region; a warp back into the same map moves to
// another area of it. Region -1 (unknown) on either side matches any area.
template <class Visit>
void for_each_edge(const WorldInfoDb& db, const std::string& map, int region, bool services,
                   const std::function<bool(const WorldInfoDb::Link&)>& allow, Visit visit) {
    const auto [first, last] = db.links_by_map.equal_range(map);
    for (auto it = first; it != last; ++it) {
        const auto& link = db.links[it->second];
        if (link.type != walk_link && !(services && service(link.type))) continue;
        if (allow && !allow(link)) continue;
        if (region >= 0 && link.from_region >= 0 && link.from_region != region) continue;
        const std::string next = normalize_map(link.to_map);
        if (next.empty()) continue;
        const bool inside = next == map;
        // A warp inside the map only helps between two known, different areas.
        if (inside && (region < 0 || link.to_region < 0 || link.to_region == region)) continue;
        visit(it->second, link, Navigator::Node{next, link.to_region}, inside);
    }
}

// The area of a cell, after approach() (a portal or NPC cell is often blocked).
int area_of(const ro::GatMap* gat, int x, int y) {
    if (!gat) return -1;
    const auto cell = approach(*gat, x, y);
    return cell ? Navigator::walk_region(*gat, *cell) : -1;
}

// Somebody behind a counter stands in a room without a door (the blacksmiths' guildsman, ein_in01 18,28): the cell
// nearest to him in a room that does have one, or that the hero is in. rathena answers a click from AREA_SIZE + 1 cells
// (npc_checknear); half of that keeps him in sight. nullopt: his room has a way in, or nothing is near enough.
constexpr int counter_cells = 7;

std::optional<ro::GridPoint> before_the_counter(const WorldInfoDb& db, const std::string& map, const ro::GatMap& gat,
                                                int room, int x, int y, int own_room) {
    std::set<int> open;
    if (own_room >= 0) open.insert(own_room);
    for (const auto& link : db.links) {
        if (link.to_region >= 0 && normalize_map(link.to_map) == map) open.insert(link.to_region);
    }
    if (open.empty() || open.contains(room)) return std::nullopt;
    std::vector<std::tuple<double, int, int>> cells;
    for (int cy = std::max(0, y - counter_cells); cy <= std::min(int(gat.height()) - 1, y + counter_cells); ++cy) {
        for (int cx = std::max(0, x - counter_cells); cx <= std::min(int(gat.width()) - 1, x + counter_cells); ++cx) {
            cells.emplace_back(distance(cx, cy, x, y), cx, cy);
        }
    }
    std::ranges::sort(cells);
    for (const auto& [_, cx, cy] : cells) {
        const ro::GridPoint cell{std::uint32_t(cx), std::uint32_t(cy)};
        if (gat.tile(cell).walkable() && open.contains(Navigator::walk_region(gat, cell))) return cell;
    }
    return std::nullopt;
}

} // namespace

int Navigator::walk_region(const ro::GatMap& gat, ro::GridPoint cell) {
    const std::size_t w = gat.width(), h = gat.height();
    if (cell.x >= w || cell.y >= h || !gat.tile(cell).walkable()) return -1;
    std::vector<bool> seen(w * h, false);
    std::vector<std::size_t> stack{std::size_t(cell.y) * w + cell.x};
    seen[stack.back()] = true;
    std::size_t smallest = stack.back();
    while (!stack.empty()) {
        const std::size_t c = stack.back();
        stack.pop_back();
        smallest = std::min(smallest, c);
        const std::size_t x = c % w, y = c / w;
        const auto visit = [&](std::size_t nx, std::size_t ny) {
            const std::size_t n = ny * w + nx;
            if (seen[n] || !gat.tile({std::uint32_t(nx), std::uint32_t(ny)}).walkable()) return;
            seen[n] = true;
            stack.push_back(n);
        };
        if (x > 0) visit(x - 1, y);
        if (x + 1 < w) visit(x + 1, y);
        if (y > 0) visit(x, y - 1);
        if (y + 1 < h) visit(x, y + 1);
    }
    return int(smallest);
}

std::set<Navigator::Node> Navigator::reachable(const WorldInfoDb& db, const std::string& map, int region,
                                               const std::function<bool(const WorldInfoDb::Link&)>& allow,
                                               bool services) {
    std::set<Node> seen{{normalize_map(map), region}};
    std::vector<Node> open{*seen.begin()};
    while (!open.empty()) {
        const auto node = open.back();
        open.pop_back();
        for_each_edge(db, node.first, node.second, services, allow,
                      [&](std::size_t, const WorldInfoDb::Link&, const Node& next, bool) {
                          if (seen.insert(next).second) open.push_back(next);
                      });
    }
    return seen;
}

bool Navigator::start(const WorldInfoDb& db, const std::string& from_map, ro::GridPoint cell, const std::string& raw_to,
                      int to_x, int to_y, bool services, std::string display) {
    const std::string start = normalize_map(from_map), goal = normalize_map(raw_to);
    // gps-regions: the areas of the start and goal cells, when the .gat is at hand.
    const int start_region = area_of(gat_of ? gat_of(start) : nullptr, int(cell.x), int(cell.y));
    int goal_region = -1, goal_x = to_x, goal_y = to_y;
    if (const auto* gat = to_x > 0 && to_y > 0 && gat_of ? gat_of(goal) : nullptr) {
        goal_region = area_of(gat, to_x, to_y);
        const int own_room = goal == start ? start_region : -1;
        if (goal_region >= 0) {
            if (const auto cell = before_the_counter(db, goal, *gat, goal_region, to_x, to_y, own_room)) {
                goal_region = walk_region(*gat, *cell);
                goal_x = int(cell->x), goal_y = int(cell->y);
            }
        }
    }
    struct Record {
        Cost cost;
        int x = 0, y = 0;     // where the area was entered
        Node prev;            // the node before
        std::size_t link = 0; // the link used to get here
        bool inside = false;  // a warp inside the same map
    };
    std::map<Node, Record> best;
    using Item = std::tuple<Cost, Node>;
    const auto later = [](const Item& a, const Item& b) { return std::get<0>(b) < std::get<0>(a); };
    const Node from{start, start_region};
    // The cheapest way to the area of the goal; -1: to any area of its map.
    const auto plan = [&](int area) -> std::optional<Node> {
        best.clear();
        best[from] = {{}, int(cell.x), int(cell.y), {}, 0, false};
        std::priority_queue<Item, std::vector<Item>, decltype(later)> open(later);
        open.push(Item{Cost{}, from});
        std::set<Node> done;
        while (!open.empty()) {
            const auto [cost, node] = open.top();
            open.pop();
            if (!done.insert(node).second) continue;
            if (node.first == goal && (area < 0 || node.second < 0 || node.second == area)) return node;
            const auto here = best[node];
            for_each_edge(db, node.first, node.second, services, allow,
                          [&](std::size_t index, const WorldInfoDb::Link& link, const Node& next, bool inside) {
                              if (done.contains(next)) return;
                              Cost c = cost;
                              c.hops += inside ? 0 : 1;
                              c.services += service(link.type) ? 1 : 0;
                              c.walk += distance(here.x, here.y, link.x, link.y) + (inside ? warp_cost : 0);
                              const auto found = best.find(next);
                              if (found == best.end() || c < found->second.cost) {
                                  best[next] = {c, link.to_x, link.to_y, node, index, inside};
                                  open.push({c, next});
                              }
                          });
        }
        return std::nullopt;
    };
    auto reached = plan(goal_region);
    if (!reached && goal_region >= 0 && goal != start) {
        // The links and this .gat do not agree on the areas: any way onto the map is better than none.
        reached = plan(-1);
    }
    if (!reached) return false;

    // Walk back from the goal; warps inside a map make no step (walk()
    // finds them again with via_portal).
    std::vector<Step> steps;
    {
        Step last;
        last.map = goal;
        if (to_x > 0 && to_y > 0) {
            last.x = goal_x, last.y = goal_y;
        } else {
            // No coordinates: arriving on the map is enough (roBrowserLegacy
            // NavigationEra.js getIncomingNavigationMapPoint takes the
            // incoming link's destination).
            last.x = best[*reached].x, last.y = best[*reached].y;
        }
        steps.push_back(last);
    }
    for (Node node = *reached; node != from;) {
        const auto& record = best[node];
        if (!record.inside) {
            const auto& link = db.links[record.link];
            Step s;
            s.map = record.prev.first;
            s.x = link.x, s.y = link.y;
            s.to_map = node.first, s.to_x = link.to_x, s.to_y = link.to_y;
            s.type = link.type;
            if (service(link.type)) s.label = link.label;
            s.link = int(record.link);
            steps.push_back(s);
        }
        node = record.prev;
    }
    std::ranges::reverse(steps);
    steps_ = std::move(steps);
    // A map named by its code only (a plugin's trip): the player reads its title.
    display_ = normalize_map(display) == goal ? db.map_name(goal) : std::move(display);
    target_map_ = goal;
    target_x_ = to_x, target_y_ = to_y;
    services_ = services;
    arrived_ = false;
    current_ = 0;
    if (map_ != start) forget_refused();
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
        forget_refused();
        // gps-regions: a route can pass a map twice (two areas of it): the
        // next step on this map after the current one, else any.
        int index = -1;
        for (std::size_t i = std::size_t(std::max(current_ + 1, 0)); i < steps_.size() && index < 0; ++i) {
            if (steps_[i].map == map) index = int(i);
        }
        for (std::size_t i = 0; i < steps_.size() && index < 0; ++i) {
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
        // The area's number is its first cell in this scan: the smallest
        // index, as walk_region and the datagen give it.
        next = int(start);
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
                                                   ro::GridPoint target, double* cells) {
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
    if (cells) *cells = best;
    return portals[std::size_t(best_first)].enter;
}

int Navigator::cells_between(const ro::GatMap* gat, const WorldInfoDb& db, const std::string& map, ro::GridPoint from,
                             ro::GridPoint to) {
    const int straight = int(std::lround(distance(int(from.x), int(from.y), int(to.x), int(to.y))));
    if (!gat) return straight;
    const auto start = approach(*gat, int(from.x), int(from.y)), end = approach(*gat, int(to.x), int(to.y));
    if (!start || !end) return straight;
    if (const auto path = gat->find_path(*start, *end); !path.empty()) return int(path.size()) - 1;
    map_ = map;
    double cells = 0;
    return via_portal(*gat, db, *start, *end, &cells) ? int(std::lround(cells)) : straight;
}

std::optional<Navigator::Walk> Navigator::cells_left(const WorldInfoDb& db, ro::GridPoint hero, bool leg_only) const {
    if (current_ < 0 || current_ >= int(steps_.size())) return std::nullopt;
    Navigator aside; // via_portal labels the areas of the map it looks at
    aside.allow = allow;
    Walk out;
    auto here = hero;
    for (std::size_t i = std::size_t(current_); i < steps_.size(); ++i) {
        const auto& step = steps_[i];
        // Anywhere on the last map: getting there is enough.
        const bool nowhere = i + 1 == steps_.size() && (target_x_ <= 0 || target_y_ <= 0);
        const ro::GridPoint goal{std::uint32_t(std::max(0, step.x)), std::uint32_t(std::max(0, step.y))};
        if (!nowhere) out.all += aside.cells_between(gat_of ? gat_of(step.map) : nullptr, db, step.map, here, goal);
        if (int(i) == current_) out.leg = out.all;
        if (leg_only) break;
        here = {std::uint32_t(std::max(0, step.to_x)), std::uint32_t(std::max(0, step.to_y))};
    }
    return out;
}

void Navigator::forget_refused() {
    refused_.clear();
    learned_.reset();
    regions_of_ = nullptr;
    walk_from_ = walk_to_ = {~0u, ~0u};
}

void Navigator::refuse(const ro::GatMap& gat, ro::GridPoint cell) {
    if (std::ranges::find(refused_, cell) == refused_.end()) refused_.push_back(cell);
    // From the map as it is now: an ice wall may have come or gone since the last one.
    learned_ = gat;
    for (const auto& wall : refused_) learned_->set_terrain(wall, 1);
    regions_of_ = nullptr;
    walk_from_ = walk_to_ = {~0u, ~0u};
}

// From prontera 47,228, where a house lets one out, the straight way leads back over its door at 50,228: in and out for
// ever (seen with a mage, 2026-12-25). A warp that holds the start or the end cannot be gone round.
std::vector<ro::GridPoint> Navigator::round_warps(const ro::GatMap& gat, std::vector<ro::GridPoint> path) {
    shunned_.clear();
    if (path.empty() || !warps_of) return path;
    const auto hero = path.front(), goal = path.back();
    for (const auto& warp : warps_of(map_)) {
        if (!warp.covers(hero) && !warp.covers(goal)) shunned_.push_back(warp);
    }
    const auto on_warp = [&](ro::GridPoint c) {
        return std::ranges::any_of(shunned_, [&](const Warp& w) { return w.covers(c); });
    };
    if (std::ranges::none_of(path, on_warp)) return path;
    auto walled = gat;
    for (const auto& warp : shunned_) {
        for (int y = std::max(0, warp.y - warp.ry); y <= std::min(int(gat.height()) - 1, warp.y + warp.ry); ++y) {
            for (int x = std::max(0, warp.x - warp.rx); x <= std::min(int(gat.width()) - 1, warp.x + warp.rx); ++x) {
                walled.set_terrain({std::uint32_t(x), std::uint32_t(y)}, 1);
            }
        }
    }
    if (auto round = walled.find_path(hero, goal); !round.empty()) return round;
    shunned_.clear();
    return path;
}

bool Navigator::enters_warp(const ro::GatMap& gat, ro::GridPoint from, ro::GridPoint to) const {
    if (shunned_.empty()) return false;
    const auto way = gat.find_path(from, to, ro::PathRules::rathena);
    return std::ranges::any_of(way, [&](ro::GridPoint c) {
        return std::ranges::any_of(shunned_, [&](const Warp& w) { return w.covers(c); });
    });
}

std::vector<ro::GridPoint> Navigator::plan_walk(const ro::GatMap& gat, ro::GridPoint hero, ro::GridPoint goal,
                                                const WorldInfoDb& db) {
    const auto target = approach(gat, int(goal.x), int(goal.y));
    if (!target) return {};
    // The server can put the hero on a cell that is a wall in the client's .gat: the walk starts beside it.
    const auto start = approach(gat, int(hero.x), int(hero.y));
    if (!start) return {};
    auto path = gat.find_path(*start, *target);
    inner_portal_.reset();
    if (path.empty()) {
        inner_portal_ = via_portal(gat, db, *start, *target);
        if (inner_portal_) path = gat.find_path(*start, *inner_portal_);
    }
    path = round_warps(gat, std::move(path));
    if (!path.empty() && *start != hero) path.insert(path.begin(), hero);
    return path;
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
    if (learned_) {
        walk_ = plan_walk(*learned_, hero, goal, db);
        if (!walk_.empty()) return walk_;
        // Nothing left without them: they may have been refused for another reason.
        forget_refused();
        walk_from_ = hero, walk_to_ = goal;
    }
    walk_ = plan_walk(gat, hero, goal, db);
    return walk_;
}
