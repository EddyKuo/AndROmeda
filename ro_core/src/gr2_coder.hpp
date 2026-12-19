// Granny's arithmetic coder and adaptive models, shared by the compressed
// sections (gr2_oodle0.cpp) and the embedded textures (gr2_bink.cpp).
// Ported from rustnarok-client src/gr2/oodle0.rs (MIT OR Apache-2.0),
// struct Model (lines 21-190) and struct Coder (lines 192-320).
#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <optional>
#include <span>
#include <vector>

namespace ro::gr2::detail {

// One adaptive model: f the count of each slot (slot 0 is the escape, "a
// symbol not seen yet"), symbols the value of each slot, sums the 16 running
// group sums (the last one is the total). oodle0.rs struct Model.
class Model {
public:
    explicit Model(std::size_t max_count);

    [[nodiscard]] std::uint16_t total() const { return sums_[15]; }
    // The slot holding target of the total and the sum of the counts before
    // it; counts the slot's use in the sums (oodle0.rs Model::find).
    std::optional<std::pair<std::size_t, std::uint16_t>> find(std::uint16_t target);
    void add(std::size_t slot, std::uint32_t delta);
    void rescale();

    std::size_t max_count = 0, count = 0;
    std::vector<std::uint16_t> f, symbols;

private:
    void layout(std::size_t n);
    [[nodiscard]] std::size_t group_of(std::size_t slot) const;

    std::array<std::uint16_t, 16> sums_{};
    std::uint32_t shift_ = 15;
    std::size_t last_group_ = 0;
};

// The arithmetic decoder over little-endian words read least significant bit
// first (oodle0.rs struct Coder). Past the end of the data it reads zeros.
class Coder {
public:
    explicit Coder(std::span<const std::uint8_t> words);

    // A number below n, every one equally likely (Coder::uniform).
    std::optional<std::uint32_t> uniform(std::uint32_t n);
    // A symbol of model; for a new symbol, the slot its value goes in
    // (Coder::symbol's Err(slot)), as {false, slot}.
    struct Symbol {
        bool known = false;
        std::uint16_t value = 0; // known
        std::size_t slot = 0;    // !known
    };
    std::optional<Symbol> symbol(Model& model);
    // A symbol of model, a new one being any of n values (Coder::read).
    std::optional<std::uint16_t> read(Model& model, std::uint32_t n);

private:
    std::uint32_t word();
    std::uint32_t bit();
    bool narrow(std::uint32_t start, std::uint32_t freq, std::uint32_t total);
    [[nodiscard]] std::optional<std::uint64_t> target(std::uint32_t total) const;

    std::span<const std::uint8_t> words_;
    std::size_t next_ = 0;
    std::uint32_t buffer_ = 0, left_ = 0, low_ = 0, high_ = 0x7fffffff, value_ = 0;
};

} // namespace ro::gr2::detail
