// Extraction engine: plan -> pre-flight -> write. Format readers come from libarchive (read side only); every name goes
// through the guard, every limit is enforced here, and every output file goes through IFileSystem.
#pragma once
#include <cstdint>
#include <functional>
#include <string>
#include <vector>

#include <memory>
#include "platform.h"
#include "errors.h"
#include "fs.h"
#include "guard.h"

namespace unpakz {

// Which reader handles RAR 5. Native is our own decoder (verified against 7-Zip/unrar); Libarchive exists for comparison tests.
enum class RarEngine { Native, Libarchive };

struct Limits {
    std::uint64_t max_entries = 1'000'000;
    std::uint64_t max_entry_size = 256ull << 30;   // 256 GiB, declared and actual
    std::uint64_t max_total_size = 1ull << 40;     // 1 TiB, declared and actual
    std::uint32_t max_volumes = 65536;
    std::uint64_t max_dictionary = 1ull << 30;     // largest RAR decompression window we will allocate (1 GiB)
    std::uint64_t max_total_name_length = 64ull << 20;   // UTF-16 units in all entry names together (64 Mi: 128 MiB of text)
    GuardOptions guard;
};

enum class OverwritePolicy { Fail, Skip, Overwrite };
enum class EntryKind { File, Directory, Symlink, Hardlink, Special };
enum class SkipReason { AlreadyExists, Link, Special };

struct EntryInfo {
    std::uint64_t index = 0;               // position in archive order
    std::u16string name;                   // as stored (decoded to UTF-16)
    std::u16string relative_path;          // after the guard; '/' separated; empty if the name was refused
    EntryKind kind = EntryKind::File;
    std::uint64_t size = 0;
    bool size_known = false;
    std::optional<Timestamp> mtime;
};

struct Skipped {
    std::u16string name;
    SkipReason reason;
};

struct Progress {
    std::uint64_t bytes_done = 0;
    std::uint64_t bytes_total = 0;         // declared, may be an underestimate
    const std::u16string* current = nullptr;
};

// Where the archive comes from: one or more files (a volume set, in order) or a memory buffer (tests).
struct ArchiveSource {
    std::vector<std::u16string> files;
    std::vector<std::shared_ptr<platform::RawFile>> pinned;
    const platform::RawFile* original(std::size_t i) const { return pinned.empty() ? nullptr : pinned.at(i).get(); }
    const std::uint8_t* data = nullptr;
    std::size_t size = 0;
    static ArchiveSource from_file(std::u16string path) { ArchiveSource s; s.files.push_back(std::move(path)); return s; }
    static ArchiveSource from_memory(const std::uint8_t* d, std::size_t n) { ArchiveSource s; s.data = d; s.size = n; return s; }
};

struct Options {
    OverwritePolicy overwrite = OverwritePolicy::Fail;
    bool restore_timestamps = true;
    // Read the archive twice so that every problem is found before the first byte is written. Costs a second decompression for
    // stream formats (tar.gz); seekable formats (zip, rar) only re-read headers' worth of data in the first pass.
    bool preflight_pass = true;
    bool distinguish_existing_files = false;
    RarEngine rar5_engine = RarEngine::Native;
    Limits limits;
    std::function<bool(const EntryInfo&)> filter;           // return true to extract the entry
    std::function<void(const Progress&)> progress;
    std::function<bool()> cancelled;                        // return true to stop
    IFileSystem* file_system = nullptr;                     // default: native_file_system()
};

struct Result {
    std::uint64_t files = 0;
    std::uint64_t directories = 0;
    std::uint64_t bytes = 0;
    std::vector<Skipped> skipped;
};

// Throws unpakz::Error. Nothing is written when the plan is refused.
Result extract_archive(const ArchiveSource& source, const std::u16string& destination, const Options& options = {});

// Finds every volume of a RAR set ("name.partN.rar") from any one of them, in numeric order; any other name is a set of one.
// Throws Status::MissingVolume (volume = first missing number, 1-based) when the numbers have a gap, Status::Io if the file is absent.
std::vector<std::u16string> locate_volumes(const std::u16string& path, std::uint32_t max_volumes = 65536);

// Streams the decoded bytes of the entry at position `index` (the `index` that list_archive reports) to `sink`; `sink` returns false to stop
// (Status::Cancelled). Integrity is verified after the last byte: a mismatch throws after the bytes were delivered. Nothing is written to disk.
// Directories deliver nothing; links, special files and entries that cannot be extracted throw.
void read_entry(const ArchiveSource& source, std::uint64_t index, const Limits& limits, const std::function<bool(const std::uint8_t*, std::size_t)>& sink);

// Lists entries (names are guarded: refused names have empty relative_path).
std::vector<EntryInfo> list_archive(const ArchiveSource& source, const Limits& limits = {});

}  // namespace unpakz
