#include "plugins/plugin_stream.hpp"

#include <cmath>

namespace client::plugins {

using control::quote;

SectionPtr section_text(const std::optional<game_api::Section>& section) {
    auto out = std::make_shared<SectionText>();
    if (!section) return out;
    out->present = true;
    out->keyed = section->keyed;
    if (section->keyed) {
        for (const auto& [key, record] : section->records) out->records.emplace(key, record.dump());
    } else {
        out->value = section->value.dump();
    }
    return out;
}

Part Stream::update(const std::string& name, const SectionPtr& now, std::optional<std::uint64_t> known) {
    auto& base = bases_[name];
    const bool same = base.data && *base.data == *now;
    const bool based = base.data && known && *known == base.revision;
    Part part;
    part.name = name;
    part.data = now;
    part.base_revision = base.revision;
    if (!same) ++base.revision;
    part.revision = base.revision;
    if (based && same) {
        part.form = Part::Form::unchanged;
    } else if (now->keyed && based && base.data->present && base.data->keyed) {
        part.form = Part::Form::delta;
        for (const auto& [key, text] : base.data->records) {
            if (!now->records.contains(key)) part.removed.push_back(key);
        }
        for (const auto& [key, text] : now->records) {
            const auto old = base.data->records.find(key);
            if (old == base.data->records.end() || old->second != text) part.keys.push_back(key);
        }
    } else if (now->keyed) {
        part.form = Part::Form::records;
        for (const auto& [key, text] : now->records) part.keys.push_back(key);
    } else {
        part.form = Part::Form::value; // also "not there now": data null
    }
    base.data = now;
    return part;
}

namespace {

// Builds the sections object of the pages one after another.
class Pages {
public:
    Pages(std::size_t first, std::size_t rest) : budget_(first), rest_(rest) {}
    std::vector<std::string> out;

    bool open(const std::string& name, const std::string& head, const std::string& tail) {
        name_ = name;
        head_ = head;
        tail_ = tail;
        if (!fits(name.size() + head.size() + tail.size() + 8) && !turn()) return false;
        begin();
        return true;
    }
    // One record or removed key; the list it belongs to is chosen by the caller through open().
    bool add(const std::string& text) {
        if (!fits(text.size() + 1)) {
            end();
            if (!turn()) return false;
            begin();
            if (!fits(text.size() + 1)) return false;
        }
        if (!first_item_) page_ += ',';
        first_item_ = false;
        page_ += text;
        return true;
    }
    void end() { page_ += tail_ + "}"; }
    void finish() { out.push_back("{" + page_ + "}"); }

private:
    [[nodiscard]] bool fits(std::size_t more) const { return page_.size() + more + tail_.size() + 4 <= budget_; }
    bool turn() {
        if (page_.empty() && budget_ == rest_) return false; // a fresh page is not enough either
        finish();
        page_.clear();
        budget_ = rest_;
        return fits(name_.size() + head_.size() + 8);
    }
    void begin() {
        if (!page_.empty()) page_ += ',';
        page_ += quote(name_) + ":{" + head_;
        first_item_ = true;
    }
    std::string page_, name_, head_, tail_;
    std::size_t budget_, rest_;
    bool first_item_ = true;
};

} // namespace

std::optional<std::vector<std::string>> paginate(const std::vector<Part>& parts, std::size_t first_budget, std::size_t budget, std::string& too_large) {
    Pages pages(first_budget, budget);
    for (const auto& part : parts) {
        const std::string revision = ",\"revision\":" + std::to_string(part.revision);
        too_large = part.name;
        if (part.form == Part::Form::unchanged) {
            if (!pages.open(part.name, "\"mode\":\"unchanged\"" + revision, "")) return std::nullopt;
            pages.end();
        } else if (part.form == Part::Form::value) {
            if (!pages.open(part.name, "\"mode\":\"full\"" + revision + ",\"data\":" + (part.data->present ? part.data->value : "null"), "")) return std::nullopt;
            pages.end();
        } else {
            const bool delta = part.form == Part::Form::delta;
            const std::string head = delta ? "\"mode\":\"delta\",\"baseRevision\":" + std::to_string(part.base_revision) + revision : "\"mode\":\"full\"" + revision;
            // A section that goes on over several pages repeats its removed keys; they are never in upsert too.
            std::string removed;
            for (const auto& key : part.removed) removed += (removed.empty() ? "" : ",") + quote(key);
            if (!pages.open(part.name, head + (delta ? ",\"removed\":[" + removed + "],\"upsert\":{" : ",\"data\":{"), "}")) return std::nullopt;
            for (const auto& key : part.keys) {
                too_large = part.name + " " + key;
                if (!pages.add(quote(key) + ":" + part.data->records.at(key))) return std::nullopt;
            }
            pages.end();
        }
    }
    pages.finish();
    too_large.clear();
    return std::move(pages.out);
}

void EventQueue::push(std::string permission, std::string text, bool wake) {
    if (events_.size() >= max_events) {
        // Nobody reads: only a full snapshot helps now.
        events_.clear();
        gap_ = true;
    }
    events_.push_back({++last_, std::move(permission), std::move(text), wake});
}

bool EventQueue::acknowledge(std::uint64_t seq) {
    if (gap_ || seq > last_ || (events_.empty() ? seq != last_ : seq + 1 < events_.front().seq)) return false;
    while (!events_.empty() && events_.front().seq <= seq) events_.pop_front();
    delivered_ = std::max(delivered_, seq);
    return true;
}

std::uint64_t EventQueue::restart(const std::function<bool(const std::string&)>& allowed) {
    std::deque<Event> kept;
    std::uint64_t seq = delivered_;
    for (auto& e : events_) {
        if (e.seq <= delivered_ || !allowed(e.permission)) continue;
        e.seq = ++seq;
        kept.push_back(std::move(e));
    }
    events_ = std::move(kept);
    last_ = seq;
    gap_ = false;
    return delivered_;
}

bool EventQueue::wake_after(std::uint64_t seq) const {
    return std::any_of(events_.begin(), events_.end(), [&](const Event& e) { return e.wake && e.seq > seq; });
}

std::string EventQueue::text_after(std::uint64_t seq, std::size_t max_bytes, std::uint64_t& up_to) const {
    std::string out = "[";
    up_to = seq;
    for (const auto& e : events_) {
        if (e.seq <= seq) continue;
        if (up_to != seq && out.size() + e.text.size() + 32 > max_bytes) break;
        out += (out.size() > 1 ? ",{\"seq\":" : "{\"seq\":") + std::to_string(e.seq) + "," + e.text + "}";
        up_to = e.seq;
    }
    return out + "]";
}

std::string event_text(const std::string& type, const std::string& key, const Json& data, double at_ms) {
    std::string out = "\"type\":" + quote(type) + ",\"atMs\":" + Json(std::floor(at_ms)).dump();
    if (!key.empty()) out += ",\"key\":" + quote(key);
    return out + ",\"data\":" + (data.is_object() ? data.dump() : "{}");
}

} // namespace client::plugins
