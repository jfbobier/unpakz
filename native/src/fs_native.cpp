// Native IFileSystem and RawFile. Windows is the product; the POSIX branch exists so the whole engine can be built, tested and
// fuzzed under sanitizers on WSL. Below the destination, everything is opened relative to a folder handle (NtCreateFile with a root
// directory on Windows, the *at() calls on POSIX) and never through a link.
#include <atomic>
#include <chrono>
#include <cstring>
#include <vector>

#include "fs.h"
#include "guard.h"
#include "errors.h"
#include "platform.h"

#ifdef _WIN32
#include <windows.h>
#include <winternl.h>
#else
#include <cerrno>
#include <fcntl.h>
#include <sys/stat.h>
#include <sys/statvfs.h>
#include <unistd.h>
#endif

namespace unpakz {
namespace platform {

#ifdef _WIN32

std::wstring win_path(const std::u16string& path) {
    std::wstring w(reinterpret_cast<const wchar_t*>(path.data()), path.size());
    if (w.rfind(L"\\\\?\\", 0) == 0) return w;                       // already extended
    DWORD n = GetFullPathNameW(w.c_str(), 0, nullptr, nullptr);       // normalises '/', '..', '.', relative paths
    if (n == 0) throw Error(Status::Io, "invalid path");
    std::wstring full(n, L'\0');
    n = GetFullPathNameW(w.c_str(), n, full.data(), nullptr);
    full.resize(n);
    if (full.rfind(L"\\\\", 0) == 0) return L"\\\\?\\UNC\\" + full.substr(2);
    return L"\\\\?\\" + full;
}

static Error win_error(const char* what) {
    return Error(Status::Io, std::string(what) + " (Windows error " + std::to_string(GetLastError()) + ")");
}

RawFile::~RawFile() { close(); }
bool RawFile::is_open() const noexcept { return handle_ != nullptr; }
void RawFile::close() noexcept {
    if (handle_) CloseHandle(handle_);
    handle_ = nullptr;
}
void RawFile::open(const std::u16string& path, const RawFile* original) {
    close();
    // A fresh handle to the SAME file object gets its own seek position, even after a rename.
    constexpr DWORD sharing = FILE_SHARE_READ | FILE_SHARE_DELETE;
    HANDLE h = original ? ReOpenFile(original->handle_, GENERIC_READ, sharing, FILE_FLAG_SEQUENTIAL_SCAN)
                        : CreateFileW(win_path(path).c_str(), GENERIC_READ, sharing, nullptr, OPEN_EXISTING,
                                      FILE_ATTRIBUTE_NORMAL | FILE_FLAG_SEQUENTIAL_SCAN, nullptr);
    if (h == INVALID_HANDLE_VALUE) throw win_error("cannot open archive");
    handle_ = h;
}
std::size_t RawFile::read(void* buffer, std::size_t size) {
    DWORD got = 0;
    if (size > (1u << 30)) size = 1u << 30;
    if (!ReadFile(handle_, buffer, static_cast<DWORD>(size), &got, nullptr)) throw win_error("read failed");
    return got;
}
std::int64_t RawFile::seek(std::int64_t offset, int whence) {
    LARGE_INTEGER in, out;
    in.QuadPart = offset;
    DWORD method = whence == 0 ? FILE_BEGIN : whence == 1 ? FILE_CURRENT : FILE_END;
    if (!SetFilePointerEx(handle_, in, &out, method)) throw win_error("seek failed");
    return out.QuadPart;
}

#else  // POSIX

std::string posix_path(const std::u16string& path) { return utf16_to_utf8(path); }

RawFile::~RawFile() { close(); }
bool RawFile::is_open() const noexcept { return fd_ >= 0; }
void RawFile::close() noexcept {
    if (fd_ >= 0) ::close(fd_);
    fd_ = -1;
}
void RawFile::open(const std::u16string& path, const RawFile* original) {
    close();
    // The non-shipping Linux test host also needs independent seek offsets.
    auto name = original ? "/proc/self/fd/" + std::to_string(original->fd_) : posix_path(path);
    fd_ = ::open(name.c_str(), O_RDONLY | O_CLOEXEC);
    if (fd_ < 0) throw Error(Status::Io, std::string("cannot open archive: ") + std::strerror(errno));
}
std::size_t RawFile::read(void* buffer, std::size_t size) {
    for (;;) {
        auto n = ::read(fd_, buffer, size);
        if (n >= 0) return static_cast<std::size_t>(n);
        if (errno != EINTR) throw Error(Status::Io, std::string("read failed: ") + std::strerror(errno));
    }
}
std::int64_t RawFile::seek(std::int64_t offset, int whence) {
    auto r = ::lseek(fd_, offset, whence == 0 ? SEEK_SET : whence == 1 ? SEEK_CUR : SEEK_END);
    if (r < 0) throw Error(Status::Io, std::string("seek failed: ") + std::strerror(errno));
    return r;
}

#endif
}  // namespace platform

namespace {

std::u16string unique_temp_name() {
    static std::atomic<std::uint64_t> counter{0};
    std::uint64_t a = static_cast<std::uint64_t>(std::chrono::steady_clock::now().time_since_epoch().count());
    std::uint64_t b = counter.fetch_add(1) * 0x9E3779B97F4A7C15ull;
#ifdef _WIN32
    a ^= static_cast<std::uint64_t>(GetCurrentProcessId()) << 32;
#else
    a ^= static_cast<std::uint64_t>(::getpid()) << 32;
#endif
    const char* hex = "0123456789abcdef";
    std::u16string s = u".unpakz-";
    for (auto v : {a ^ b, (a * 31) ^ (b >> 7)})
        for (int i = 0; i < 16; ++i) s.push_back(static_cast<char16_t>(hex[(v >> (i * 4)) & 0xF]));
    s += u".tmp";
    return s;
}

#ifdef _WIN32

// NTSTATUS values used below (ntstatus.h does not mix with windows.h without ceremony).
constexpr NTSTATUS kNameNotFound = static_cast<NTSTATUS>(0xC0000034L);
constexpr NTSTATUS kPathNotFound = static_cast<NTSTATUS>(0xC000003AL);
constexpr NTSTATUS kNotADirectory = static_cast<NTSTATUS>(0xC0000103L);
constexpr NTSTATUS kInvalidParameter = static_cast<NTSTATUS>(0xC000000DL);
constexpr NTSTATUS kInvalidInfoClass = static_cast<NTSTATUS>(0xC0000003L);
constexpr NTSTATUS kNotSupported = static_cast<NTSTATUS>(0xC00000BBL);
constexpr ULONG kRenameInformation = 10;     // FileRenameInformation
constexpr ULONG kRenameInformationEx = 65;   // FileRenameInformationEx (POSIX semantics)

// ntdll's NtSetInformationFile. Looked up rather than declared: the SDK's winternl.h lacks it, and its information-class enum names
// neither rename class, so the class is passed as the ULONG it is.
NTSTATUS set_information(HANDLE file, IO_STATUS_BLOCK& io, void* info, ULONG length, ULONG info_class) {
    using Fn = NTSTATUS(NTAPI*)(HANDLE, PIO_STATUS_BLOCK, PVOID, ULONG, ULONG);
    static const Fn fn = [] {
        HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
        return ntdll ? reinterpret_cast<Fn>(reinterpret_cast<void (*)()>(GetProcAddress(ntdll, "NtSetInformationFile"))) : nullptr;
    }();
    if (!fn) throw Error(Status::Io, "rename failed (NtSetInformationFile is unavailable)");
    return fn(file, &io, info, length, info_class);
}

bool nt_ok(NTSTATUS s) { return s >= 0; }

Error nt_error(const char* what, NTSTATUS s) {
    return Error(Status::Io, std::string(what) + " (Windows error " + std::to_string(RtlNtStatusToDosError(s)) + ")");
}

// Opens `name`, one path component, inside the folder `dir`. NtCreateFile resolves it from the handle: nothing above `dir` is parsed again,
// so renaming or replacing a folder on the way cannot change where this lands.
NTSTATUS open_in(HANDLE dir, const std::u16string& name, ACCESS_MASK access, ULONG share, ULONG disposition, ULONG options, HANDLE& out) {
    out = nullptr;
    if (name.empty() || name.size() > 32767) return static_cast<NTSTATUS>(0xC0000033L);     // STATUS_OBJECT_NAME_INVALID
    UNICODE_STRING us;
    us.Buffer = const_cast<PWSTR>(reinterpret_cast<PCWSTR>(name.c_str()));
    us.Length = us.MaximumLength = static_cast<USHORT>(name.size() * sizeof(wchar_t));
    OBJECT_ATTRIBUTES oa;
    InitializeObjectAttributes(&oa, &us, OBJ_CASE_INSENSITIVE, dir, nullptr);
    IO_STATUS_BLOCK io{};
    return NtCreateFile(&out, access, &oa, &io, nullptr, FILE_ATTRIBUTE_NORMAL, share, disposition, options, nullptr, 0);
}

DWORD attributes_of(HANDLE h) {
    FILE_ATTRIBUTE_TAG_INFO info{};
    if (!GetFileInformationByHandleEx(h, FileAttributeTagInfo, &info, sizeof info)) throw platform::win_error("cannot inspect path");
    return info.FileAttributes;
}

PathKind kind_of(DWORD attributes) {
    if (attributes & FILE_ATTRIBUTE_REPARSE_POINT) return PathKind::ReparsePoint;
    if (attributes & FILE_ATTRIBUTE_DIRECTORY) return PathKind::Directory;
    return PathKind::File;
}

constexpr ULONG kShareAll = FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE;

class WinWriter : public IFileWriter {
public:
    WinWriter(HANDLE h, std::u16string name) : h_(h), name_(std::move(name)) {}
    ~WinWriter() override {
        if (h_ != INVALID_HANDLE_VALUE) {
            FILE_DISPOSITION_INFO d{};
            d.DeleteFile = TRUE;
            SetFileInformationByHandle(h_, FileDispositionInfo, &d, sizeof d);   // an uncommitted temp file never survives
            CloseHandle(h_);
        }
    }
    void write(const std::uint8_t* data, std::size_t size) override {
        while (size > 0) {
            DWORD chunk = size > (1u << 30) ? (1u << 30) : static_cast<DWORD>(size);
            DWORD done = 0;
            if (!WriteFile(h_, data, chunk, &done, nullptr)) throw Error(Status::Io, "write failed (Windows error " + std::to_string(GetLastError()) + ")");
            data += done;
            size -= done;
        }
    }
    void commit(std::optional<Timestamp> mtime, bool overwrite) override {
        if (mtime) {
            ULARGE_INTEGER t;
            t.QuadPart = static_cast<std::uint64_t>(mtime->unix_seconds + 11644473600ll) * 10000000ull + static_cast<std::uint64_t>(mtime->nanos / 100);
            FILETIME ft{t.LowPart, t.HighPart};
            SetFileTime(h_, nullptr, nullptr, &ft);
        }
        // A bare name and no root folder rename the file inside the folder that holds it: no path is parsed, so the file cannot leave
        // the folder it was written in. ntdll directly: kernel32's SetFileInformationByHandle refused a rename relative to a folder (error 87).
        const std::size_t bytes = sizeof(FILE_RENAME_INFO) + name_.size() * sizeof(wchar_t);
        std::vector<char> buf(bytes, 0);
        auto* info = reinterpret_cast<FILE_RENAME_INFO*>(buf.data());
        info->RootDirectory = nullptr;
        info->FileNameLength = static_cast<DWORD>(name_.size() * sizeof(wchar_t));
        std::memcpy(info->FileName, name_.data(), info->FileNameLength);
        // POSIX semantics let us replace a file that another program has open; fall back to the classic rename on file systems without it.
        info->Flags = (overwrite ? (FILE_RENAME_FLAG_REPLACE_IF_EXISTS) : 0) | FILE_RENAME_FLAG_POSIX_SEMANTICS;
        IO_STATUS_BLOCK io{};
        NTSTATUS s = set_information(h_, io, info, static_cast<ULONG>(bytes), kRenameInformationEx);
        if (s == kInvalidParameter || s == kInvalidInfoClass || s == kNotSupported) {
            info->Flags = 0;
            info->ReplaceIfExists = overwrite ? TRUE : FALSE;
            s = set_information(h_, io, info, static_cast<ULONG>(bytes), kRenameInformation);
        }
        if (!nt_ok(s)) {
            const auto e = RtlNtStatusToDosError(s);
            if (e == ERROR_ALREADY_EXISTS || e == ERROR_FILE_EXISTS || e == ERROR_ACCESS_DENIED)
                throw Error(Status::Conflict, "the destination file already exists or is not replaceable");
            throw Error(Status::Io, "rename failed (Windows error " + std::to_string(e) + ")");
        }
        CloseHandle(h_);
        h_ = INVALID_HANDLE_VALUE;
    }

private:
    HANDLE h_;
    std::u16string name_;
};

class WinFolder : public IFolder {
public:
    explicit WinFolder(HANDLE h) : h_(h) {}
    ~WinFolder() override { CloseHandle(h_); }
    WinFolder(const WinFolder&) = delete;
    WinFolder& operator=(const WinFolder&) = delete;

