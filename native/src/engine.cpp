#include "engine.h"

#include <algorithm>
#include <cstdio>
#include <iterator>
#include <string_view>
#include <unordered_map>

#include "entry_reader.h"
#include "scoped_locale.h"

#ifdef _WIN32
#include <windows.h>
#endif

namespace unpakz {
namespace {

constexpr std::uint64_t kPreallocateLimit = 256ull << 20;   // never trust a declared size beyond this for pre-sizing a file

// Case-insensitive key, matching how the target file system compares names.
std::u16string fold(const std::u16string& s) {
#ifdef _WIN32
    if (s.empty()) return s;
    std::u16string r(s.size(), u'\0');
    LCMapStringEx(LOCALE_NAME_INVARIANT, LCMAP_LOWERCASE, reinterpret_cast<LPCWSTR>(s.data()), static_cast<int>(s.size()),
                  reinterpret_cast<LPWSTR>(r.data()), static_cast<int>(r.size()), nullptr, nullptr, 0);
    return r;
#else
    std::u16string r = s;
    for (auto& c : r) {
        if (c >= u'A' && c <= u'Z') c = static_cast<char16_t>(c + 32);
        else if (c >= 0xC0 && c <= 0xDE && c != 0xD7) c = static_cast<char16_t>(c + 32);
    }
    return r;
#endif
}

std::u16string join_native(const std::u16string& root, const std::u16string& relative) {
    std::u16string p = root;
    while (p.size() > 1 && (p.back() == u'/' || p.back() == u'\\')) p.pop_back();
    if (p.empty() || p.back() != kNativeSeparator) p.push_back(kNativeSeparator);
    for (auto c : relative) p.push_back(c == u'/' ? kNativeSeparator : c);
    return p;
}

// Second line of defence behind the guard: the relative path handed to the file system can never climb out of the root.
void require_confined(const std::u16string& relative) {
    if (relative.empty() || relative.front() == u'/' || relative.front() == u'\\' || relative.find(u':') != std::u16string::npos ||
        relative.find(u'\\') != std::u16string::npos)
        throw Error(Status::UnsafePath, "internal: unconfined relative path");
    std::size_t start = 0;
    while (start <= relative.size()) {
        auto end = relative.find(u'/', start);
        if (end == std::u16string::npos) end = relative.size();
        auto seg = std::u16string_view(relative).substr(start, end - start);
        if (seg.empty() || seg == u"." || seg == u"..") throw Error(Status::UnsafePath, "internal: unconfined relative path");
        start = end + 1;
    }
}

std::u16string display(const std::u16string& s) {
    // Names in error messages: control characters never reach a message box or log as-is.
    std::u16string r;
    for (auto c : s) r.push_back(c < u' ' || c == 0x7F ? u'?' : c);
    return r;
}

std::string narrow(const std::u16string& s) { return utf16_to_utf8(display(s)); }

// Paths as a tree of folded names, one node per distinct file or folder. Memory grows with the length of the distinct names; a set of every
// folder prefix of every path grows with depth times length instead, which a tar.gz of a few kilobytes can push past 300 MiB.
class PathTree {
public:
    enum class Kind : std::uint8_t { Folder, File };
    static constexpr std::size_t kRoot = 0;

