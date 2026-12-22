// How much memory the engine's own bookkeeping takes for hostile name lists. This program replaces the global allocator (and only this
// program), so the peak heap use of extract_archive can be measured. libarchive allocates with malloc and is not counted.
#include <cstdio>
#include <cstdlib>
#include <new>

#include "support.h"

namespace {
std::size_t g_live = 0, g_peak = 0;                       // the tests are single threaded
constexpr std::size_t kHeader = alignof(std::max_align_t);
}  // namespace

void* operator new(std::size_t n) {
    auto* block = static_cast<char*>(std::malloc(n + kHeader));
    if (!block) throw std::bad_alloc();
    *reinterpret_cast<std::size_t*>(block) = n;
    g_live += n;
    if (g_live > g_peak) g_peak = g_live;
    return block + kHeader;
}
void operator delete(void* p) noexcept {
    if (!p) return;
    auto* block = static_cast<char*>(p) - kHeader;
    g_live -= *reinterpret_cast<std::size_t*>(block);
    std::free(block);
}
void* operator new[](std::size_t n) { return ::operator new(n); }
void operator delete[](void* p) noexcept { ::operator delete(p); }
void operator delete(void* p, std::size_t) noexcept { ::operator delete(p); }
void operator delete[](void* p, std::size_t) noexcept { ::operator delete(p); }

using namespace tsupport;

namespace {

// Accepts everything and keeps nothing, so what is measured is the engine alone.
class NullWriter : public IFileWriter {
public:
    void write(const std::uint8_t*, std::size_t) override {}
    void commit(std::optional<Timestamp>, bool) override {}
};

class NullFolder : public IFolder {
public:
    PathKind get_kind(const std::u16string&) override { return PathKind::None; }
    std::unique_ptr<IFolder> open_folder(const std::u16string&) override { return std::make_unique<NullFolder>(); }
    std::unique_ptr<IFileWriter> create_file(const std::u16string&, std::uint64_t) override { return std::make_unique<NullWriter>(); }
};

class NullFs : public IFileSystem {
public:
    PathKind get_kind(const std::u16string&) override { return PathKind::None; }
    void create_directory(const std::u16string&) override {}
    std::unique_ptr<IFolder> open_folder(const std::u16string&) override { return std::make_unique<NullFolder>(); }
};

}  // namespace

TEST(bookkeeping_grows_with_the_names_not_with_depth_times_length) {
    // 24 names, each 250 folders deep with 120-character folder names (about 30 000 characters): a tar.gz of a few kilobytes.
    std::vector<Ent> entries;
    std::size_t name_bytes = 0;
    for (int i = 0; i < 24; ++i) {
        std::string name = "e" + std::to_string(i);
        for (int d = 0; d < 250; ++d) name += "/" + std::string(120, static_cast<char>('a' + d % 26));
        name += "/f.txt";
        name_bytes += name.size() * sizeof(char16_t);
        entries.push_back(file(name, "x"));
    }
    auto bytes = make_targz(entries);
    NullFs fs;
    Options o;
    o.file_system = &fs;
    const std::size_t before = g_live;
    g_peak = g_live;
    auto r = extract_archive(ArchiveSource::from_memory(bytes.data(), bytes.size()), kDest, o);
    const std::size_t peak = g_peak - before;
    std::printf("  peak %zu KiB of bookkeeping for %zu KiB of names (%zu bytes of archive)\n", peak >> 10, name_bytes >> 10, bytes.size());
    CHECK_EQ(r.files, 24u);
    CHECK(peak < 16 * name_bytes);      // linear in the names; keeping every folder prefix of every name took over 300 MiB here
}

UT_MAIN()
