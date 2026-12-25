//
// Which game executable is this? See executable.h.
//

#include "executable.h"

#include <cstdio>
#include <cstring>

namespace {

    // The executables Flame was tested with. A file that is not here but passes the reference test
    // is accepted and logged as untested; add its hash once it is confirmed to work.
    const struct {
        const char *sha256;
        const char *name;
    } kTested[] = {
        {"a5957e8c52b6dee80ddf6cc1d3ea5079aaaad4d11b40e0f067d34ff4157ce9bb", "Dungeon Keeper II 1.7, GOG edition"},
    };

    const uint32_t kImageBase = 0x00400000;  // the game has no relocations: the map holds absolute addresses

    inline uint32_t rotr(uint32_t x, int n) { return (x >> n) | (x << (32 - n)); }

    struct Sha256 {
        uint32_t h[8] = {0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19};

        void block(const uint8_t *p) {
            static const uint32_t k[64] = {
                0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
                0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
                0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
                0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
                0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
                0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
                0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
                0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
            };
            uint32_t w[64];
            for(int i = 0; i < 16; ++i) {
                w[i] = (uint32_t) p[4 * i] << 24 | (uint32_t) p[4 * i + 1] << 16 | (uint32_t) p[4 * i + 2] << 8 | p[4 * i + 3];
            }
            for(int i = 16; i < 64; ++i) {
                uint32_t s0 = rotr(w[i - 15], 7) ^ rotr(w[i - 15], 18) ^ (w[i - 15] >> 3);
                uint32_t s1 = rotr(w[i - 2], 17) ^ rotr(w[i - 2], 19) ^ (w[i - 2] >> 10);
                w[i] = w[i - 16] + s0 + w[i - 7] + s1;
            }
            uint32_t a = h[0], b = h[1], c = h[2], d = h[3], e = h[4], f = h[5], g = h[6], hh = h[7];
            for(int i = 0; i < 64; ++i) {
                uint32_t t1 = hh + (rotr(e, 6) ^ rotr(e, 11) ^ rotr(e, 25)) + ((e & f) ^ (~e & g)) + k[i] + w[i];
                uint32_t t2 = (rotr(a, 2) ^ rotr(a, 13) ^ rotr(a, 22)) + ((a & b) ^ (a & c) ^ (b & c));
                hh = g; g = f; f = e; e = d + t1;
                d = c; c = b; b = a; a = t1 + t2;
            }
            h[0] += a; h[1] += b; h[2] += c; h[3] += d; h[4] += e; h[5] += f; h[6] += g; h[7] += hh;
        }
    };

    bool readFile(const wchar_t *path, std::vector<uint8_t> &data) {
        HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                  NULL, OPEN_EXISTING, 0, NULL);
        if(file == INVALID_HANDLE_VALUE) return false;
        DWORD size = GetFileSize(file, NULL), read = 0;
        bool ok = size != INVALID_FILE_SIZE && size < 64u * 1024 * 1024;
        if(ok) {
            data.resize(size);
            ok = ReadFile(file, data.data(), size, &read, NULL) && read == size;
        }
        CloseHandle(file);
        return ok;
    }

}

std::string executable::sha256(const uint8_t *data, size_t size) {
    Sha256 state;
    size_t offset = 0;
    for(; offset + 64 <= size; offset += 64) state.block(data + offset);
    uint8_t tail[128] = {};
    size_t rest = size - offset;
    memcpy(tail, data + offset, rest);
    tail[rest] = 0x80;
    size_t padded = rest + 9 <= 64 ? 64 : 128;
    uint64_t bits = (uint64_t) size * 8;
    for(int i = 0; i < 8; ++i) tail[padded - 1 - i] = (uint8_t) (bits >> (8 * i));
    state.block(tail);
    if(padded == 128) state.block(tail + 64);
    char text[65];
    for(int i = 0; i < 8; ++i) snprintf(text + 8 * i, 9, "%08x", state.h[i]);
    return text;
}

bool executable::verify(HMODULE game, const std::vector<VaReloc> &relocs, Identity &identity) {
    wchar_t wide[MAX_PATH] = L"";
    DWORD length = GetModuleFileNameW(game, wide, MAX_PATH);
    if(length && length < MAX_PATH) {
        char narrow[MAX_PATH * 3] = "";
        WideCharToMultiByte(CP_UTF8, 0, wide, -1, narrow, sizeof(narrow), NULL, NULL);
        identity.path = narrow;
        std::vector<uint8_t> file;
        if(readFile(wide, file)) {
            identity.sha256 = sha256(file.data(), file.size());
            for(auto &tested : kTested) {
                if(identity.sha256 == tested.sha256) identity.known = tested.name;
            }
        }
    }

    // the image as a whole, for a clearer message about a wholly different program
    if((uint32_t) game != kImageBase) return identity.layout = "executable.not_at_base", false;
    auto *dos = (const IMAGE_DOS_HEADER *) game;
    if(dos->e_magic != IMAGE_DOS_SIGNATURE) return identity.layout = "executable.no_header", false;
    auto *nt = (const IMAGE_NT_HEADERS *) ((const uint8_t *) game + dos->e_lfanew);
    if(nt->Signature != IMAGE_NT_SIGNATURE || nt->FileHeader.Machine != IMAGE_FILE_MACHINE_I386) {
        return identity.layout = "executable.not_32_bit", false;
    }
    uint32_t imageEnd = kImageBase + nt->OptionalHeader.SizeOfImage;

    // every reference of the map
    for(const VaReloc &r : relocs) {
        if(r.ty == VaReloc::RT_NOT_VA32) continue;  // the map marks these as not being references
        ++identity.references;
        bool same = false;
        if(r.from >= kImageBase && r.from <= imageEnd - 4) {
            uint32_t stored = *(const uint32_t *) r.from;
            if(r.ty == VaReloc::RT_REL32) stored += r.from + 4;
            same = stored == r.to + r.value;
        }
        if(same) continue;
        if(identity.different++ == 0) identity.firstDifferent = r.from;
    }
    return identity.different == 0 && identity.references != 0;
}

text::Line executable::refusal(const Identity &identity) {
    text::Line out = identity.path.empty() ? text::line("executable.other_unnamed")
                                           : text::line("executable.other", {{"file", identity.path}});
    out += "\n\n";
    if(identity.layout) {
        out += text::line(identity.layout);
    } else {
        out += text::line("executable.references", {{"different", text::number(identity.different)},
                                                    {"references", text::number(identity.references)},
                                                    {"address", text::hex8(identity.firstDifferent)}});
    }
    out += "\n";
    if(identity.known) {
        out += text::line("executable.changed_in_memory", {{"name", identity.known}});
        out += "\n";
    } else if(!identity.sha256.empty()) {
        out += text::line("executable.sha256", {{"sha256", identity.sha256}});
        out += "\n";
    }
    out += "\n";
    out += text::line("executable.nothing_changed");
    return out;
}
