// The native file system against a real folder: free space, and folders swapped for links while an extraction is running.
#include <cstdlib>
#include <filesystem>
#include <random>

#include "support.h"

using namespace tsupport;
namespace fsys = std::filesystem;

namespace {

struct TempDir {
    fsys::path path;
    TempDir() {
        path = fsys::temp_directory_path() / ("unpakz-fs-" + std::to_string(std::random_device{}()));
        fsys::create_directories(path);
    }
    ~TempDir() { std::error_code ec; fsys::remove_all(path, ec); }
};

// Points `link` at the folder `target`: a junction on Windows (no privilege needed), a symbolic link elsewhere.
void link_folder(const fsys::path& link, const fsys::path& target) {
#ifdef _WIN32
    const std::wstring command = L"cmd /c mklink /J \"" + link.wstring() + L"\" \"" + target.wstring() + L"\" >nul";
    CHECK(_wsystem(command.c_str()) == 0);
#else
    fsys::create_directory_symlink(target, link);
#endif
}

std::size_t count_files(const fsys::path& dir) {
    std::size_t n = 0;
    for (auto& e : fsys::recursive_directory_iterator(dir)) n += e.is_regular_file() ? 1 : 0;
    return n;
}

}  // namespace

TEST(the_native_file_system_reports_free_space) {
    TempDir t;
    auto free = native_file_system().available_space(t.path.u16string());
    CHECK(free.has_value());
    CHECK(free && *free > 0);
}

TEST(a_folder_swapped_for_a_link_after_it_was_checked_cannot_redirect_writes) {
    // sub/ is created and checked for a.txt; while other/x.bin is written, sub/ is moved away and replaced by a link to a folder outside the
    // destination. b.txt must not land outside, whatever else happens.
    TempDir t;
    const auto dest = t.path / "dest", outside = t.path / "outside";
    fsys::create_directories(outside);
    auto zip = make_zip({file("sub/a.txt", "a"), file("other/x.bin", rnd(3'000'000, 3)), file("sub/b.txt", "b")}, false);
    Options o;
    bool swapped = false;
    o.progress = [&](const Progress&) {
        if (swapped || !fsys::exists(dest / "sub" / "a.txt")) return;
        swapped = true;
        fsys::rename(dest / "sub", dest / "moved");
        link_folder(dest / "sub", outside);
    };
    try { extract_archive(ArchiveSource::from_memory(zip.data(), zip.size()), dest.u16string(), o); CHECK(false); }
    catch (const Error& e) {                                                 // the link is found when sub/ is opened again for b.txt
        CHECK(e.status() == Status::Conflict);
        CHECK(std::string(e.what()).find("'sub' is a link") != std::string::npos);
    }
    CHECK(swapped);
    CHECK_EQ(count_files(outside), 0u);
    CHECK(fsys::exists(dest / "moved" / "a.txt"));
}

TEST(a_folder_swapped_while_a_file_is_written_into_it_keeps_the_file_inside) {
    TempDir t;
    const auto dest = t.path / "dest", outside = t.path / "outside";
    fsys::create_directories(outside);
    auto zip = make_zip({file("sub/x.bin", rnd(3'000'000, 4)), file("sub/b.txt", "b")}, false);
    Options o;
    bool swapped = false;
    o.progress = [&](const Progress&) {
        if (swapped) return;
        std::error_code ec;
        fsys::rename(dest / "sub", dest / "moved", ec);                         // Windows may refuse while the folder is in use: also fine
        if (ec) return;
        swapped = true;
        link_folder(dest / "sub", outside);
    };
    try { extract_archive(ArchiveSource::from_memory(zip.data(), zip.size()), dest.u16string(), o); }
    catch (const Error& e) { CHECK(e.status() == Status::Conflict); }
    CHECK_EQ(count_files(outside), 0u);
}

UT_MAIN()