    PathKind get_kind(const std::u16string& name) override {
        HANDLE h;
        auto s = open_in(h_, name, FILE_READ_ATTRIBUTES | SYNCHRONIZE, kShareAll, FILE_OPEN, FILE_OPEN_REPARSE_POINT | FILE_SYNCHRONOUS_IO_NONALERT, h);
        if (s == kNameNotFound || s == kPathNotFound) return PathKind::None;
        if (!nt_ok(s)) throw nt_error("cannot inspect path", s);
        WinFolder closer(h);
        return kind_of(attributes_of(h));
    }

    std::unique_ptr<IFolder> open_folder(const std::u16string& name) override {
        HANDLE h;
        auto s = open_in(h_, name, FILE_LIST_DIRECTORY | FILE_TRAVERSE | FILE_READ_ATTRIBUTES | SYNCHRONIZE, kShareAll, FILE_OPEN_IF,
                         FILE_DIRECTORY_FILE | FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_REPARSE_POINT, h);
        if (s == kNotADirectory) throw Error(Status::Conflict, "is a file where a folder is needed");
        if (!nt_ok(s)) throw nt_error("cannot create folder", s);
        auto folder = std::make_unique<WinFolder>(h);
        if (attributes_of(h) & FILE_ATTRIBUTE_REPARSE_POINT) throw Error(Status::Conflict, "is a link; refusing to extract through it");
        return folder;
    }

