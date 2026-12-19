#include "ro/char_select.hpp"
#include "ro/pincode.hpp"

#include <algorithm>
#include <cstdio>
#include <cstring>
#include <ctime>

namespace ro::protocol {
namespace {

void need(std::span<const std::uint8_t> p, std::size_t size, const char* what) {
    if (p.size() < size) {
        throw ProtocolError(std::string(what) + ": " + std::to_string(p.size()) + " bytes, expected at least " +
                            std::to_string(size));
    }
}

std::uint16_t get16(std::span<const std::uint8_t> p, std::size_t at) { return std::uint16_t(p[at] | p[at + 1] << 8); }
std::uint32_t get32(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint32_t(get16(p, at)) | std::uint32_t(get16(p, at + 2)) << 16;
}

void put16(Bytes& b, std::size_t at, std::uint16_t v) {
    b[at] = std::uint8_t(v);
    b[at + 1] = std::uint8_t(v >> 8);
}
void put32(Bytes& b, std::size_t at, std::uint32_t v) {
    put16(b, at, std::uint16_t(v));
    put16(b, at + 2, std::uint16_t(v >> 16));
}

Bytes id_and_char(std::uint16_t id, std::uint32_t char_id) {
    Bytes b(6);
    put16(b, 0, id);
    put32(b, 2, char_id);
    return b;
}

// HC_ACCEPT_ENTER: header 27 bytes (id, length, total, premium start/end,
// extension[20]), then CHARACTER_INFO records of 175 bytes.
constexpr std::size_t accept_enter_header = 27;
constexpr std::size_t del_rev_date = 158; // CHARACTER_INFO.DelRevDate

} // namespace

CharSlots decode_accept_enter2(std::span<const std::uint8_t> p) {
    need(p, 9, "HC_ACCEPT_ENTER2");
    return {p[4], p[5], p[6], p[7], p[8]};
}

std::uint8_t decode_accept_enter_total(std::span<const std::uint8_t> p) { return p.size() > 4 ? p[4] : 0; }

std::vector<std::int32_t> decode_delete_dates(std::span<const std::uint8_t> p) {
    std::vector<std::int32_t> dates;
    if (p.size() < 4) return dates;
    const std::size_t length = std::min<std::size_t>(get16(p, 2), p.size());
    for (std::size_t at = accept_enter_header; at + character_info_size <= length; at += character_info_size) {
        dates.push_back(std::int32_t(get32(p, at + del_rev_date)));
    }
    return dates;
}

MadeCharacter decode_made_character(std::span<const std::uint8_t> p) {
    need(p, 2 + character_info_size, "HC_ACCEPT_MAKECHAR");
    // Re-wrap the record as a one-character HC_ACCEPT_ENTER so the list
    // decoder (protocol.cpp) reads it with the same offsets.
    Bytes list(accept_enter_header + character_info_size);
    put16(list, 0, hc_accept_enter);
    put16(list, 2, std::uint16_t(list.size()));
    std::memcpy(list.data() + accept_enter_header, p.data() + 2, character_info_size);
    auto characters = decode_character_list(list);
    if (characters.empty()) throw ProtocolError("HC_ACCEPT_MAKECHAR: no character");
    return {std::move(characters.front()), std::int32_t(get32(p, 2 + del_rev_date))};
}

Bytes encode_make_char(std::string_view name, std::uint8_t slot, std::uint16_t hair_color, std::uint16_t hair_style,
                       std::uint32_t job, std::uint8_t sex) {
    // rathena PACKET_CH_MAKE_CHAR (PACKETVER >= 20151001): name[24] 2, slot 26,
    // hair_color 27, hair_style 29, job 31, sex 35.
    if (name.size() >= 24) throw ProtocolError("character name longer than 23 bytes");
    Bytes b(36);
    put16(b, 0, ch_make_char);
    std::memcpy(b.data() + 2, name.data(), name.size());
    b[26] = slot;
    put16(b, 27, hair_color);
    put16(b, 29, hair_style);
    put32(b, 31, job);
    b[35] = sex;
    return b;
}

Bytes encode_delete_reserve(std::uint32_t char_id) { return id_and_char(ch_delete_char3_reserved, char_id); }

Bytes encode_delete_now(std::uint32_t char_id, std::string_view birthdate) {
    if (!birthdate.empty() && birthdate.size() != 6) throw ProtocolError("birth date must be YYMMDD");
    Bytes b(12);
    put16(b, 0, ch_delete_char3);
    put32(b, 2, char_id);
    std::memcpy(b.data() + 6, birthdate.data(), birthdate.size());
    return b;
}

Bytes encode_delete_cancel(std::uint32_t char_id) { return id_and_char(ch_delete_char3_cancel, char_id); }

Bytes encode_charlist_request() {
    Bytes b(2);
    put16(b, 0, ch_charlist_req);
    return b;
}

DeleteAnswer decode_delete_answer(std::span<const std::uint8_t> p) {
    need(p, 10, "HC_DELETE_CHAR3*");
    DeleteAnswer answer{get32(p, 2), std::int32_t(get32(p, 6)), 0};
    if (get16(p, 0) == hc_delete_char3_reserved && p.size() >= 14) answer.seconds = std::int32_t(get32(p, 10));
    return answer;
}

LoginRefusal decode_login_refusal(std::span<const std::uint8_t> p) {
    need(p, 6, "AC_REFUSE_LOGIN");
    LoginRefusal refusal{get32(p, 2), {}};
    for (std::size_t i = 6; i < p.size() && i < 26 && p[i]; ++i) refusal.unblock_time += char(p[i]);
    return refusal;
}

} // namespace ro::protocol