    // The child `name` (folded) of `parent`, added with `kind` when it is new; `added` says which.
    std::size_t child(std::size_t parent, std::u16string name, Kind kind, bool& added) {
        auto [it, inserted] = index_.try_emplace(Key{parent, std::move(name)}, kinds_.size());
        if (inserted) kinds_.push_back(kind);
        added = inserted;
        return it->second;
    }
    Kind kind(std::size_t node) const { return kinds_[node]; }
    std::size_t size() const { return kinds_.size() - 1; }      // files and folders, not counting the root

private:
    struct Key {
        std::size_t parent;
        std::u16string name;
        bool operator==(const Key&) const = default;
    };
    struct KeyHash {
        std::size_t operator()(const Key& k) const noexcept {
            return std::hash<std::u16string>{}(k.name) ^ (k.parent * static_cast<std::size_t>(0x9E3779B97F4A7C15ull));
        }
    };
    std::unordered_map<Key, std::size_t, KeyHash> index_;
    std::vector<Kind> kinds_{Kind::Folder};
};

// Every name that is read is kept (in the listing, in the plan), so all of them together are bounded like any other size.
void charge_name(std::uint64_t& total, const EntryInfo& info, const Limits& limits) {
    total += info.name.size();
    if (total > limits.max_total_name_length) throw Error(Status::LimitExceeded, "the names in the archive are too long in total");
}

std::string size_text(std::uint64_t bytes) {
    const char* units[] = {"bytes", "KB", "MB", "GB", "TB"};
    double v = static_cast<double>(bytes);
    std::size_t u = 0;
    while (v >= 1024 && u + 1 < std::size(units)) { v /= 1024; ++u; }
    char buf[32];
    std::snprintf(buf, sizeof buf, u == 0 ? "%.0f %s" : "%.1f %s", v, units[u]);
    return buf;
}

// The folder that contains `path`, or nothing for a root ("/", "C:\\") or a bare name.
std::u16string parent_path(std::u16string path) {
    while (path.size() > 1 && (path.back() == u'/' || path.back() == u'\\') && !(path.size() == 3 && path[1] == u':')) path.pop_back();
    const auto sep = path.find_last_of(u"/\\");
    if (sep == std::u16string::npos || sep + 1 == path.size()) return {};
    if (sep == 0) return path.substr(0, 1);
    if (sep == 2 && path[1] == u':') return path.substr(0, 3);
    return path.substr(0, sep);
}

struct Entry {
    EntryInfo info;
    bool name_valid = true;
    PathRejection rejection = PathRejection::None;
    bool is_directory_path = false;
    std::string unsupported;
};

Entry analyze(const EntryFacts& facts, std::uint64_t index, const Limits& limits) {
    Entry r;
    r.info.index = index;

    if (!utf8_to_utf16(facts.name_utf8, r.info.name) || !facts.name_valid) {
        r.name_valid = false;
        r.info.name = u"<name is not valid text>";
    }

    r.info.kind = facts.kind;
    r.info.size_known = facts.size_known;
    r.info.size = facts.size;
    r.info.mtime = facts.mtime;
    r.unsupported = facts.unsupported;

    if (!r.name_valid) {
        r.rejection = PathRejection::InvalidCharacter;
    } else {
        auto check = validate_entry_name(r.info.name, limits.guard);
        if (check.is_safe) {
            r.info.relative_path = std::move(check.relative_path);
            r.is_directory_path = check.is_directory;
        } else {
            r.rejection = check.reason;
        }
    }
    return r;
}

const char* rejection_text(PathRejection r) {
    switch (r) {
        case PathRejection::Empty: return "is empty";
        case PathRejection::Rooted: return "is an absolute path";
        case PathRejection::Traversal: return "climbs out of the destination folder";
        case PathRejection::InvalidCharacter: return "contains a character that is not allowed";
        case PathRejection::ReservedName: return "is a reserved device name";
        case PathRejection::TrailingDotOrSpace: return "ends with a dot or a space";
        case PathRejection::TooLong: return "is too long";
        case PathRejection::TooDeep: return "is nested too deeply";
        default: return "is not allowed";
    }
}

// Bookkeeping that decides, entry by entry, what happens to each one. Used for the pre-flight pass and again while writing.
class Planner {
public:
    enum class Action { Skip, Directory, File };
    struct Decision { Action action; std::optional<SkipReason> reason; };

    Planner(const Limits& limits, std::function<bool(const EntryInfo&)> filter) : limits_(limits), filter_(std::move(filter)) {}

