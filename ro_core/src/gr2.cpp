// Granny 2 container, type tree and model reader. Ported from
// rustnarok-client src/gr2.rs (MIT OR Apache-2.0); the line numbers below are
// that file's. Added here: the skeleton's bones and the animation summary
// (the member names are Granny's granny_skeleton / granny_bone /
// granny_animation fields as the files' own type trees spell them), and
// bounds checks wherever the Rust code would panic on a corrupt file.
#include "ro/gr2.hpp"

#include <algorithm>
#include <cstring>
#include <map>
#include <memory>
#include <optional>
#include <stdexcept>

namespace ro::gr2 {
namespace {

[[noreturn]] void bad(const std::string& what) { throw std::runtime_error("gr2: " + what); }

// gr2.rs lines 14-19: the file magic, and the sizes of a section header, a
// relocation and a member definition in the type tree.
constexpr std::uint8_t magic[16]{0xb8, 0x67, 0xb0, 0xca, 0xf8, 0x6d, 0xb1, 0x0f,
                                 0x84, 0x72, 0x8c, 0x7e, 0x5e, 0x19, 0x00, 0x1e};
constexpr std::size_t section_header_size = 44, relocation_size = 12, member_size_bytes = 32;

// granny_member_type (gr2.rs mod kind, lines 38-61).
namespace kind {
constexpr std::uint32_t end = 0, inline_struct = 1, reference = 2, reference_to_array = 3, array_of_references = 4,
                        variant_reference = 5, reference_to_variant_array = 7, string = 8, transform = 9, real32 = 10,
                        int8 = 11, uint8 = 12, binormal_int8 = 13, normal_uint8 = 14, int16 = 15, uint16 = 16,
                        binormal_int16 = 17, normal_uint16 = 18, int32 = 19, uint32 = 20, real16 = 21,
                        empty_reference = 22;
}

std::uint32_t le32(const std::uint8_t* p) {
    return std::uint32_t(p[0]) | std::uint32_t(p[1]) << 8 | std::uint32_t(p[2]) << 16 | std::uint32_t(p[3]) << 24;
}

std::uint32_t u32_in(std::span<const std::uint8_t> bytes, std::size_t at) {
    if (at > bytes.size() || bytes.size() - at < 4) bad("truncated");
    return le32(bytes.data() + at);
}

// A type-tree struct: its members with their offsets, and its size.
struct Member {
    std::uint32_t kind = 0;
    std::string name;
    std::optional<Ptr> reference; // the struct type of an inline, a reference or an array
    std::uint32_t width = 0;      // how many of a scalar (0: one)
    std::size_t offset = 0, size = 0;
};

struct Struct {
    std::vector<Member> members;
    std::size_t size = 0;
    const Member* member(std::string_view name) const {
        for (const auto& m : members)
            if (m.name == name) return &m;
        return nullptr;
    }
};

using Layout = std::shared_ptr<const Struct>;

Ptr plus(Ptr p, std::size_t bytes) { return {p.section, std::uint32_t(p.offset + bytes)}; }

} // namespace

// The object reader: typed access to the unpacked sections.
struct File::Access {
    const File& file;
    std::map<Ptr, Layout> structs; // read_struct results, by type address

