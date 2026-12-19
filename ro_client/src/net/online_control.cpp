// control: skill events for the control socket's record (docs/2-dev/21-client/215-mcp-checklist.md MCP-04).
// Every skill the hero sends gets an action_id here; the server's answers
// (cast, failure, use, hit, ground, cast cancel) carry it when they can be
// told apart. The protocol has no request ID: CZ_USE_SKILL is answered by
// ZC_USESKILL_ACK / ZC_ACK_TOUSESKILL / ZC_USE_SKILL / ZC_NOTIFY_SKILL with
// the skill and the source only (rathena clif.cpp clif_skillcasting,
// clif_skill_fail, clif_skill_nodamage, clif_skill_damage). So an answer is
// matched by source (the hero), skill and time, oldest open request first;
// with more than one open request for the skill it is marked "uncertain"
// and the candidates are listed.
#include "net/online.hpp"

namespace client {

using control::Json;

namespace {
// How long a request waits for its answer before it is forgotten. inference:
// longer than any cast time plus the server round trip seen in the sweeps.
constexpr double open_ms = 15000;
// Hits after the final answer (multi-hit, delayed damage) still go to it
// for this long. inference.
constexpr double late_ms = 5000;
} // namespace

void Online::control_note(const char* type, Json data) {
    if (control_log) control_log->add(type, std::move(data), double(SDL_GetTicks()), control_frame);
}

void Online::control_skill_attempt(std::uint16_t skill, std::uint32_t target, std::optional<ro::GridPoint> cell,
                                   std::uint16_t level, const char* refused) {
    if (!control_log) return;
    Json data;
    data.set("skill", skill).set("name", skill_name(skill)).set("level", level).set("source", self());
    if (cell) data.set("cell", Json(Json::Array{int(cell->x), int(cell->y)}));
    else data.set("target", target);
    if (refused) {
        // Not sent: the client itself stopped it (no link, dead, not learned).
        data.set("sent", false).set("reason", refused);
    } else {
        const auto id = ++control_next_action_;
        control_actions_.push_back({id, skill, double(SDL_GetTicks()), false});
        data.set("sent", true).set("action_id", id);
    }
    control_note("skill_use", std::move(data));
}

void Online::control_skill_event(const char* type, std::uint16_t skill, std::uint32_t source, bool final, Json data) {
    if (!control_log) return;
    const double now = double(SDL_GetTicks());
    std::erase_if(control_actions_, [&](const ControlAction& a) { return now - a.sent_ms > open_ms + late_ms; });
    data.set("skill", skill).set("name", skill_name(skill)).set("source", source).set("self", source == self());
    if (source == self()) {
        std::vector<ControlAction*> open, late;
        for (auto& a : control_actions_) {
            if (a.skill != skill) continue;
            if (!a.done && now - a.sent_ms <= open_ms) open.push_back(&a);
            else if (a.done && now - a.done_ms <= late_ms) late.push_back(&a);
        }
        if (!open.empty()) {
            data.set("action_id", open.front()->id).set("attribution", open.size() == 1 ? "matched" : "uncertain");
            if (open.size() > 1) {
                Json ids = Json(Json::Array{});
                for (const auto* a : open) ids.push(a->id);
                data.set("candidates", ids);
            }
            if (final) open.front()->done = true, open.front()->done_ms = now;
        } else if (!late.empty()) {
            data.set("action_id", late.back()->id).set("attribution", "after_result");
        } else {
            data.set("attribution", "none"); // a skill the hero did not ask for (auto spell, item, combo)
        }
    } else {
        data.set("attribution", "other");
    }
    control_note(type, std::move(data));
}

} // namespace client
