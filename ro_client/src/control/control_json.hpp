// control: a small JSON value for the control socket (docs/2-dev/21-client/215-mcp-checklist.md MCP-01..03).
// Only what the control protocol needs: null, bool, number, string, array,
// object; parse() rejects anything else and nesting deeper than 32.
#pragma once

#include <cstdint>
#include <map>
#include <memory>
#include <optional>
#include <string>
#include <string_view>
#include <variant>
#include <vector>

namespace client::control {

class Json {
public:
    using Array = std::vector<Json>;
    using Object = std::map<std::string, Json>;

    Json() = default;
    Json(std::nullptr_t) {}
    Json(bool b) : value_(b) {}
    Json(int n) : value_(double(n)) {}
    Json(unsigned n) : value_(double(n)) {}
    Json(long long n) : value_(double(n)) {}
    Json(unsigned long long n) : value_(double(n)) {}
    Json(long n) : value_(double(n)) {}
    Json(unsigned long n) : value_(double(n)) {}
    Json(double n) : value_(n) {}
    Json(float n) : value_(double(n)) {}
    Json(const char* s) : value_(std::string(s)) {}
    Json(std::string s) : value_(std::move(s)) {}
    Json(std::string_view s) : value_(std::string(s)) {}
    Json(Array a) : value_(std::make_shared<Array>(std::move(a))) {}
    Json(Object o) : value_(std::make_shared<Object>(std::move(o))) {}

    [[nodiscard]] bool is_null() const { return value_.index() == 0; }
    [[nodiscard]] bool is_bool() const { return value_.index() == 1; }
    [[nodiscard]] bool is_number() const { return value_.index() == 2; }
    [[nodiscard]] bool is_string() const { return value_.index() == 3; }
    [[nodiscard]] bool is_array() const { return value_.index() == 4; }
    [[nodiscard]] bool is_object() const { return value_.index() == 5; }

    [[nodiscard]] bool as_bool(bool fallback = false) const { return is_bool() ? std::get<1>(value_) : fallback; }
    [[nodiscard]] double as_number(double fallback = 0) const { return is_number() ? std::get<2>(value_) : fallback; }
    [[nodiscard]] const std::string& as_string() const;
    [[nodiscard]] const Array& as_array() const;
    [[nodiscard]] const Object& as_object() const;
    // A member of an object (null when absent or not an object).
    [[nodiscard]] const Json& operator[](const std::string& key) const;
    [[nodiscard]] bool has(const std::string& key) const;
    // Builders: set a member (makes this an object) / append (makes an array).
    Json& set(const std::string& key, Json value);
    Json& push(Json value);

    [[nodiscard]] std::string dump() const;
    // Parses one JSON text; nothing on any error (with the reason in *error).
    static std::optional<Json> parse(std::string_view text, std::string* error = nullptr);
    // The same, also refusing duplicate keys, invalid UTF-8 and lone surrogates (the plugin protocol,
    // docs/2-dev/26-agent/266-plugin-ipc-protocol.md §1).
    static std::optional<Json> parse_strict(std::string_view text, std::string* error = nullptr);

private:
    std::variant<std::monostate, bool, double, std::string, std::shared_ptr<Array>, std::shared_ptr<Object>> value_;
};

bool valid_utf8(std::string_view s);
// JSON string escaping (quotes included).
std::string quote(std::string_view s);
// Standard base64 (RFC 4648), for PNG screenshots.
std::string base64(const std::uint8_t* data, std::size_t size);

} // namespace client::control