    std::optional<std::uint32_t> u32_at(Ptr at) const {
        if (at.section >= file.sections_.size()) return std::nullopt;
        const auto& s = file.sections_[at.section];
        if (at.offset > s.size() || s.size() - at.offset < 4) return std::nullopt;
        return le32(s.data() + at.offset);
    }
    std::optional<float> f32_at(Ptr at) const {
        const auto bits = u32_at(at);
        if (!bits) return std::nullopt;
        float value;
        std::memcpy(&value, &*bits, 4);
        return value;
    }
    // The pointer stored at at, if it holds one.
    std::optional<Ptr> pointer_at(Ptr at) const {
        const auto found = std::ranges::lower_bound(file.pointers_, at, {}, &std::pair<Ptr, Ptr>::first);
        if (found == file.pointers_.end() || found->first != at) return std::nullopt;
        return found->second;
    }
    std::optional<std::string> string_at(Ptr at) const {
        const auto target = pointer_at(at);
        if (!target || target->section >= file.sections_.size()) return std::nullopt;
        const auto& s = file.sections_[target->section];
        if (target->offset >= s.size()) return std::nullopt;
        const auto* begin = s.data() + target->offset;
        const auto* end = static_cast<const std::uint8_t*>(std::memchr(begin, 0, s.size() - target->offset));
        if (!end) return std::nullopt;
        return std::string(reinterpret_cast<const char*>(begin), std::size_t(end - begin));
    }
    // The bytes [at, at + count) of a section, or empty when outside it.
    std::optional<std::span<const std::uint8_t>> bytes_at(Ptr at, std::size_t count) const {
        if (at.section >= file.sections_.size()) return std::nullopt;
        const auto& s = file.sections_[at.section];
        if (at.offset > s.size() || s.size() - at.offset < count) return std::nullopt;
        return std::span<const std::uint8_t>(s.data() + at.offset, count);
    }

    // gr2.rs read_struct (lines 210-227): the members up to the end marker.
    // depth bounds inline structs that contain themselves (a corrupt tree).
    Layout read_struct(Ptr at, int depth = 0) {
        if (const auto found = structs.find(at); found != structs.end()) return found->second;
        if (depth > 32) return nullptr;
        auto result = std::make_shared<Struct>();
        std::size_t offset = 0;
        for (std::size_t index = 0; index < 256; ++index) {
            const auto member = plus(at, index * member_size_bytes);
            const auto k = u32_at(member);
            if (!k) return nullptr;
            if (*k == kind::end) {
                result->size = offset;
                structs.emplace(at, result);
                return result;
            }
            Member m;
            m.kind = *k;
            m.reference = pointer_at(plus(member, 8));
            const auto width = u32_at(plus(member, 12));
            if (!width) return nullptr;
            m.width = *width;
            const auto size = member_size(m.kind, m.reference, m.width, depth);
            if (!size) return nullptr;
            m.name = string_at(plus(member, 4)).value_or("");
            m.offset = offset;
            m.size = *size;
            offset += *size;
            result->members.push_back(std::move(m));
        }
        return nullptr;
    }

    // gr2.rs member_size (lines 229-243).
    std::optional<std::size_t> member_size(std::uint32_t k, std::optional<Ptr> reference, std::uint32_t width,
                                           int depth) {
        if (width > (1u << 20)) return std::nullopt;
        const std::size_t count = std::max<std::uint32_t>(width, 1);
        switch (k) {
        case kind::inline_struct: {
            if (!reference) return std::nullopt;
            const auto inner = read_struct(*reference, depth + 1);
            if (!inner) return std::nullopt;
            return inner->size * count;
        }
        case kind::reference:
        case kind::string:
        case kind::empty_reference: return 4;
        case kind::reference_to_array:
        case kind::array_of_references:
        case kind::variant_reference: return 8;
        case kind::reference_to_variant_array: return 12;
        case kind::transform: return 68 * count;
        case kind::real32:
        case kind::int32:
        case kind::uint32: return 4 * count;
        case kind::int8:
        case kind::uint8:
        case kind::binormal_int8:
        case kind::normal_uint8: return count;
        case kind::int16:
        case kind::uint16:
        case kind::binormal_int16:
        case kind::normal_uint16:
        case kind::real16: return 2 * count;
        default: return std::nullopt;
        }
    }
};

namespace {

using Access = File::Access;

// An object in a file: where it is and the struct that describes it
// (gr2.rs struct Object and its impl, lines 254-410).
struct Object {
    Access* file = nullptr;
    Ptr at;
    Layout layout;