    std::unique_ptr<IFileWriter> create_file(const std::u16string& name, std::uint64_t preallocate) override {
        HANDLE h;
        auto s = open_in(h_, unique_temp_name(), FILE_GENERIC_WRITE | DELETE, 0, FILE_CREATE,
                         FILE_NON_DIRECTORY_FILE | FILE_SYNCHRONOUS_IO_NONALERT | FILE_SEQUENTIAL_ONLY | FILE_OPEN_REPARSE_POINT, h);
        if (!nt_ok(s)) throw nt_error("cannot create file", s);
        auto writer = std::make_unique<WinWriter>(h, name);
        if (preallocate > 0) {
            FILE_ALLOCATION_INFO a{};
            a.AllocationSize.QuadPart = static_cast<LONGLONG>(preallocate);
            SetFileInformationByHandle(h, FileAllocationInfo, &a, sizeof a);   // best effort: avoids fragmentation
        }
        return writer;
    }

private:
    HANDLE h_;
};

class NativeFs : public IFileSystem {
public:
    PathKind get_kind(const std::u16string& path) override {
        WIN32_FILE_ATTRIBUTE_DATA d;
        if (!GetFileAttributesExW(platform::win_path(path).c_str(), GetFileExInfoStandard, &d)) {
            auto e = GetLastError();
            if (e == ERROR_FILE_NOT_FOUND || e == ERROR_PATH_NOT_FOUND || e == ERROR_DIRECTORY) return PathKind::None;
            throw Error(Status::Io, "cannot inspect path (Windows error " + std::to_string(e) + ")");
        }
        return kind_of(d.dwFileAttributes);
    }
    void create_directory(const std::u16string& path) override {
        if (CreateDirectoryW(platform::win_path(path).c_str(), nullptr)) return;
        auto e = GetLastError();
        if (e == ERROR_ALREADY_EXISTS && get_kind(path) == PathKind::Directory) return;
        if (e == ERROR_ALREADY_EXISTS) throw Error(Status::Conflict, "a file exists where a folder is needed");
        throw Error(Status::Io, "cannot create folder (Windows error " + std::to_string(e) + ")");
    }
    std::unique_ptr<IFolder> open_folder(const std::u16string& path) override {
        HANDLE h = CreateFileW(platform::win_path(path).c_str(), FILE_LIST_DIRECTORY | FILE_TRAVERSE | FILE_READ_ATTRIBUTES | SYNCHRONIZE, kShareAll,
                               nullptr, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, nullptr);
        if (h == INVALID_HANDLE_VALUE) throw platform::win_error("cannot open the destination folder");
        auto folder = std::make_unique<WinFolder>(h);
        if (!(attributes_of(h) & FILE_ATTRIBUTE_DIRECTORY)) throw Error(Status::Conflict, "the destination is a file, not a folder");
        return folder;
    }
    std::optional<std::uint64_t> available_space(const std::u16string& path) override {
        auto p = platform::win_path(path);
        if (p.back() != L'\\') p.push_back(L'\\');
        ULARGE_INTEGER free{};
        if (!GetDiskFreeSpaceExW(p.c_str(), &free, nullptr, nullptr)) return std::nullopt;   // cannot tell: not a reason to refuse
        return free.QuadPart;
    }
};

#else

PathKind kind_of(const struct stat& st) {
    if (S_ISLNK(st.st_mode)) return PathKind::ReparsePoint;
    if (S_ISDIR(st.st_mode)) return PathKind::Directory;
    return PathKind::File;
}

Error errno_error(const char* what) { return Error(Status::Io, std::string(what) + ": " + std::strerror(errno)); }

class PosixWriter : public IFileWriter {
public:
    // `dir` is this writer's own descriptor of the folder: the temp file is published relative to it.
    PosixWriter(int dir, int fd, std::string temp, std::string name) : dir_(dir), fd_(fd), temp_(std::move(temp)), name_(std::move(name)) {}
    ~PosixWriter() override {
        if (fd_ >= 0) { ::close(fd_); ::unlinkat(dir_, temp_.c_str(), 0); }
        ::close(dir_);
    }
    PosixWriter(const PosixWriter&) = delete;
    PosixWriter& operator=(const PosixWriter&) = delete;
    void write(const std::uint8_t* data, std::size_t size) override {
        while (size > 0) {
            auto n = ::write(fd_, data, size);
            if (n < 0) {
                if (errno == EINTR) continue;
                throw errno_error("write failed");
            }
            data += n;
            size -= static_cast<std::size_t>(n);
        }
    }
    void commit(std::optional<Timestamp> mtime, bool overwrite) override {
        if (mtime) {
            timespec ts[2] = {{0, UTIME_OMIT}, {static_cast<time_t>(mtime->unix_seconds), mtime->nanos}};
            ::futimens(fd_, ts);
        }
        ::close(fd_);
        fd_ = -1;
        if (overwrite) {
            if (::renameat(dir_, temp_.c_str(), dir_, name_.c_str()) != 0) {
                auto e = errno;
                ::unlinkat(dir_, temp_.c_str(), 0);
                if (e == EISDIR || e == ENOTDIR) throw Error(Status::Conflict, "a folder exists at the file path");
                throw Error(Status::Io, std::string("rename failed: ") + std::strerror(e));
            }
        } else {
            // linkat() fails if the name exists: an atomic "create only if absent" publish.
            if (::linkat(dir_, temp_.c_str(), dir_, name_.c_str(), 0) != 0) {
                auto e = errno;
                ::unlinkat(dir_, temp_.c_str(), 0);
                if (e == EEXIST) throw Error(Status::Conflict, "the destination file already exists");
                throw Error(Status::Io, std::string("publish failed: ") + std::strerror(e));
            }
            ::unlinkat(dir_, temp_.c_str(), 0);
        }
    }

private:
    int dir_, fd_;
    std::string temp_, name_;
};

class PosixFolder : public IFolder {
public:
    explicit PosixFolder(int fd) : fd_(fd) {}
    ~PosixFolder() override { ::close(fd_); }
    PosixFolder(const PosixFolder&) = delete;
    PosixFolder& operator=(const PosixFolder&) = delete;

