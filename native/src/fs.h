// The only way extraction touches the file system. Every output file is created through IFolder::create_file, which writes a temp file
// next to its final name and publishes it with an atomic rename (never a copy).
#pragma once
#include <cstdint>
#include <memory>
#include <optional>
#include <string>

namespace unpakz {

enum class PathKind { None, File, Directory, ReparsePoint };

struct Timestamp {
    std::int64_t unix_seconds = 0;
    std::int32_t nanos = 0;
};

class IFileWriter {
public:
    virtual ~IFileWriter() = default;  // an uncommitted writer removes its temp file
    virtual void write(const std::uint8_t* data, std::size_t size) = 0;
    // Publishes the file under its final name. overwrite=false must fail with Status::Conflict if the name exists (race safe).
    virtual void commit(std::optional<Timestamp> mtime, bool overwrite) = 0;
};

// A folder of the destination, held open while something is written into it. Everything in it is reached from this handle, one name at a
// time, and never through a link: a folder that is swapped for a junction or a symbolic link after it was opened cannot redirect a write,
// because the handle still is the folder that was opened. `name` is always a single path component.
class IFolder {
public:
    virtual ~IFolder() = default;
    virtual PathKind get_kind(const std::u16string& name) = 0;                     // a link is reported as such, never followed
    // Opens the subfolder `name`, creating it if it is absent. Throws Status::Conflict, worded to follow the folder's name, when a file
    // or a link is there.
    virtual std::unique_ptr<IFolder> open_folder(const std::u16string& name) = 0;
    virtual std::unique_ptr<IFileWriter> create_file(const std::u16string& name, std::uint64_t preallocate) = 0;
};

class IFileSystem {
public:
    virtual ~IFileSystem() = default;
    // By absolute path: the pre-flight checks and creating the destination folder itself.
    virtual PathKind get_kind(const std::u16string& path) = 0;
    virtual void create_directory(const std::u16string& path) = 0;
    // Opens the destination folder for writing. It may itself be a link (the user chose it); nothing below it may.
    virtual std::unique_ptr<IFolder> open_folder(const std::u16string& path) = 0;
    // Bytes a new file in the existing folder `path` may still use, or nothing when the file system cannot tell.
    virtual std::optional<std::uint64_t> available_space(const std::u16string& path) { (void)path; return std::nullopt; }
};

// The real file system (Win32 on Windows, POSIX elsewhere, used for tests on WSL).
IFileSystem& native_file_system();

constexpr char16_t kNativeSeparator =
#ifdef _WIN32
    u'\\';
#else
    u'/';
#endif

}  // namespace unpakz