    std::optional<std::pair<const Member*, Ptr>> find(std::string_view name) const {
        const auto* m = layout->member(name);
        if (!m) return std::nullopt;
        return std::pair{m, plus(at, m->offset)};
    }

    std::optional<Object> reference(std::string_view name) const {
        const auto found = find(name);
        if (!found || found->first->kind != kind::reference || !found->first->reference) return std::nullopt;
        auto inner = file->read_struct(*found->first->reference);
        const auto target = file->pointer_at(found->second);
        if (!inner || !target) return std::nullopt;
        return Object{file, *target, std::move(inner)};
    }

    std::optional<std::string> string(std::string_view name) const {
        const auto found = find(name);
        if (!found || found->first->kind != kind::string) return std::nullopt;
        return file->string_at(found->second);
    }

    // Elements of a reference to an array of structs or an array of references.
    std::vector<Object> array(std::string_view name) const {
        std::vector<Object> objects;
        const auto found = find(name);
        if (!found || !found->first->reference) return objects;
        const auto count = file->u32_at(found->second);
        if (!count || *count > (1u << 20)) return objects;
        const auto first = file->pointer_at(plus(found->second, 4));
        auto element = file->read_struct(*found->first->reference);
        if (!element || (*count && !first)) return objects;
        objects.reserve(*count);
        if (found->first->kind == kind::reference_to_array) {
            for (std::uint32_t i = 0; i < *count; ++i) objects.push_back({file, plus(*first, i * element->size), element});
        } else if (found->first->kind == kind::array_of_references) {
            for (std::uint32_t i = 0; i < *count; ++i) {
                const auto target = file->pointer_at(plus(*first, std::size_t(i) * 4));
                if (!target) return {};
                objects.push_back({file, *target, element});
            }
        }
        return objects;
    }

    std::optional<std::int32_t> int32(std::string_view name) const {
        const auto found = find(name);
        if (!found || (found->first->kind != kind::int32 && found->first->kind != kind::uint32)) return std::nullopt;
        const auto v = file->u32_at(found->second);
        if (!v) return std::nullopt;
        return std::int32_t(*v);
    }

    std::optional<float> real(std::string_view name) const {
        const auto found = find(name);
        if (!found || found->first->kind != kind::real32) return std::nullopt;
        return file->f32_at(found->second);
    }

    template <std::size_t N>
    std::optional<std::array<float, N>> reals(std::string_view name) const {
        const auto found = find(name);
        if (!found || found->first->kind != kind::real32 || found->first->width < N) return std::nullopt;
        std::array<float, N> out{};
        for (std::size_t i = 0; i < N; ++i) {
            const auto v = file->f32_at(plus(found->second, i * 4));
            if (!v) return std::nullopt;
            out[i] = *v;
        }
        return out;
    }

    std::optional<Transform> transform(std::string_view name) const {
        const auto found = find(name);
        if (!found || found->first->kind != kind::transform) return std::nullopt;
        const auto bytes = file->bytes_at(found->second, 68);
        if (!bytes) return std::nullopt;
        Transform t;
        std::array<float, 16> values{};
        std::memcpy(&t.flags, bytes->data(), 4);
        std::memcpy(values.data(), bytes->data() + 4, 64);
        std::copy_n(values.begin(), 3, t.position.begin());
        std::copy_n(values.begin() + 3, 4, t.orientation.begin());
        std::copy_n(values.begin() + 7, 9, t.scale_shear.begin());
        return t;
    }

    // An inline struct member as an object of its own.
    std::optional<Object> inline_object(std::string_view name) const {
        const auto found = find(name);
        if (!found || found->first->kind != kind::inline_struct || !found->first->reference) return std::nullopt;
        auto inner = file->read_struct(*found->first->reference);
        if (!inner) return std::nullopt;
        return Object{file, found->second, std::move(inner)};
    }