    PathKind get_kind(const std::u16string& name) override {
        struct stat st;
        if (::fstatat(fd_, utf16_to_utf8(name).c_str(), &st, AT_SYMLINK_NOFOLLOW) != 0) {
            if (errno == ENOENT || errno == ENOTDIR) return PathKind::None;
            throw errno_error("cannot inspect path");
        }
        return kind_of(st);
    }

    std::unique_ptr<IFolder> open_folder(const std::u16string& name) override {
        const auto n = utf16_to_utf8(name);
        if (::mkdirat(fd_, n.c_str(), 0777) != 0 && errno != EEXIST) throw errno_error("cannot create folder");
        const int fd = ::openat(fd_, n.c_str(), O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC);
        if (fd < 0) {
            if (errno != ELOOP && errno != ENOTDIR) throw errno_error("cannot open folder");
            if (get_kind(name) == PathKind::ReparsePoint) throw Error(Status::Conflict, "is a link; refusing to extract through it");
            throw Error(Status::Conflict, "is a file where a folder is needed");
        }
        return std::make_unique<PosixFolder>(fd);
    }

    std::unique_ptr<IFileWriter> create_file(const std::u16string& name, std::uint64_t preallocate) override {
        const int dir = ::fcntl(fd_, F_DUPFD_CLOEXEC, 0);
        if (dir < 0) throw errno_error("cannot create file");
        const auto temp = utf16_to_utf8(unique_temp_name());
        const int fd = ::openat(fd_, temp.c_str(), O_WRONLY | O_CREAT | O_EXCL | O_NOFOLLOW | O_CLOEXEC, 0666);
        if (fd < 0) { auto e = errno; ::close(dir); errno = e; throw errno_error("cannot create file"); }
        auto writer = std::make_unique<PosixWriter>(dir, fd, temp, utf16_to_utf8(name));
        if (preallocate > 0) (void)::posix_fallocate(fd, 0, static_cast<off_t>(preallocate));   // best effort
        return writer;
    }

private:
    int fd_;
};

class NativeFs : public IFileSystem {
public:
    PathKind get_kind(const std::u16string& path) override {
        struct stat st;
        if (::lstat(platform::posix_path(path).c_str(), &st) != 0) {
            if (errno == ENOENT || errno == ENOTDIR) return PathKind::None;
            throw errno_error("cannot inspect path");
        }
        return kind_of(st);
    }
    void create_directory(const std::u16string& path) override {
        if (::mkdir(platform::posix_path(path).c_str(), 0777) == 0) return;
        if (errno == EEXIST) {
            if (get_kind(path) == PathKind::Directory) return;
            throw Error(Status::Conflict, "a file exists where a folder is needed");
        }
        throw errno_error("cannot create folder");
    }
    std::unique_ptr<IFolder> open_folder(const std::u16string& path) override {
        const int fd = ::open(platform::posix_path(path).c_str(), O_RDONLY | O_DIRECTORY | O_CLOEXEC);
        if (fd < 0) {
            if (errno == ENOTDIR) throw Error(Status::Conflict, "the destination is a file, not a folder");
            throw errno_error("cannot open the destination folder");
        }
        return std::make_unique<PosixFolder>(fd);
    }
    std::optional<std::uint64_t> available_space(const std::u16string& path) override {
        struct statvfs v;
        if (::statvfs(platform::posix_path(path).c_str(), &v) != 0) return std::nullopt;     // cannot tell: not a reason to refuse
        return static_cast<std::uint64_t>(v.f_bavail) * static_cast<std::uint64_t>(v.f_frsize);
    }
};

#endif

}  // namespace

IFileSystem& native_file_system() {
    static NativeFs fs;
    return fs;
}

}  // namespace unpakz