    Decision add(const Entry& e) {
        if (++seen_ > limits_.max_entries) throw Error(Status::LimitExceeded, "the archive has too many entries");
        charge_name(names_, e.info, limits_);
        if (filter_ && !filter_(e.info)) return {Action::Skip, std::nullopt};

        // The archive root itself ("./" in tar, an empty folder name in some zips) is a harmless no-op, not an attack.
        if (e.info.relative_path.empty() && e.rejection == PathRejection::Empty && e.info.kind == EntryKind::Directory) return {Action::Skip, std::nullopt};

        if (e.info.relative_path.empty())
            throw Error(Status::UnsafePath, "the entry '" + narrow(e.info.name) + "' " + rejection_text(e.rejection));

        if (e.info.kind == EntryKind::Symlink || e.info.kind == EntryKind::Hardlink) return {Action::Skip, SkipReason::Link};
        if (e.info.kind == EntryKind::Special) return {Action::Skip, SkipReason::Special};

        if (e.info.kind == EntryKind::File && !e.unsupported.empty())
            throw Error(Status::Unsupported, "'" + narrow(e.info.relative_path) + "': " + e.unsupported);

        // every folder on the way must not be a file; every distinct file and folder counts like an entry (each is created on disk)
        const auto& rel = e.info.relative_path;
        std::size_t node = PathTree::kRoot, start = 0;
        bool added = false;
        for (std::size_t slash = rel.find(u'/'); slash != std::u16string::npos; slash = rel.find(u'/', start)) {
            node = tree_.child(node, fold(rel.substr(start, slash - start)), PathTree::Kind::Folder, added);
            if (added) count_path();
            else if (tree_.kind(node) == PathTree::Kind::File) throw Error(Status::Conflict, "'" + narrow(rel) + "' needs a folder where another entry is a file");
            start = slash + 1;
        }

        if (e.info.kind == EntryKind::Directory) {
            node = tree_.child(node, fold(rel.substr(start)), PathTree::Kind::Folder, added);
            if (added) count_path();
            else if (tree_.kind(node) == PathTree::Kind::File) throw Error(Status::Conflict, "'" + narrow(rel) + "' is both a file and a folder in the archive");
            return {Action::Directory, std::nullopt};
        }

        tree_.child(node, fold(rel.substr(start)), PathTree::Kind::File, added);
        if (!added) throw Error(Status::Conflict, "'" + narrow(rel) + "' appears more than once in the archive");
        count_path();

        if (e.info.size_known) {
            if (e.info.size > limits_.max_entry_size) throw Error(Status::LimitExceeded, "'" + narrow(e.info.relative_path) + "' is larger than the allowed entry size");
            declared_total_ += e.info.size;
            if (declared_total_ < e.info.size || declared_total_ > limits_.max_total_size) throw Error(Status::LimitExceeded, "the archive is larger than the allowed total size");
        }
        return {Action::File, std::nullopt};
    }

    std::uint64_t declared_total() const { return declared_total_; }

private:
    const Limits& limits_;
    std::function<bool(const EntryInfo&)> filter_;
    std::uint64_t seen_ = 0;
    std::uint64_t names_ = 0;
    std::uint64_t declared_total_ = 0;
    PathTree tree_;

    void count_path() const {
        if (tree_.size() > limits_.max_entries) throw Error(Status::LimitExceeded, "the archive names too many files and folders");
    }
};

struct PlannedItem {
    std::uint64_t index;
    std::u16string relative;
    bool directory;
};

class Extractor {
public:
    Extractor(const ArchiveSource& source, const std::u16string& dest, const Options& options)
        : source_(source), dest_(dest), o_(options), fs_(options.file_system ? *options.file_system : native_file_system()) {}

    Result run() {
        if (dest_.empty()) throw Error(Status::InvalidArgument, "no destination folder");

        std::vector<PlannedItem> plan;
        std::uint64_t declared_total = 0;
        if (o_.preflight_pass) {
            plan = plan_pass(declared_total);
            preflight(plan);
            require_space(declared_total);
        }
        ensure_root();
        root_ = fs_.open_folder(dest_);
        write_pass(plan, declared_total);
        return result_;
    }

private:
    const ArchiveSource& source_;
    std::u16string dest_;
    const Options& o_;
    IFileSystem& fs_;
    Result result_;
    struct OpenFolder {
        std::u16string name;
        std::unique_ptr<IFolder> folder;
    };
    std::unique_ptr<IFolder> root_;
    std::vector<OpenFolder> chain_;       // the folders of the path being written, from the destination down

    void check_cancel() const {
        if (o_.cancelled && o_.cancelled()) throw Error(Status::Cancelled, "cancelled");
    }

    std::vector<PlannedItem> plan_pass(std::uint64_t& declared_total) {
        auto reader = open_entries(source_, o_.limits, o_.rar5_engine);
        EntryFacts facts;
        Planner planner(o_.limits, o_.filter);
        std::vector<PlannedItem> plan;
        std::uint64_t index = 0;
        while (reader->next(facts)) {
            check_cancel();
            auto entry = analyze(facts, index, o_.limits);
            auto d = planner.add(entry);
            if (d.action != Planner::Action::Skip) plan.push_back({index, entry.info.relative_path, d.action == Planner::Action::Directory});
            ++index;
        }
        declared_total = planner.declared_total();
        return plan;
    }