    // A reference-to-array member of Real32 (a curve's Knots or Controls).
    std::vector<float> floats(std::string_view name) const {
        const auto found = find(name);
        if (!found || found->first->kind != kind::reference_to_array) return {};
        const auto count = file->u32_at(found->second);
        if (!count || *count == 0 || *count > (1u << 22)) return {};
        const auto first = file->pointer_at(plus(found->second, 4));
        if (!first) return {};
        const auto bytes = file->bytes_at(*first, std::size_t(*count) * 4);
        if (!bytes) return {};
        std::vector<float> out(*count);
        std::memcpy(out.data(), bytes->data(), bytes->size());
        return out;
    }

    // The vertices of a variant array member: their layout, count and data (gr2.rs variant_array).
    std::optional<std::tuple<Layout, std::size_t, Ptr>> variant_array(std::string_view name) const {
        const auto found = find(name);
        if (!found || found->first->kind != kind::reference_to_variant_array) return std::nullopt;
        const auto type = file->pointer_at(found->second);
        const auto count = file->u32_at(plus(found->second, 4));
        const auto data = file->pointer_at(plus(found->second, 8));
        if (!type || !count || !data) return std::nullopt;
        auto vertex = file->read_struct(*type);
        if (!vertex) return std::nullopt;
        return std::tuple{std::move(vertex), std::size_t(*count), *data};
    }

    // The bytes of an array member of bytes (gr2.rs bytes).
    std::optional<std::span<const std::uint8_t>> bytes(std::string_view name) const {
        const auto found = find(name);
        if (!found || found->first->kind != kind::reference_to_array) return std::nullopt;
        const auto count = file->u32_at(found->second);
        const auto first = file->pointer_at(plus(found->second, 4));
        if (!count || !first) return std::nullopt;
        return file->bytes_at(*first, *count);
    }