namespace ro::net {

using namespace protocol;

namespace {

Clock::time_point in(int seconds) { return Clock::now() + std::chrono::seconds(seconds); }

[[noreturn]] void refuse(const std::string& what, Refusal::Source source, std::uint32_t code = 0,
                         std::string unblock_time = {}) {
    throw RefusedError(what, Refusal{source, code, std::move(unblock_time)});
}

std::unique_ptr<Connection> connect(const std::string& host, std::uint16_t port, const PacketLengths& lengths,
                                    const char* name, const CancelFlag& cancel) {
    try {
        return std::make_unique<Connection>(host, port, lengths, name, cancel);
    } catch (const RefusedError&) {
        throw;
    } catch (const NetError& error) {
        refuse(error.what(), Refusal::Source::connect);
    }
}

} // namespace

LoginAccepted login(const Account& account, const PacketLengths& lengths, const Log& log, const Log& trace) {
    auto connection = connect(account.host, account.port, lengths, "login", account.cancel);
    connection->trace = trace;
    connection->send(encode_login(account.user, account.password));
    LoginAccepted accepted;
    while (true) {
        std::optional<Bytes> packet;
        try {
            packet = connection->receive(in(10));
        } catch (const NetError& error) {
            refuse(error.what(), Refusal::Source::connect);
        }
        if (!packet) refuse("login: no answer", Refusal::Source::timeout);
        const auto id = packet_id(*packet);
        if (id == ac_accept_login) {
            accepted = decode_login_accepted(*packet);
            break;
        }
        if (id == ac_refuse_login) {
            const auto refusal = decode_login_refusal(*packet);
            refuse("login refused, error " + std::to_string(refusal.error) +
                       " (0 no such account, 1 wrong password; rathena/src/login/loginclif.cpp)",
                   Refusal::Source::login_refused, refusal.error, refusal.unblock_time);
        }
        if (id == sc_notify_ban) {
            const auto code = decode_result_byte(*packet);
            refuse("login: " + ban_text(code), Refusal::Source::banned, code);
        }
    }
    if (log) {
        log("login: account " + std::to_string(accepted.account_id) + ", sex " + std::to_string(accepted.sex) + ", " +
            std::to_string(accepted.servers.size()) + " char server(s)");
    }
    if (accepted.servers.empty()) refuse("login: no char server registered", Refusal::Source::no_char_server);
    return accepted;
}

CharSession::CharSession(LoginAccepted login, CharServer server, const PacketLengths& lengths, Log trace)
    : login_(std::move(login)), server_(std::move(server)), lengths_(&lengths), trace_(std::move(trace)) {}

int CharSession::usable_slots() const {
    if (slots_.producible) return slots_.producible;
    if (total_slots_) return total_slots_;
    return 9;
}

void CharSession::apply_list(std::span<const std::uint8_t> packet) {
    const auto list = decode_character_list(packet);
    const auto dates = decode_delete_dates(packet);
    const auto addons = decode_list_addons(packet);
    total_slots_ = decode_accept_enter_total(packet);
    characters_.clear();
    const auto now = Clock::now();
    for (std::size_t i = 0; i < list.size(); ++i) {
        CharEntry entry{list[i], std::nullopt};
        if (i < dates.size() && dates[i] != 0) entry.delete_at = now + std::chrono::seconds(dates[i]);
        if (i < addons.size()) entry.addons = addons[i];
        characters_.push_back(std::move(entry));
    }
}

void CharSession::apply_page(std::span<const std::uint8_t> packet) {
    // CharSelectCommon.js addCharacter: _slots[CharNum] = character.
    const auto list_packet = charinfo_page_as_list(packet);
    const auto list = decode_character_list(list_packet);
    const auto dates = decode_delete_dates(list_packet);
    const auto addons = decode_list_addons(list_packet);
    const auto now = Clock::now();
    for (std::size_t i = 0; i < list.size(); ++i) {
        CharEntry entry{list[i], std::nullopt};
        if (i < dates.size() && dates[i] != 0) entry.delete_at = now + std::chrono::seconds(dates[i]);
        if (i < addons.size()) entry.addons = addons[i];
        std::erase_if(characters_, [&](const CharEntry& e) { return e.info.slot == entry.info.slot; });
        characters_.push_back(std::move(entry));
    }
    if (trace_) trace_("char: page of " + std::to_string(list.size()) + " character(s)");
}

void CharSession::enter(const Account& account, const Log& log) {
    const auto say = [&](const std::string& line) {
        if (log) log(line);
    };
    say("  char server \"" + server_.name + "\" " + server_.ip + ":" + std::to_string(server_.port) + ", " +
        std::to_string(server_.users) + " online");
    connection_ = connect(server_.ip, server_.port, *lengths_, "char", account.cancel);
    connection_->trace = trace_;
    auto& connection = *connection_;
    try {
        connection.send(encode_char_enter(login_));
        const auto echo = connection.receive_raw(4, in(10));
        if (!echo) refuse("char: no account ID echo", Refusal::Source::timeout);
        std::uint32_t echoed = 0;
        std::memcpy(&echoed, echo->data(), 4);
        if (echoed != login_.account_id) refuse("char: account ID echo does not match", Refusal::Source::other);

        bool have_list = false, have_pincode = false;
        // review C2: pages asked for with CH_CHARLIST_REQ and not answered
        // yet. rathena answers each request with one HC_ACK_CHARINFO_PER_PAGE
        // holding every character, plus an empty one when there were exactly 3
        // (char_clif.cpp chclif_mmo_send099d), so extra pages are ignored.
        std::uint32_t pages_pending = 0;
        auto deadline = in(10);
        // PIN steps (ro/pincode.hpp; roBrowserLegacy src/Engine/CharEngine.js
        // onPincodeCheckSuccess). Every HC_SECOND_PASSWD_LOGIN carries a new
        // seed (rathena chclif_pincode_sendstate), so each answer uses the latest one.
        std::string pin = account.pincode;
        int pin_tries = 0;
        std::string new_pin = account.new_pincode;
        const auto want_pin = [&](const std::string& what, std::uint16_t state, std::uint32_t seed) {
            if (account.ask_pincode_keypad) return account.ask_pincode_keypad(what, state, seed);
            if (account.ask_pincode) return account.ask_pincode(what);
            return std::string{};
        };
        const auto pin_error = [](const std::string& what) { refuse(what, Refusal::Source::pincode); };
        while (!(have_list && have_pincode && pages_pending == 0)) {
            const auto packet = connection.receive(deadline);
            if (!packet) {
                // The pincode state is optional; late pages still arrive through poll().
                if (have_list && (have_pincode || !pin_tries)) break;
                refuse(have_list ? "char: no answer to the PIN" : "char: no character list", Refusal::Source::timeout);
            }
            switch (packet_id(*packet)) {
            case hc_accept_enter2: slots_ = decode_accept_enter2(*packet); break;
            case hc_charlist_notify: { // final-polish: CharEngine.js onCharListNotify
                const auto requests = charlist_page_requests(decode_charlist_notify(*packet)); // review C1
                for (std::uint32_t i = 0; i < requests; ++i) connection.send(encode_charlist_request());
                pages_pending += requests;
                break;
            }
            case hc_ack_charinfo_per_page: // final-polish
                apply_page(*packet);
                if (pages_pending) --pages_pending;
                break;
            case hc_accept_enter:
                apply_list(*packet);
                have_list = true;
                if (!pin_tries) deadline = std::min(deadline, in(3));
                break;
            case hc_second_passwd_login: {
                const auto state = decode_pincode_state(*packet);
                const auto step = PincodeStep(state.result);
                if (step == PincodeStep::passed || step == PincodeStep::passed_old) {
                    have_pincode = true;
                    if (pin_tries) {
                        say("char: " + pincode_step_text(state.result));
                        pincode_ = pin;
                    }
                    break;
                }
                say("char: " + pincode_step_text(state.result));
                if (++pin_tries > 3) pin_error("char: " + pincode_step_text(state.result) + " (gave up after 3 tries)");
                Bytes answer;
                if (step == PincodeStep::wrong || step == PincodeStep::ask) {
                    if (step == PincodeStep::wrong || pin.empty()) {
                        pin = want_pin(pincode_step_text(state.result), state.result, state.seed);
                    }
                    if (pin.empty()) pin_error("char: the server asks for a PIN; pass --pincode NNNN");
                    if (!encrypt_pincode(pin, state.seed)) pin_error("char: the PIN must be 4 digits");
                    answer = encode_pincode_check(login_.account_id, pin, state.seed);
                } else if (step == PincodeStep::not_set || step == PincodeStep::create || step == PincodeStep::illegal) {
                    auto fresh = step == PincodeStep::illegal
                                     ? std::string{}
                                     : (account.new_pincode.empty() ? pin : account.new_pincode);
                    if (fresh.empty()) fresh = want_pin(pincode_step_text(state.result), state.result, state.seed);
                    if (fresh.empty()) pin_error("char: the server wants a new PIN; pass --pincode NNNN");
                    if (!encrypt_pincode(fresh, state.seed)) pin_error("char: the PIN must be 4 digits");
                    answer = encode_pincode_set(login_.account_id, fresh, state.seed);
                    pin = fresh;
                } else if (step == PincodeStep::expired) {
                    if (account.ask_pincode_keypad) {
                        const auto text = pincode_step_text(state.result);
                        if (pin.empty()) pin = want_pin(text, std::uint16_t(PincodeStep::ask), state.seed);
                        if (new_pin.empty()) new_pin = want_pin(text, std::uint16_t(PincodeStep::create), state.seed);
                    }
                    if (pin.empty() || new_pin.empty()) {
                        pin_error("char: the PIN expired; pass --pincode OLD --new-pincode NEW");
                    }
                    if (!encrypt_pincode(pin, state.seed) || !encrypt_pincode(new_pin, state.seed)) {
                        pin_error("char: the PIN must be 4 digits");
                    }
                    answer = encode_pincode_change(login_.account_id, pin, new_pin, state.seed);
                    pin = new_pin;
                } else {
                    pin_error("char: " + pincode_step_text(state.result));
                }
                connection.send(answer);
                deadline = std::max(deadline, in(10));
                break;
            }
            case hc_refuse_enter: {
                const auto code = decode_result_byte(*packet);
                refuse("char: refused, error " + std::to_string(code), Refusal::Source::char_refused, code);
            }
            case sc_notify_ban: {
                const auto code = decode_result_byte(*packet);
                refuse("char: " + ban_text(code), Refusal::Source::banned, code);
            }
            default: break;
            }
        }
    } catch (const RefusedError&) {
        throw;
    } catch (const NetError& error) {
        refuse(error.what(), Refusal::Source::connect);
    } catch (const ProtocolError& error) {
        // review C3 / ro_core#43: a malformed packet ends the attempt like
        // any other refusal instead of escaping as an unexpected exception.
        connection_.reset();
        refuse(std::string("char: ") + error.what(), Refusal::Source::other);
    }
    say("char: " + std::to_string(characters_.size()) + " character(s)");
    for (const auto& entry : characters_) {
        const auto& c = entry.info;
        say("  slot " + std::to_string(c.slot) + " \"" + c.name + "\" job " + std::to_string(c.job) + " lv " +
            std::to_string(c.base_level) + " hp " + std::to_string(c.hp) + "/" + std::to_string(c.max_hp) + " on " +
            c.map);
    }
    next_ping_ = in(10);
}

Connection& CharSession::link() {
    if (!connection_) throw NetError("char: not connected");
    return *connection_;
}

void CharSession::make_char(std::string_view name, std::uint8_t slot, std::uint16_t hair_style,
                            std::uint16_t hair_color, std::uint32_t job, std::uint8_t sex) {
    link().send(encode_make_char(name, slot, hair_color, hair_style, job, sex));
}

void CharSession::reserve_delete(std::uint32_t char_id) { link().send(encode_delete_reserve(char_id)); }

void CharSession::delete_now(std::uint32_t char_id, std::string_view birthdate) {
    link().send(encode_delete_now(char_id, birthdate));
}

void CharSession::cancel_delete(std::uint32_t char_id) { link().send(encode_delete_cancel(char_id)); }

void CharSession::select(const CharacterInfo& character) {
    link().send(encode_select_char(character.slot));
    selected_ = character;
}

void CharSession::rename(std::uint32_t char_id, std::string_view new_name) {
    link().send(encode_rename(char_id, new_name));
}

void CharSession::move_slot(std::uint16_t from, std::uint16_t to, std::uint16_t remaining) {
    link().send(encode_move_slot(from, to, remaining));
}

std::vector<CharSession::Event> CharSession::poll() {
    std::vector<Event> events;
    if (!connection_) return events;
    try {
        if (Clock::now() >= next_ping_) {
            connection_->send(encode_char_ping(login_.account_id));
            next_ping_ = in(10);
        }
        while (auto packet = connection_->poll()) {
            Event event;
            switch (packet_id(*packet)) {
            case hc_accept_enter2: slots_ = decode_accept_enter2(*packet); continue;
            case hc_accept_enter:
                apply_list(*packet);
                event.type = Event::Type::list;
                break;
            case hc_charlist_notify: { // final-polish: CharEngine.js onCharListNotify
                const auto requests = charlist_page_requests(decode_charlist_notify(*packet)); // review C1
                for (std::uint32_t i = 0; i < requests; ++i) connection_->send(encode_charlist_request());
                continue;
            }
            case hc_ack_charinfo_per_page: // final-polish: onCharacterListChunk
                apply_page(*packet);
                event.type = Event::Type::list;
                break;
            case hc_accept_makechar: {
                auto made = decode_made_character(*packet);
                CharEntry entry{made.info, std::nullopt};
                if (made.delete_in) entry.delete_at = Clock::now() + std::chrono::seconds(made.delete_in);
                entry.addons = decode_char_addons(std::span(*packet).subspan(2));
                std::erase_if(characters_, [&](const CharEntry& e) { return e.info.slot == made.info.slot; });
                characters_.push_back(entry);
                event.type = Event::Type::made;
                event.info = std::move(made.info);
                event.char_id = event.info.char_id;
                break;
            }
            case hc_refuse_makechar:
                event.type = Event::Type::make_refused;
                event.code = decode_result_byte(*packet);
                break;
            case hc_delete_char3_reserved: {
                const auto answer = decode_delete_answer(*packet);
                event.type = Event::Type::delete_reserved;
                event.code = answer.result;
                event.char_id = answer.char_id;
                event.seconds = answer.seconds;
                if (answer.result == 1) {
                    for (auto& entry : characters_) {
                        if (entry.info.char_id == answer.char_id) {
                            entry.delete_at = Clock::now() + std::chrono::seconds(answer.seconds);
                        }
                    }
                }
                break;
            }
            case hc_delete_char3: {
                const auto answer = decode_delete_answer(*packet);
                event.type = Event::Type::deleted;
                event.code = answer.result;
                event.char_id = answer.char_id;
                if (answer.result == 1) {
                    std::erase_if(characters_, [&](const CharEntry& e) { return e.info.char_id == answer.char_id; });
                }
                break;
            }
            case hc_delete_char3_cancel: {
                const auto answer = decode_delete_answer(*packet);
                event.type = Event::Type::delete_cancelled;
                event.code = answer.result;
                event.char_id = answer.char_id;
                if (answer.result == 1) {
                    for (auto& entry : characters_) {
                        if (entry.info.char_id == answer.char_id) entry.delete_at.reset();
                    }
                }
                break;
            }
            case hc_notify_zonesvr:
                zone_ = decode_zone_server(*packet);
                event.type = Event::Type::zone;
                break;
            case hc_refuse_enter:
                event.type = Event::Type::select_refused;
                event.code = decode_result_byte(*packet);
                selected_.reset();
                break;
            case hc_notify_accessible_mapname:
                event.type = Event::Type::map_unavailable;
                selected_.reset();
                break;
            case hc_ack_change_charactername:
                event.type = Event::Type::renamed;
                event.code = std::int32_t(decode_rename_result(*packet));
                break;
            case hc_ack_change_character_slot: {
                const auto answer = decode_move_slot_answer(*packet);
                event.type = Event::Type::slot_moved;
                event.code = answer.reason;
                event.seconds = answer.moves;
                break;
            }
            case sc_notify_ban:
                event.type = Event::Type::banned;
                event.code = decode_result_byte(*packet);
                break;
            default: continue; // HC_CHARLIST_NOTIFY, HC_BLOCK_CHARACTER, ping answers
            }
            events.push_back(std::move(event));
        }
    } catch (const std::runtime_error&) {
        // NetError, or ProtocolError for a malformed packet (review C3 /
        // ro_core#43): either way the session cannot go on.
        connection_.reset();
        Event event;
        event.type = Event::Type::closed;
        events.push_back(event);
    }
    return events;
}

Ticket CharSession::ticket() const {
    if (!zone_ || !selected_) throw NetError("char: no character selected yet");
    Ticket ticket;
    ticket.login = login_;
    ticket.char_server = server_;
    for (const auto& entry : characters_) ticket.characters.push_back(entry.info);
    ticket.character = *selected_;
    ticket.zone = *zone_;
    ticket.pincode = pincode_;
    return ticket;
}

} // namespace ro::net