    // Everything that can be decided against the file system is decided before the first byte is written.
    void preflight(const std::vector<PlannedItem>& plan) {
        PathTree checked;
        bool replaceable = false;
        for (auto& item : plan) {
            // parents (and directory entries): nothing in the way, nothing redirected
            const auto last_slash = item.relative.rfind(u'/');
            const std::u16string parents = item.directory ? item.relative : (last_slash == std::u16string::npos ? std::u16string() : item.relative.substr(0, last_slash));
            std::u16string prefix;
            std::size_t node = PathTree::kRoot;
            for (std::size_t start = 0; !parents.empty() && start <= parents.size();) {
                auto end = parents.find(u'/', start);
                if (end == std::u16string::npos) end = parents.size();
                if (!prefix.empty()) prefix.push_back(u'/');
                prefix.append(parents, start, end - start);
                bool added = false;
                node = checked.child(node, fold(parents.substr(start, end - start)), PathTree::Kind::Folder, added);
                if (added) {
                    auto kind = fs_.get_kind(join_native(dest_, prefix));
                    if (kind == PathKind::File) throw Error(Status::Conflict, "'" + narrow(prefix) + "' exists as a file where a folder is needed");
                    if (kind == PathKind::ReparsePoint) throw Error(Status::Conflict, "'" + narrow(prefix) + "' is a link; refusing to extract through it");
                }
                start = end + 1;
            }
            if (item.directory) continue;
            auto kind = fs_.get_kind(join_native(dest_, item.relative));
            if (kind == PathKind::None) continue;
            if (kind == PathKind::File && o_.distinguish_existing_files && o_.overwrite == OverwritePolicy::Fail) {
                replaceable = true;
                continue; // a structural conflict elsewhere must take precedence over a prompt
            }
            if (kind == PathKind::Directory || o_.overwrite == OverwritePolicy::Fail)
                throw Error(Status::Conflict, "'" + narrow(item.relative) + "' already exists");
        }
        if (replaceable) throw Error(Status::DestinationExists, "one or more destination files already exist");
    }

    // Declared sizes bound what will be written (an entry that produces more than it declares is refused), so a drive without room for
    // them is refused before the first byte. Entries without a declared size promise nothing; the limits apply to them while writing.
    void require_space(std::uint64_t needed) {
        std::u16string folder = dest_;
        for (auto kind = fs_.get_kind(folder); kind != PathKind::Directory && kind != PathKind::ReparsePoint; kind = fs_.get_kind(folder)) {
            if (kind == PathKind::File) return;                  // ensure_root reports it
            folder = parent_path(folder);
            if (folder.empty()) return;
        }
        const auto free = fs_.available_space(folder);
        if (free && needed > *free)
            throw Error(Status::Io, "there is not enough free space at the destination (" + size_text(needed) + " needed, " + size_text(*free) + " free)");
    }

    void ensure_root() {
        std::vector<std::u16string> chain;
        std::u16string cur = dest_;
        while (!cur.empty()) {
            auto kind = fs_.get_kind(cur);
            if (kind == PathKind::Directory || kind == PathKind::ReparsePoint) break;      // a user-chosen destination may itself be a junction
            if (kind == PathKind::File) throw Error(Status::Conflict, "the destination is a file, not a folder");
            chain.push_back(cur);
            while (cur.size() > 1 && (cur.back() == u'/' || cur.back() == u'\\')) cur.pop_back();
            auto sep = cur.find_last_of(u"/\\");
            if (sep == std::u16string::npos || sep == 0 || (sep == 2 && cur[1] == u':' && cur.size() == 2)) break;
            cur = cur.substr(0, sep);
            if (cur.size() == 2 && cur[1] == u':') break;
        }
        for (auto it = chain.rbegin(); it != chain.rend(); ++it) fs_.create_directory(*it);
    }

    // Opens, creating as needed, the folder `relative_dir` below the destination. Each folder is opened from its parent's handle and never
    // through a link (see IFolder), so checking a folder and writing into it cannot be told apart by a swap in between. Only the folders of
    // the current path stay open.
    IFolder& ensure_directory(const std::u16string& relative_dir) {
        require_confined(relative_dir);
        std::size_t depth = 0;
        for (std::size_t start = 0; start <= relative_dir.size(); ++depth) {
            auto end = relative_dir.find(u'/', start);
            if (end == std::u16string::npos) end = relative_dir.size();
            const std::u16string name = relative_dir.substr(start, end - start);
            start = end + 1;
            if (depth < chain_.size() && chain_[depth].name == name) continue;
            chain_.resize(depth);                                // leaves the folders of the previous path
            IFolder& parent = depth == 0 ? *root_ : *chain_.back().folder;
            try {
                auto folder = parent.open_folder(name);
                chain_.push_back({name, std::move(folder)});
            } catch (const Error& e) {
                if (e.status() != Status::Conflict) throw;
                throw Error(Status::Conflict, "'" + narrow(relative_dir.substr(0, end)) + "' " + e.what());
            }
        }
        chain_.resize(depth);
        return *chain_.back().folder;
    }