    // An int array member as numbers, int32 or int16 by its element type (gr2.rs numbers).
    std::optional<std::vector<std::uint32_t>> numbers(std::string_view name) const {
        const auto found = find(name);
        if (!found || found->first->kind != kind::reference_to_array) return std::nullopt;
        const auto count = file->u32_at(found->second);
        if (!count) return std::nullopt;
        if (*count == 0) return std::vector<std::uint32_t>{};
        const auto first = file->pointer_at(plus(found->second, 4));
        if (!first || !found->first->reference) return std::nullopt;
        std::size_t width = 4;
        if (const auto element = file->read_struct(*found->first->reference); element && !element->members.empty()) {
            const auto k = element->members.front().kind;
            if (k == kind::int16 || k == kind::uint16) width = 2;
        }
        const auto data = file->bytes_at(*first, std::size_t(*count) * width);
        if (!data) return std::nullopt;
        std::vector<std::uint32_t> out(*count);
        for (std::size_t i = 0; i < *count; ++i) {
            const auto* p = data->data() + i * width;
            out[i] = width == 2 ? std::uint32_t(p[0] | p[1] << 8) : le32(p);
        }
        return out;
    }
};

// The file name of the texture a material uses: its own, or the first of its
// maps' (gr2.rs texture_name, lines 474-480).
std::optional<std::string> texture_name(const Object& material, int depth = 0) {
    if (depth > 8) return std::nullopt;
    if (const auto texture = material.reference("Texture")) {
        if (auto name = texture->string("FromFileName")) return name;
    }
    for (const auto& map : material.array("Maps")) {
        if (const auto inner = map.reference("Map")) {
            if (auto name = texture_name(*inner, depth + 1)) return name;
        }
    }
    return std::nullopt;
}

// gr2.rs read_mesh, lines 482-520, with the vertex layout checked against its stride.
std::optional<Mesh> read_mesh(const Object& mesh) {
    const auto data = mesh.reference("PrimaryVertexData");
    if (!data) return std::nullopt;
    const auto vertices_member = data->variant_array("Vertices");
    if (!vertices_member) return std::nullopt;
    const auto& [layout, count, first] = *vertices_member;
    const auto stride = layout->size;
    if (stride == 0 || count > (1u << 22)) return std::nullopt;
    const auto bytes = mesh.file->bytes_at(first, count * stride);
    if (!bytes) return std::nullopt;
    const auto offset_of = [&](std::string_view name, std::size_t floats) -> std::optional<std::size_t> {
        const auto* m = layout->member(name);
        if (!m || m->kind != kind::real32 || m->offset + floats * 4 > stride) return std::nullopt;
        return m->offset;
    };
    const auto position = offset_of("Position", 3);
    if (!position) return std::nullopt;
    const auto normal = offset_of("Normal", 3), uv = offset_of("TextureCoordinates0", 2);
    // The skinning bytes: BoneIndices uint8 x4 and BoneWeights normal_uint8 x4
    // (the two vertex layouts of the twRO files; ro_gr2_test).
    const auto bytes_of = [&](std::string_view name, std::uint32_t k) -> std::optional<std::size_t> {
        const auto* m = layout->member(name);
        if (!m || m->kind != k || m->width < 4 || m->offset + 4 > stride) return std::nullopt;
        return m->offset;
    };
    const auto bone_indices = bytes_of("BoneIndices", kind::uint8),
               bone_weights = bytes_of("BoneWeights", kind::normal_uint8);
    Mesh out;
    out.name = mesh.string("Name").value_or("");
    out.vertices.resize(count);
    for (std::size_t i = 0; i < count; ++i) {
        const auto* v = bytes->data() + i * stride;
        auto& vertex = out.vertices[i];
        std::memcpy(vertex.position.data(), v + *position, 12);
        if (normal) std::memcpy(vertex.normal.data(), v + *normal, 12);
        if (uv) std::memcpy(vertex.uv.data(), v + *uv, 8);
        if (bone_indices) std::memcpy(vertex.bones.data(), v + *bone_indices, 4);
        if (bone_weights) {
            for (std::size_t w = 0; w < 4; ++w) vertex.weights[w] = float(v[*bone_weights + w]) / 255.0f;
        }
    }
    for (const auto& binding : mesh.array("BoneBindings")) out.bone_bindings.push_back(binding.string("BoneName").value_or(""));
    const auto topology = mesh.reference("PrimaryTopology");
    if (!topology) return std::nullopt;
    auto indices = topology->numbers("Indices");
    if (!indices || indices->empty()) indices = topology->numbers("Indices16");
    if (!indices || indices->size() % 3 != 0) return std::nullopt;
    for (const auto index : *indices)
        if (index >= count) return std::nullopt;
    for (std::size_t i = 0; i < indices->size(); i += 3) {
        out.triangles.push_back({(*indices)[i], (*indices)[i + 1], (*indices)[i + 2]});
    }
    std::vector<std::string> materials;
    for (const auto& binding : mesh.array("MaterialBindings")) {
        const auto material = binding.reference("Material");
        materials.push_back(material ? texture_name(*material).value_or("") : "");
    }
    for (const auto& group : topology->array("Groups")) {
        const auto tri_first = group.int32("TriFirst"), tri_count = group.int32("TriCount"),
                   material = group.int32("MaterialIndex");
        if (!tri_first || !tri_count || !material || *tri_first < 0 || *tri_count < 0 || *material < 0) continue;
        if (std::size_t(*tri_first) + std::size_t(*tri_count) > out.triangles.size()) continue;
        out.groups.push_back({std::size_t(*tri_first), std::size_t(*tri_count),
                              std::size_t(*material) < materials.size() ? materials[std::size_t(*material)] : ""});
    }
    if (out.groups.empty()) out.groups.push_back({0, out.triangles.size(), materials.empty() ? "" : materials.front()});
    return out;
}

} // namespace

// gr2.rs Gr2::parse, lines 133-150: the header and the section table.
Header read_header(std::span<const std::uint8_t> bytes) {
    if (bytes.size() < 0x80 || std::memcmp(bytes.data(), magic, 16) != 0) bad("not a granny file");
    // The header: its size, the format (0: plain), two reserved words; then the file info at 32.
    if (u32_in(bytes, 20) != 0) bad("unsupported header format");
    Header header;
    header.version = u32_in(bytes, 32);
    if (header.version != 6) bad("unsupported version " + std::to_string(header.version));
    const std::size_t sections_at = 32 + std::size_t(u32_in(bytes, 44));
    const std::size_t count = u32_in(bytes, 48);
    if (count == 0 || count > 32) bad("sections");
    header.root_type = {u32_in(bytes, 52), u32_in(bytes, 56)};
    header.root = {u32_in(bytes, 60), u32_in(bytes, 64)};
    for (std::size_t index = 0; index < count; ++index) {
        const auto field = [&](std::size_t n) { return u32_in(bytes, sections_at + index * section_header_size + n * 4); };
        header.sections.push_back({field(0), field(1), field(2), field(3), field(5), field(6), field(7), field(8)});
    }
    return header;
}

// gr2.rs Gr2::parse, lines 151-180: unpacks the sections and resolves the relocations.
File File::parse(std::span<const std::uint8_t> bytes) {
    File file;
    file.header_ = read_header(bytes);
    for (std::size_t index = 0; index < file.header_.sections.size(); ++index) {
        const auto& s = file.header_.sections[index];
        if (std::size_t(s.offset) + s.size > bytes.size()) bad("section outside the file");
        const auto packed = bytes.subspan(s.offset, s.size);
        if (s.compression == 0) {
            file.sections_.emplace_back(packed.begin(), packed.end());
        } else if (s.compression == 1) {
            if (s.expanded == 0) file.sections_.emplace_back();
            else file.sections_.push_back(decompress_oodle0(packed, {s.first_16, s.first_8, s.expanded}));
        } else {
            bad("unsupported compression " + std::to_string(s.compression));
        }
        if (std::size_t(s.relocations_at) + std::size_t(s.relocation_count) * relocation_size > bytes.size()) {
            bad("relocations outside the file");
        }
        for (std::size_t entry = 0; entry < s.relocation_count; ++entry) {
            const auto at = std::size_t(s.relocations_at) + entry * relocation_size;
            file.pointers_.push_back(
                {Ptr{std::uint32_t(index), u32_in(bytes, at)}, Ptr{u32_in(bytes, at + 4), u32_in(bytes, at + 8)}});
        }
    }
    for (const auto& [from, to] : file.pointers_) {
        if (to.section >= file.sections_.size() || std::size_t(from.offset) + 4 > file.sections_[from.section].size()) {
            bad("relocation outside its section");
        }
    }
    std::ranges::stable_sort(file.pointers_, {}, &std::pair<Ptr, Ptr>::first);
    // The last relocation for a place wins, as gr2.rs's HashMap insert does.
    std::vector<std::pair<Ptr, Ptr>> unique;
    unique.reserve(file.pointers_.size());
    for (const auto& p : file.pointers_) {
        if (!unique.empty() && unique.back().first == p.first) unique.back() = p;
        else unique.push_back(p);
    }
    file.pointers_ = std::move(unique);
    return file;
}

std::array<std::array<float, 3>, 2> Model::bounds() const {
    std::array<std::array<float, 3>, 2> box{};
    bool first = true;
    for (const auto& mesh : meshes) {
        for (const auto& v : mesh.vertices) {
            for (std::size_t a = 0; a < 3; ++a) {
                box[0][a] = first ? v.position[a] : std::min(box[0][a], v.position[a]);
                box[1][a] = first ? v.position[a] : std::max(box[1][a], v.position[a]);
            }
            first = false;
        }
    }
    return box;
}

// gr2.rs Model::parse, lines 426-460, plus the bones and the animation summary.
Model read_model(std::span<const std::uint8_t> bytes, bool allow_empty) {
    const auto file = File::parse(bytes);
    Access access{file, {}};
    auto root_layout = access.read_struct(file.header().root_type);
    if (!root_layout) bad("no file info");
    const Object root{&access, file.header().root, root_layout};
    Model model;
    if (const auto art = root.reference("ArtToolInfo")) {
        model.units_per_meter = art->real("UnitsPerMeter").value_or(1.0f);
        model.axes = {art->reals<3>("RightVector").value_or(std::array<float, 3>{1, 0, 0}),
                      art->reals<3>("UpVector").value_or(std::array<float, 3>{0, 1, 0}),
                      art->reals<3>("BackVector").value_or(std::array<float, 3>{0, 0, 1})};
    }
    for (const auto& mesh : root.array("Meshes")) {
        if (auto read = read_mesh(mesh)) model.meshes.push_back(std::move(*read));
    }
    for (const auto& texture : root.array("Textures")) {
        const auto name = texture.string("FromFileName");
        const auto width = texture.int32("Width"), height = texture.int32("Height");
        // Only encoding 3 (gr2.rs line 446; bink.rs); the twRO models use it.
        if (!name || !width || !height || *width <= 0 || *height <= 0 || texture.int32("Encoding") != 3) continue;
        const auto images = texture.array("Images");
        if (images.empty()) continue;
        const auto levels = images.front().array("MIPLevels");
        if (levels.empty()) continue;
        const auto pixels = levels.front().bytes("Pixels");
        if (!pixels) continue;
        try {
            model.textures.push_back({*name, decode_texture(*pixels, std::size_t(*width), std::size_t(*height))});
        } catch (const std::runtime_error&) {
            // gr2.rs line 449 drops a texture that does not decode; the mesh falls back.
        }
    }
    if (const auto skeletons = root.array("Skeletons"); !skeletons.empty()) {
        for (const auto& bone : skeletons.front().array("Bones")) {
            // granny_bone: Name, ParentIndex, Transform (the local transform)
            // and InverseWorldTransform (Real32 x16), as the twRO files' type
            // trees name them (ro_gr2_test).
            Bone read{bone.string("Name").value_or(""), bone.int32("ParentIndex").value_or(-1),
                      bone.transform("Transform").value_or(Transform{})};
            if (const auto inverse = bone.reals<16>("InverseWorldTransform")) read.inverse_world = *inverse;
            model.bones.push_back(std::move(read));
        }
    }
    // granny_animation: TrackGroups of TransformTracks, each a bone name and
    // three inline curves {Degree, Knots, Controls} (the layout the files'
    // own type trees give; ro_gr2_test).
    const auto curve_of = [](const Object& track, std::string_view name) {
        Curve curve;
        if (const auto inner = track.inline_object(name)) {
            curve.degree = inner->int32("Degree").value_or(0);
            curve.knots = inner->floats("Knots");
            curve.controls = inner->floats("Controls");
        }
        return curve;
    };
    for (const auto& animation : root.array("Animations")) {
        Animation read{animation.string("Name").value_or(""), animation.real("Duration").value_or(0),
                       animation.real("TimeStep").value_or(0), {}};
        for (const auto& group : animation.array("TrackGroups")) {
            for (const auto& track : group.array("TransformTracks")) {
                read.tracks.push_back({track.string("Name").value_or(""), curve_of(track, "PositionCurve"),
                                       curve_of(track, "OrientationCurve"), curve_of(track, "ScaleShearCurve")});
            }
        }
        model.animations.push_back(std::move(read));
    }
    if (model.meshes.empty() && !allow_empty) bad("no meshes");
    return model;
}

std::string_view base_name(std::string_view path) {
    if (const auto slash = path.find_last_of("\\/"); slash != std::string_view::npos) path.remove_prefix(slash + 1);
    if (const auto dot = path.rfind('.'); dot != std::string_view::npos) path = path.substr(0, dot);
    return path;
}

} // namespace ro::gr2
