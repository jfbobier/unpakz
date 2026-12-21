// Test driver over the C ABI (not shipped): used by harness/conformance.py to compare unpakz with 7-Zip, unrar and tar.
// Usage: unpakz_testcli l <archive> | x <archive> -o <dir> [--skip|--overwrite] [--no-preflight]
// Exit code = unpakz_status (0 ok).
#include <clocale>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

#include "../include/unpakz.h"
#include "../src/guard.h"

#ifdef _WIN32
#include <windows.h>
#endif

static std::string u8(const char16_t* s) { return unpakz::utf16_to_utf8(s); }

static int run(const std::vector<std::u16string>& a) {
    if (a.size() < 2) { std::fprintf(stderr, "usage: l|x <archive> [-o dir] [--skip|--overwrite]\n"); return 64; }
    const auto cmd = u8(a[0].c_str());
    unpakz_error err{};
    err.struct_size = sizeof err;

    if (cmd == "l") {
        auto st = unpakz_list(a[1].c_str(), nullptr, [](const unpakz_entry* e, void*) -> int32_t {
            static const char* kinds[] = {"file", "dir", "symlink", "hardlink", "special"};
            std::printf("%s\t%llu\t%s\n", kinds[e->kind], static_cast<unsigned long long>(e->size), u8(e->relative_path).c_str());
            return 1;
        }, nullptr, &err);
        if (st != UNPAKZ_OK) std::fprintf(stderr, "error %d: %s\n", st, u8(err.message).c_str());
        return st;
    }

    if (cmd == "x") {
        std::u16string dest = u"out";
        unpakz_extract_options o{};
        o.struct_size = sizeof o;
        unpakz_default_extract_options(&o);
        for (std::size_t i = 2; i < a.size(); ++i) {
            if (a[i] == u"-o" && i + 1 < a.size()) dest = a[++i];
            else if (a[i] == u"--skip") o.overwrite = UNPAKZ_OVERWRITE_SKIP;
            else if (a[i] == u"--overwrite") o.overwrite = UNPAKZ_OVERWRITE_REPLACE;
            else if (a[i] == u"--no-preflight") o.preflight_pass = 0;
        }
        unpakz_result r{};
        r.struct_size = sizeof r;
        auto st = unpakz_extract(a[1].c_str(), dest.c_str(), &o, &r, &err);
        if (st != UNPAKZ_OK) std::fprintf(stderr, "error %d: %s\n", st, u8(err.message).c_str());
        else std::printf("%llu files, %llu folders, %llu bytes, %llu skipped\n", static_cast<unsigned long long>(r.files), static_cast<unsigned long long>(r.directories), static_cast<unsigned long long>(r.bytes), static_cast<unsigned long long>(r.skipped));
        return st;
    }
    return 64;
}

#ifdef _WIN32
int wmain(int argc, wchar_t** argv) {
    std::vector<std::u16string> a;
    for (int i = 1; i < argc; ++i) a.emplace_back(reinterpret_cast<const char16_t*>(argv[i]));
    SetConsoleOutputCP(CP_UTF8);
    return run(a);
}
#else
int main(int argc, char** argv) {
    std::vector<std::u16string> a;
    for (int i = 1; i < argc; ++i) {
        std::u16string w;
        if (!unpakz::utf8_to_utf16(argv[i], w)) { std::fprintf(stderr, "argument is not valid UTF-8\n"); return 64; }
        a.push_back(w);
    }
    return run(a);
}
#endif