    void write_pass(const std::vector<PlannedItem>& plan, std::uint64_t declared_total) {
        auto reader = open_entries(source_, o_.limits, o_.rar5_engine, [this] { check_cancel(); });
        EntryFacts facts;
        Planner planner(o_.limits, o_.filter);
        std::uint64_t index = 0;
        std::size_t plan_pos = 0;
        std::uint64_t total_written = 0;
        std::uint64_t progress_total = declared_total;

        while (reader->next(facts)) {
            check_cancel();
            auto entry = analyze(facts, index, o_.limits);
            auto d = planner.add(entry);
            ++index;

            if (d.action == Planner::Action::Skip) {
                if (d.reason) result_.skipped.push_back({entry.info.name, *d.reason});
                continue;
            }
            if (o_.preflight_pass) {
                // The archive must be the one we planned (it could have been replaced between the two reads).
                if (plan_pos >= plan.size() || plan[plan_pos].index != entry.info.index || plan[plan_pos].relative != entry.info.relative_path)
                    throw Error(Status::Corrupt, "the archive changed while it was being extracted");
                ++plan_pos;
            }

            if (d.action == Planner::Action::Directory) {
                ensure_directory(entry.info.relative_path);
                ++result_.directories;
                continue;
            }
            extract_file(*reader, entry, total_written, progress_total);
        }
        if (o_.preflight_pass && plan_pos != plan.size()) throw Error(Status::Corrupt, "the archive changed while it was being extracted");
    }

    void extract_file(IEntryReader& reader, const Entry& entry, std::uint64_t& total_written, std::uint64_t& progress_total) {
        const auto& rel = entry.info.relative_path;
        require_confined(rel);
        const auto slash = rel.rfind(u'/');
        IFolder& folder = slash == std::u16string::npos ? *root_ : ensure_directory(rel.substr(0, slash));
        const std::u16string name = slash == std::u16string::npos ? rel : rel.substr(slash + 1);

        switch (folder.get_kind(name)) {      // re-checked: it may have changed since the pre-flight
            case PathKind::Directory: throw Error(Status::Conflict, "a folder exists where '" + narrow(rel) + "' should be written");
            case PathKind::File:
            case PathKind::ReparsePoint:
                if (o_.overwrite == OverwritePolicy::Fail) throw Error(Status::Conflict, "'" + narrow(rel) + "' already exists");
                if (o_.overwrite == OverwritePolicy::Skip) { result_.skipped.push_back({entry.info.name, SkipReason::AlreadyExists}); return; }
                break;
            case PathKind::None: break;
        }

        const std::uint64_t declared = entry.info.size_known ? entry.info.size : 0;
        auto writer = folder.create_file(name, declared <= kPreallocateLimit ? declared : 0);

        std::uint64_t written = 0;
        reader.read_data([&](const std::uint8_t* buf, std::size_t size, std::uint64_t offset) {
            check_cancel();
            if (offset < written) throw Error(Status::Corrupt, "data blocks out of order");
            // Sparse gaps are materialised as zeros, and count like any other byte.
            std::uint64_t gap = offset - written;
            if (gap > 0) {
                charge(gap, written, total_written, rel);
                static const std::vector<std::uint8_t> zeros(1 << 16, 0);
                for (std::uint64_t left = gap; left > 0;) {
                    auto n = static_cast<std::size_t>(std::min<std::uint64_t>(left, zeros.size()));
                    writer->write(zeros.data(), n);
                    left -= n;
                }
                written += gap;
                total_written += gap;
            }
            charge(size, written, total_written, rel);
            if (entry.info.size_known && written + size > entry.info.size) throw Error(Status::Corrupt, "'" + narrow(rel) + "' has more data than its header declares");
            writer->write(buf, size);
            written += size;
            total_written += size;
            if (o_.progress) {
                progress_total = std::max(progress_total, total_written);
                Progress p{total_written, progress_total, &entry.info.name};
                o_.progress(p);
            }
        });

        if (entry.info.size_known && written != entry.info.size) throw Error(Status::Corrupt, "'" + narrow(rel) + "' is shorter than its header declares");
        writer->commit(o_.restore_timestamps ? entry.info.mtime : std::nullopt, o_.overwrite == OverwritePolicy::Overwrite);
        ++result_.files;
        result_.bytes += written;
    }

