#include "plugins/plugin_ui.hpp"

#include <algorithm>
#include <cctype>
#include <cstdint>
#include <set>

namespace client::plugins {

namespace {

constexpr std::size_t max_controls = 32, max_options = 64, max_rows = 200, max_columns = 8, max_table_rows = 100, max_marks = 256, max_cells = 1024;

bool one_of(const Json& value, std::initializer_list<const char*> words) {
    return value.is_string() && std::any_of(words.begin(), words.end(), [&](const char* w) { return value.as_string() == w; });
}

// tone defaults to normal; anything else unknown is refused.
std::string copy_tone(const Json& from, Json& to) {
    if (!from.has("tone")) return to.set("tone", "normal"), "";
    if (!one_of(from["tone"], {"normal", "good", "warn", "bad", "dim"})) return "tone is not one of normal, good, warn, bad, dim";
    to.set("tone", from["tone"]);
    return "";
}

// Shown as text; a number stays a number.
bool copy_shown(const Json& from, const std::string& key, Json& to, std::size_t max_bytes) {
    const Json& v = from[key];
    if (v.is_string()) to.set(key, clean_text(v.as_string(), max_bytes));
    else if (v.is_number() || v.is_null()) to.set(key, v);
    else return false;
    return true;
}

bool cell(const Json& v) { return v.is_number() && v.as_number() >= 0 && v.as_number() <= 4095 && v.as_number() == double(int(v.as_number())); }

} // namespace

std::string clean_text(const std::string& text, std::size_t max_bytes) {
    std::string out;
    for (std::size_t i = 0; i < text.size();) {
        const auto c = static_cast<unsigned char>(text[i]);
        const std::size_t size = c < 0x80 ? 1 : c < 0xE0 ? 2 : c < 0xF0 ? 3 : 4;
        const std::string_view one = std::string_view(text).substr(i, size);
        i += size;
        std::uint32_t cp = size == 1 ? c : c & (0xFFu >> (size + 1));
        for (std::size_t k = 1; k < one.size(); ++k) cp = (cp << 6) | (static_cast<unsigned char>(one[k]) & 0x3F);
        // Zero width and direction marks could hide or turn round what the player reads.
        if ((cp >= 0x200B && cp <= 0x200F) || (cp >= 0x202A && cp <= 0x202E) || (cp >= 0x2060 && cp <= 0x2069) || cp == 0xFEFF) continue;
        const bool control = cp < 0x20 || (cp >= 0x7F && cp < 0xA0) || cp == 0x2028 || cp == 0x2029;
        if (out.size() + (control ? 1 : one.size()) > max_bytes) break;
        if (control) out += ' ';
        else out += one;
    }
    return out;
}

bool plain_id(const std::string& id, std::size_t max_bytes) {
    return !id.empty() && id.size() <= max_bytes && std::all_of(id.begin(), id.end(), [](char c) {
        return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.' || c == ':';
    });
}

std::string check_panel(const Json& params, game_api::Panel& out) {
    if (!plain_id(params["panelId"].as_string())) return "panelId must be 1 to 64 letters, digits, _ - . :";
    if (!params["title"].is_string()) return "title must be text";
    out.panel_id = params["panelId"].as_string();
    out.title = clean_text(params["title"].as_string(), 96);
    out.controls = Json(Json::Array{});
    out.rows = Json(Json::Array{});
    if (!params["controls"].is_array() && !params["controls"].is_null()) return "controls must be a list";
    if (params["controls"].as_array().size() > max_controls) return "more than 32 controls";
    std::set<std::string> ids;
    for (const auto& c : params["controls"].as_array()) {
        if (!plain_id(c["id"].as_string())) return "a control id must be 1 to 64 letters, digits, _ - . :";
        if (!ids.insert(c["id"].as_string()).second) return "a control id is used twice";
        if (!one_of(c["type"], {"button", "select", "toggle"})) return "a control type is not one of button, select, toggle";
        if (!c["label"].is_string()) return "a control label must be text";
        Json control;
        control.set("id", c["id"]).set("type", c["type"]).set("label", clean_text(c["label"].as_string(), 96));
        if (c["type"].as_string() == "select") {
            if (!c["options"].is_array() || c["options"].as_array().empty() || c["options"].as_array().size() > max_options) return "a select needs 1 to 64 options";
            Json options = Json(Json::Array{});
            for (const auto& o : c["options"].as_array()) {
                // The chosen text goes back to the plugin as it is, so it must not need cleaning.
                if (!o.is_string() || clean_text(o.as_string(), 96) != o.as_string()) return "an option must be one short line of text";
                options.push(o);
            }
            control.set("options", options);
        }
        out.controls.push(control);
    }
    return "";
}

std::string check_values(const Json& values, Json& controls) {
    if (values.is_null()) return "";
    if (!values.is_object()) return "values must be an object";
    Json next{Json::Array{}};
    std::size_t used = 0;
    for (auto c : controls.as_array()) {
        const auto& value = values[c["id"].as_string()];
        if (!value.is_null()) {
            const auto type = c["type"].as_string();
            const auto& options = c["options"].as_array();
            const bool fits = type == "toggle"   ? value.is_bool()
                              : type == "select" ? value.is_string() && std::ranges::any_of(options, [&](const Json& o) {
                                    return o.as_string() == value.as_string();
                                })
                                                 : false;
            if (!fits) return "a value does not fit its control";
            c.set("value", value);
            ++used;
        }
        next.push(c);
    }
    if (used != values.as_object().size()) return "a value is for a control that is not there";
    controls = std::move(next);
    return "";
}

std::string check_rows(const Json& rows, const Json& controls, Json& out) {
    out = Json(Json::Array{});
    if (!rows.is_array()) return "rows must be a list";
    if (rows.as_array().size() > max_rows) return "more than 200 rows";
    for (const auto& r : rows.as_array()) {
        Json row;
        row.set("type", r["type"]);
        std::string why;
        if (one_of(r["type"], {"text"})) {
            if (!r["text"].is_string()) return "a text row needs text";
            row.set("text", clean_text(r["text"].as_string(), 512));
            why = copy_tone(r, row);
        } else if (one_of(r["type"], {"pair"})) {
            if (!copy_shown(r, "label", row, 96) || !copy_shown(r, "value", row, 256)) return "a pair row needs label and value";
            why = copy_tone(r, row);
        } else if (one_of(r["type"], {"bar"})) {
            if (!copy_shown(r, "label", row, 96)) return "a bar row needs a label";
            // null: not known, drawn as such
            if (!(r["value"].is_number() || r["value"].is_null()) || !(r["max"].is_number() || r["max"].is_null())) return "a bar row needs numbers";
            row.set("value", r["value"]).set("max", r["max"]);
            why = copy_tone(r, row);
        } else if (one_of(r["type"], {"table"})) {
            const auto& columns = r["columns"].as_array();
            if (columns.empty() || columns.size() > max_columns) return "a table needs 1 to 8 columns";
            if (!r["rows"].is_array() || r["rows"].as_array().size() > max_table_rows) return "a table has at most 100 rows";
            Json head = Json(Json::Array{}), body = Json(Json::Array{});
            for (const auto& c : columns) head.push(clean_text(c.as_string(), 96));
            for (const auto& line : r["rows"].as_array()) {
                if (!line.is_array() || line.as_array().size() != columns.size()) return "a table row does not match its columns";
                Json cells = Json(Json::Array{});
                for (const auto& v : line.as_array()) {
                    if (v.is_string()) cells.push(clean_text(v.as_string(), 256));
                    else if (v.is_number() || v.is_null()) cells.push(v);
                    else return "a table cell must be text or a number";
                }
                body.push(cells);
            }
            row.set("columns", head).set("rows", body);
        } else if (one_of(r["type"], {"controls"})) {
            if (!r["ids"].is_array() || r["ids"].as_array().size() > max_controls) return "a controls row needs ids";
            for (const auto& id : r["ids"].as_array()) {
                const bool known = std::any_of(controls.as_array().begin(), controls.as_array().end(),
                                               [&](const Json& c) { return id.is_string() && c["id"].as_string() == id.as_string(); });
                if (!known) return "a controls row names a control that is not registered";
            }
            row.set("ids", r["ids"]);
        } else {
            return "a row type is not one of text, pair, bar, table, controls";
        }
        if (!why.empty()) return why;
        out.push(row);
    }
    return "";
}

std::string check_marks(const Json& marks, Json& out) {
    out = Json(Json::Array{});
    if (!marks.is_array()) return "marks must be a list";
    if (marks.as_array().size() > max_marks) return "more than 256 marks";
    std::size_t cells = 0;
    for (const auto& m : marks.as_array()) {
        Json mark;
        mark.set("shape", m["shape"]);
        if (one_of(m["shape"], {"path"})) {
            if (!m["cells"].is_array() || m["cells"].as_array().empty()) return "a path needs cells";
            cells += m["cells"].as_array().size();
            if (cells > max_cells) return "more than 1024 path cells";
            for (const auto& c : m["cells"].as_array()) {
                if (c.as_array().size() != 2 || !cell(c.as_array()[0]) || !cell(c.as_array()[1])) return "a path cell must be [x, y]";
            }
            mark.set("cells", m["cells"]);
        } else if (one_of(m["shape"], {"cell", "circle"})) {
            if (!cell(m["x"]) || !cell(m["y"])) return "a mark needs x and y";
            mark.set("x", m["x"]).set("y", m["y"]);
        } else {
            return "a shape is not one of cell, circle, path";
        }
        if (m["shape"].as_string() == "circle" || !m["radius"].is_null()) {
            if (!m["radius"].is_number() || m["radius"].as_number() < 0 || m["radius"].as_number() > 100) return "radius must be 0 to 100";
            mark.set("radius", m["radius"]);
        }
        if (!m["label"].is_null()) {
            if (!m["label"].is_string()) return "label must be text";
            mark.set("label", clean_text(m["label"].as_string(), 64));
        }
        if (const auto why = copy_tone(m, mark); !why.empty()) return why;
        out.push(mark);
    }
    return "";
}

std::string check_control_value(const Json& controls, const std::string& control_id, const std::string& value) {
    for (const auto& c : controls.as_array()) {
        if (c["id"].as_string() != control_id) continue;
        const auto& type = c["type"].as_string();
        if (type == "button") return value.empty() ? "" : "a button has no value";
        if (type == "toggle") return value == "true" || value == "false" ? "" : "a toggle is true or false";
        const auto& options = c["options"].as_array();
        return std::any_of(options.begin(), options.end(), [&](const Json& o) { return o.as_string() == value; }) ? "" : "not one of the options";
    }
    return "no such control";
}

std::string command_name(const std::string& text) {
    std::string name = text.starts_with('/') ? text.substr(1) : text;
    if (name.empty() || name.size() > 32) return "";
    for (auto& c : name) {
        c = char(std::tolower(static_cast<unsigned char>(c)));
        if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-')) return "";
    }
    return name;
}

CommandLine split_command(const std::string& line) {
    CommandLine out;
    if (!line.starts_with('/')) return out;
    const auto end = line.find(' ');
    out.name = command_name(line.substr(0, end));
    if (out.name.empty() || end == std::string::npos) return out;
    std::string word;
    bool quoted = false, any = false;
    for (std::size_t i = end + 1; i <= line.size(); ++i) {
        if (i == line.size() || (line[i] == ' ' && !quoted)) {
            if (any && out.args.size() < 16) out.args.push_back(clean_text(word, 256));
            word.clear();
            any = false;
        } else if (line[i] == '"') {
            quoted = !quoted;
            any = true;
        } else {
            word += line[i];
            any = true;
        }
    }
    return out;
}

std::string key_text(const std::string& text) {
    bool ctrl = false, alt = false, shift = false;
    std::string key, part;
    for (std::size_t i = 0; i <= text.size(); ++i) {
        if (i < text.size() && (text[i] != '+' || part.empty())) {
            if (text[i] != ' ') part += char(std::toupper(static_cast<unsigned char>(text[i])));
            continue;
        }
        if (part.empty() || !key.empty()) return ""; // a modifier after the key, or nothing between two '+'
        if (part == "CTRL") ctrl = true;
        else if (part == "ALT") alt = true;
        else if (part == "SHIFT") shift = true;
        else key = part;
        part.clear();
    }
    if (key.empty() || key.size() > 24 || std::any_of(key.begin(), key.end(), [](char c) { return static_cast<unsigned char>(c) < 0x21 || static_cast<unsigned char>(c) > 0x7E; })) return "";
    return std::string(ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + key;
}

} // namespace client::plugins
