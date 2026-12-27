#include "control/control_json.hpp"

#include <charconv>
#include <cmath>
#include <cstdio>

namespace client::control {

namespace {
const Json null_json;
const std::string empty_string;
const Json::Array empty_array;
const Json::Object empty_object;

struct Parser {
    std::string_view s;
    std::size_t i = 0;
    std::string error;
    bool strict = false;

    void ws() {
        while (i < s.size() && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) ++i;
    }
    bool fail(const char* why) {
        if (error.empty()) error = std::string(why) + " at " + std::to_string(i);
        return false;
    }
    bool literal(std::string_view word) {
        if (s.substr(i, word.size()) != word) return fail("bad literal");
        i += word.size();
        return true;
    }
    static void utf8(std::string& out, std::uint32_t cp) {
        if (cp < 0x80) out += char(cp);
        else if (cp < 0x800) out += char(0xC0 | (cp >> 6)), out += char(0x80 | (cp & 0x3F));
        else if (cp < 0x10000) out += char(0xE0 | (cp >> 12)), out += char(0x80 | ((cp >> 6) & 0x3F)), out += char(0x80 | (cp & 0x3F));
        else out += char(0xF0 | (cp >> 18)), out += char(0x80 | ((cp >> 12) & 0x3F)), out += char(0x80 | ((cp >> 6) & 0x3F)), out += char(0x80 | (cp & 0x3F));
    }
    bool hex4(std::uint32_t& v) {
        if (i + 4 > s.size()) return fail("short \\u");
        v = 0;
        for (int k = 0; k < 4; ++k) {
            const char c = s[i++];
            v <<= 4;
            if (c >= '0' && c <= '9') v |= std::uint32_t(c - '0');
            else if (c >= 'a' && c <= 'f') v |= std::uint32_t(c - 'a' + 10);
            else if (c >= 'A' && c <= 'F') v |= std::uint32_t(c - 'A' + 10);
            else return fail("bad \\u");
        }
        return true;
    }
    bool string(std::string& out) {
        ++i; // opening quote
        while (i < s.size()) {
            const char c = s[i++];
            if (c == '"') return true;
            if (static_cast<unsigned char>(c) < 0x20) return fail("control character in string");
            if (c != '\\') {
                out += c;
                continue;
            }
            if (i >= s.size()) break;
            switch (s[i++]) {
            case '"': out += '"'; break;
            case '\\': out += '\\'; break;
            case '/': out += '/'; break;
            case 'b': out += '\b'; break;
            case 'f': out += '\f'; break;
            case 'n': out += '\n'; break;
            case 'r': out += '\r'; break;
            case 't': out += '\t'; break;
            case 'u': {
                std::uint32_t cp = 0;
                if (!hex4(cp)) return false;
                if (cp >= 0xD800 && cp < 0xDC00 && s.substr(i, 2) == "\\u") {
                    i += 2;
                    std::uint32_t low = 0;
                    if (!hex4(low)) return false;
                    if (low >= 0xDC00 && low < 0xE000) cp = 0x10000 + ((cp - 0xD800) << 10) + (low - 0xDC00);
                    else if (strict) return fail("lone surrogate");
                }
                if (strict && cp >= 0xD800 && cp < 0xE000) return fail("lone surrogate");
                utf8(out, cp);
                break;
            }
            default: return fail("bad escape");
            }
        }
        return fail("unterminated string");
    }
    bool value(Json& out, int depth) {
        if (depth > 32) return fail("too deep");
        ws();
        if (i >= s.size()) return fail("unexpected end");
        const char c = s[i];
        if (c == 'n') return literal("null") && (out = Json(), true);
        if (c == 't') return literal("true") && (out = Json(true), true);
        if (c == 'f') return literal("false") && (out = Json(false), true);
        if (c == '"') {
            std::string text;
            if (!string(text)) return false;
            out = Json(std::move(text));
            return true;
        }
        if (c == '[') {
            ++i;
            Json::Array items;
            ws();
            if (i < s.size() && s[i] == ']') return ++i, out = Json(std::move(items)), true;
            while (true) {
                Json item;
                if (!value(item, depth + 1)) return false;
                items.push_back(std::move(item));
                ws();
                if (i < s.size() && s[i] == ',') { ++i; continue; }
                if (i < s.size() && s[i] == ']') { ++i; break; }
                return fail("expected , or ]");
            }
            out = Json(std::move(items));
            return true;
        }
        if (c == '{') {
            ++i;
            Json::Object members;
            ws();
            if (i < s.size() && s[i] == '}') return ++i, out = Json(std::move(members)), true;
            while (true) {
                ws();
                if (i >= s.size() || s[i] != '"') return fail("expected key");
                std::string key;
                if (!string(key)) return false;
                if (strict && members.contains(key)) return fail("duplicate key");
                ws();
                if (i >= s.size() || s[i] != ':') return fail("expected :");
                ++i;
                Json item;
                if (!value(item, depth + 1)) return false;
                members[key] = std::move(item);
                ws();
                if (i < s.size() && s[i] == ',') { ++i; continue; }
                if (i < s.size() && s[i] == '}') { ++i; break; }
                return fail("expected , or }");
            }
            out = Json(std::move(members));
            return true;
        }
        if (c == '-' || (c >= '0' && c <= '9')) {
            const std::size_t start = i;
            if (s[i] == '-') ++i;
            while (i < s.size() && ((s[i] >= '0' && s[i] <= '9') || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) ++i;
            double number = 0;
            const auto text = s.substr(start, i - start);
            const auto [end, ec] = std::from_chars(text.data(), text.data() + text.size(), number);
            if (ec != std::errc{} || end != text.data() + text.size()) return fail("bad number");
            out = Json(number);
            return true;
        }
        return fail("unexpected character");
    }
};

void dump_to(const Json& j, std::string& out) {
    if (j.is_null()) out += "null";
    else if (j.is_bool()) out += j.as_bool() ? "true" : "false";
    else if (j.is_number()) {
        const double n = j.as_number();
        if (!std::isfinite(n)) { out += "null"; return; }
        char buf[32];
        if (n == std::floor(n) && std::abs(n) < 9e15) std::snprintf(buf, sizeof buf, "%.0f", n);
        else std::snprintf(buf, sizeof buf, "%.9g", n);
        out += buf;
    } else if (j.is_string()) out += quote(j.as_string());
    else if (j.is_array()) {
        out += '[';
        bool first = true;
        for (const auto& item : j.as_array()) {
            if (!first) out += ',';
            first = false;
            dump_to(item, out);
        }
        out += ']';
    } else {
        out += '{';
        bool first = true;
        for (const auto& [key, item] : j.as_object()) {
            if (!first) out += ',';
            first = false;
            out += quote(key);
            out += ':';
            dump_to(item, out);
        }
        out += '}';
    }
}
} // namespace

const std::string& Json::as_string() const { return is_string() ? std::get<3>(value_) : empty_string; }
const Json::Array& Json::as_array() const { return is_array() ? *std::get<4>(value_) : empty_array; }
const Json::Object& Json::as_object() const { return is_object() ? *std::get<5>(value_) : empty_object; }

const Json& Json::operator[](const std::string& key) const {
    if (!is_object()) return null_json;
    const auto& members = *std::get<5>(value_);
    const auto found = members.find(key);
    return found == members.end() ? null_json : found->second;
}

bool Json::has(const std::string& key) const { return is_object() && std::get<5>(value_)->contains(key); }

Json& Json::set(const std::string& key, Json value) {
    if (!is_object()) value_ = std::make_shared<Object>();
    else if (std::get<5>(value_).use_count() > 1) value_ = std::make_shared<Object>(*std::get<5>(value_)); // copy on write
    (*std::get<5>(value_))[key] = std::move(value);
    return *this;
}

Json& Json::push(Json value) {
    if (!is_array()) value_ = std::make_shared<Array>();
    else if (std::get<4>(value_).use_count() > 1) value_ = std::make_shared<Array>(*std::get<4>(value_));
    std::get<4>(value_)->push_back(std::move(value));
    return *this;
}

std::string Json::dump() const {
    std::string out;
    dump_to(*this, out);
    return out;
}

namespace {
std::optional<Json> parse_with(Parser p, std::string_view text, std::string* error) {
    Json out;
    if (!p.value(out, 0)) {
        if (error) *error = p.error;
        return std::nullopt;
    }
    p.ws();
    if (p.i != text.size()) {
        if (error) *error = "trailing characters at " + std::to_string(p.i);
        return std::nullopt;
    }
    return out;
}
} // namespace

std::optional<Json> Json::parse(std::string_view text, std::string* error) { return parse_with(Parser{text}, text, error); }

std::optional<Json> Json::parse_strict(std::string_view text, std::string* error) {
    if (!valid_utf8(text)) {
        if (error) *error = "not UTF-8";
        return std::nullopt;
    }
    Parser p{text};
    p.strict = true;
    return parse_with(std::move(p), text, error);
}

// Bytes of the character at i; 0: there is no whole one.
static std::size_t utf8_length(std::string_view s, std::size_t i) {
    const auto c = static_cast<unsigned char>(s[i]);
    const std::size_t more = c < 0x80 ? 0 : c >= 0xC2 && c < 0xE0 ? 1 : (c & 0xF0) == 0xE0 ? 2 : c >= 0xF0 && c < 0xF5 ? 3 : 4;
    if (more == 4 || i + more >= s.size()) return 0;
    std::uint32_t cp = more == 0 ? c : c & (0x3Fu >> more);
    for (std::size_t k = 1; k <= more; ++k) {
        const auto next = static_cast<unsigned char>(s[i + k]);
        if ((next & 0xC0) != 0x80) return 0;
        cp = (cp << 6) | (next & 0x3F);
    }
    if ((more == 2 && cp < 0x800) || (more == 3 && (cp < 0x10000 || cp > 0x10FFFF)) || (cp >= 0xD800 && cp < 0xE000)) return 0;
    return more + 1;
}

bool valid_utf8(std::string_view s) {
    for (std::size_t i = 0; i < s.size();) {
        const auto length = utf8_length(s, i);
        if (length == 0) return false;
        i += length;
    }
    return true;
}

std::string quote(std::string_view s) {
    std::string out = "\"";
    for (std::size_t i = 0; i < s.size(); ++i) {
        const char c = s[i];
        if (static_cast<unsigned char>(c) >= 0x80) {
            // The server cuts long names at a byte: half a character would make the whole message unreadable.
            const auto length = utf8_length(s, i);
            if (length == 0) {
                out += "\xEF\xBF\xBD";
            } else {
                out += s.substr(i, length);
                i += length - 1;
            }
            continue;
        }
        switch (c) {
        case '"': out += "\\\""; break;
        case '\\': out += "\\\\"; break;
        case '\n': out += "\\n"; break;
        case '\r': out += "\\r"; break;
        case '\t': out += "\\t"; break;
        default:
            if (static_cast<unsigned char>(c) < 0x20) {
                char buf[8];
                std::snprintf(buf, sizeof buf, "\\u%04x", unsigned(c));
                out += buf;
            } else {
                out += c;
            }
        }
    }
    return out + '"';
}

std::string base64(const std::uint8_t* data, std::size_t size) {
    static constexpr char table[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    std::string out;
    out.reserve((size + 2) / 3 * 4);
    for (std::size_t i = 0; i < size; i += 3) {
        const std::uint32_t a = data[i], b = i + 1 < size ? data[i + 1] : 0, c = i + 2 < size ? data[i + 2] : 0;
        const std::uint32_t triple = (a << 16) | (b << 8) | c;
        out += table[(triple >> 18) & 63];
        out += table[(triple >> 12) & 63];
        out += i + 1 < size ? table[(triple >> 6) & 63] : '=';
        out += i + 2 < size ? table[triple & 63] : '=';
    }
    return out;
}

} // namespace client::control