    // Declared sizes are hostile; the limits apply to what is actually produced.
    void charge(std::uint64_t n, std::uint64_t written, std::uint64_t total_written, const std::u16string& rel) const {
        if (written + n < written || written + n > o_.limits.max_entry_size) throw Error(Status::LimitExceeded, "'" + narrow(rel) + "' exceeds the allowed entry size while unpacking");
        if (total_written + n < total_written || total_written + n > o_.limits.max_total_size) throw Error(Status::LimitExceeded, "the archive exceeds the allowed total size while unpacking");
    }
};

}  // namespace

Result extract_archive(const ArchiveSource& source, const std::u16string& destination, const Options& options) {
    ScopedUtf8Locale utf8_names;
    Extractor x(source, destination, options);
    return x.run();
}

std::vector<EntryInfo> list_archive(const ArchiveSource& source, const Limits& limits) {
    ScopedUtf8Locale utf8_names;
    auto reader = open_entries(source, limits, RarEngine::Native);
    EntryFacts facts;
    std::vector<EntryInfo> out;
    std::uint64_t index = 0, names = 0;
    while (reader->next(facts)) {
        if (index >= limits.max_entries) throw Error(Status::LimitExceeded, "the archive has too many entries");
        out.push_back(analyze(facts, index++, limits).info);
        charge_name(names, out.back(), limits);
    }
    return out;
}

void read_entry(const ArchiveSource& source, std::uint64_t index, const Limits& limits, const std::function<bool(const std::uint8_t*, std::size_t)>& sink) {
    EntryCursor cursor;
    read_next_entry(cursor, source, index, limits, sink);
}

void read_next_entry(EntryCursor& cursor, const ArchiveSource& source, std::uint64_t index, const Limits& limits,
                     const std::function<bool(const std::uint8_t*, std::size_t)>& sink) {
    ScopedUtf8Locale utf8_names;
    auto& reader = cursor.reader;
    if (!reader || index < cursor.next_index) {
        reader = open_entries(source, limits, RarEngine::Native);
        cursor.next_index = 0;
    }
    EntryFacts facts;
    while (reader->next(facts)) {
        if (cursor.next_index++ != index) continue;
        if (facts.kind == EntryKind::Directory) return;
        if (facts.kind != EntryKind::File) throw Error(Status::InvalidArgument, "the entry is not a regular file");
        if (!facts.unsupported.empty()) throw Error(Status::Unsupported, facts.unsupported);
        if (facts.size_known && facts.size > limits.max_entry_size) throw Error(Status::LimitExceeded, "the entry is larger than the allowed entry size");

        std::uint64_t written = 0;
        static const std::vector<std::uint8_t> zeros(1 << 16, 0);
        reader->read_data([&](const std::uint8_t* buf, std::size_t size, std::uint64_t offset) {
            if (offset < written) throw Error(Status::Corrupt, "data blocks out of order");
            for (std::uint64_t gap = offset - written; gap > 0;) {      // holes are delivered as zeros
                auto n = static_cast<std::size_t>(std::min<std::uint64_t>(gap, zeros.size()));
                if (written + n > limits.max_entry_size) throw Error(Status::LimitExceeded, "the entry exceeds the allowed entry size while unpacking");
                if (!sink(zeros.data(), n)) throw Error(Status::Cancelled, "stopped by the caller");
                written += n; gap -= n;
            }
            if (written + size > limits.max_entry_size) throw Error(Status::LimitExceeded, "the entry exceeds the allowed entry size while unpacking");
            if (facts.size_known && written + size > facts.size) throw Error(Status::Corrupt, "the entry has more data than its header declares");
            if (!sink(buf, size)) throw Error(Status::Cancelled, "stopped by the caller");
            written += size;
        });
        if (facts.size_known && written != facts.size) throw Error(Status::Corrupt, "the entry is shorter than its header declares");
        return;
    }
    throw Error(Status::InvalidArgument, "there is no entry with that index");
}

}  // namespace unpakz
