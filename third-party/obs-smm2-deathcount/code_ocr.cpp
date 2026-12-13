// Adapted from obs-smm2-deathcount 0.2.0 core/code_ocr.cpp, GPL-2.0.
// CourseVision checks the yellow card. Only the best complete set of nine
// glyphs is considered here. A failed checksum falls back to the host OCR.
#include "detector.h"
#include <string>

#include <algorithm>
#include <vector>

#include "code_templates.h"  // tools/code_ocr.py train이 만든 글자 견본

namespace dc {
namespace {

constexpr const char *ALPHABET = "0123456789BCDFGHJKLMNPQRSTVWXY";
constexpr uint64_t XOR_KEY = 0x1680E07C;
constexpr int RX0 = 110, RY0 = 255, RX1 = 560, RY1 = 315, RW = RX1 - RX0, RH = RY1 - RY0;
constexpr int GW = code_tpl::GW, GH = code_tpl::GH;
static_assert(sizeof(code_tpl::CHARS) == 31, "견본 글자 30개");

struct Rgb { int r, g, b; };
Rgb at(const uint8_t *px, int stride, Pixel fmt, int x, int y) {
    const int B = fmt == Pixel::BGRA32 ? 4 : 3;
    const uint8_t *p = px + size_t(y) * stride + size_t(x) * B;
    return fmt == Pixel::RGB24 ? Rgb{p[0], p[1], p[2]} : Rgb{p[2], p[1], p[0]};
}

struct Glyph { float v[GW * GH]; double w; };

// 견본 c와의 거리: 축소 잉크 제곱 오차 합 + 20×(폭/높이 차)²
double distance(const Glyph &g, int c) {
    double s = 0;
    for (int k = 0; k < GW * GH; ++k) {
        const double e = g.v[k] - code_tpl::V[c][k] / 255.0;
        s += e * e;
    }
    const double dw = g.w - code_tpl::W[c];
    return s + 20.0 * dw * dw;
}

double nearest(const Glyph &g) {
    double m = distance(g, 0);
    for (int c = 1; c < 30; ++c) m = std::min(m, distance(g, c));
    return m;
}

// numpy median(정수 목록): 짝수 개면 가운데 둘의 평균, 호출하는 쪽에서 int로 자른다
double median(std::vector<int> v) {
    std::sort(v.begin(), v.end());
    const size_t n = v.size();
    return n % 2 ? v[n / 2] : (v[n / 2 - 1] + v[n / 2]) / 2.0;
}

// 코드 영역의 글자 9개. 개수가 맞지 않으면 빈 목록.
std::vector<Glyph> glyphs(const uint8_t *px, int stride, Pixel fmt) {
    std::vector<float> g(size_t(RW) * RH);
    for (int y = 0; y < RH; ++y)
        for (int x = 0; x < RW; ++x) g[size_t(y) * RW + x] = float(at(px, stride, fmt, RX0 + x, RY0 + y).g);
    std::vector<float> s = g;  // numpy median: 짝수 개면 가운데 둘의 평균
    const size_t n = s.size(), h2 = n / 2;
    std::nth_element(s.begin(), s.begin() + h2, s.end());
    float bg = s[h2];
    if (n % 2 == 0) bg = (bg + *std::max_element(s.begin(), s.begin() + h2)) / 2.0f;
    std::vector<float> ink(g.size());
    for (size_t k = 0; k < g.size(); ++k) ink[k] = std::clamp((bg - g[k]) / 90.0f, 0.0f, 1.0f);
    auto on = [&](int x, int y) { return ink[size_t(y) * RW + x] > 0.3f; };
    // Ignore a disconnected fringe on either outer row of the yellow card.
    for (const int edge : {0, RH - 1}) {
        const int neighbor = edge == 0 ? 1 : RH - 2;
        const auto row = ink.begin() + neighbor * RW;
        if (std::none_of(row, row + RW, [](float v) { return v > .3f; }))
            std::fill_n(ink.begin() + edge * RW, RW, 0.f);
    }
    // 세로줄 x0..x1의 잉크 위·아래 끝(없으면 false)
    auto ends = [&](int x0, int x1, int &r0, int &r1) {
        r0 = r1 = -1;
        for (int y = 0; y < RH; ++y)
            for (int x = x0; x < x1; ++x)
                if (on(x, y)) { if (r0 < 0) r0 = y; r1 = y; break; }
        return r0 >= 0;
    };

    std::vector<char> col(RW + 1, 0);  // 끝에 빈 줄 하나
    for (int y = 0; y < RH; ++y)
        for (int x = 0; x < RW; ++x)
            if (on(x, y)) col[x] = 1;
    int top0, bot0;
    if (!ends(0, RW, top0, bot0)) return {};
    const int full = bot0 + 1 - top0;
    // 하이픈 지우기(설명은 code_ocr.py)
    const double lo_band = top0 + 0.3 * full, hi_band = top0 + 0.7 * full;
    std::vector<char> mid(RW, 0);
    for (int x = 0; x < RW; ++x) {
        int r0, r1;
        if (col[x] && ends(x, x + 1, r0, r1)) mid[x] = r0 >= lo_band && r1 <= hi_band;
    }
    for (int x = 0; x < RW;) {
        if (!mid[x]) { ++x; continue; }
        int e = x;
        while (e < RW && mid[e]) ++e;
        const bool open_side = x == 0 || !col[x - 1] || e == RW || !col[e];
        if (e - x >= 6 && open_side) std::fill(col.begin() + x, col.begin() + e, char(0));
        x = e;
    }
    std::vector<std::pair<int, int>> chars;
    std::vector<int> tops, bots;
    for (int a = 0; a < RW;) {
        if (!col[a]) { ++a; continue; }
        int b = a;
        while (col[b]) ++b;
        int r0, r1;
        ends(a, b, r0, r1);
        if (r1 - r0 + 1 >= 0.4 * full) {  // 키가 작은 덩어리(하이픈)는 뺀다
            chars.push_back({a, b});
            tops.push_back(r0);
            bots.push_back(r1);
        }
        a = b;
    }
    if (chars.empty()) return {};
    const int top = int(median(tops)), bot = int(median(bots)) + 1, hh = bot - top;
    if (hh < 16 || hh > 52) return {};
    auto feat = [&](int a, int b) {
        Glyph gl;
        const int ww = b - a;
        for (int i = 0; i < GH; ++i) {
            const int y0 = i * hh / GH, y1 = std::max((i + 1) * hh / GH, y0 + 1);
            for (int j = 0; j < GW; ++j) {
                const int x0 = j * ww / GW, x1 = std::max((j + 1) * ww / GW, x0 + 1);
                double sum = 0;
                for (int y = y0; y < y1; ++y)
                    for (int x = x0; x < x1; ++x) sum += ink[size_t(top + y) * RW + a + x];
                gl.v[i * GW + j] = float(sum / ((y1 - y0) * (x1 - x0)));
            }
        }
        gl.w = double(ww) / hh;
        return gl;
    };
    // 붙어 찍힌 글자 쌍: 가장 넓은 덩어리를 25~75% 사이에서 양쪽 조각이 견본과 가장 잘 맞는 자리로 가른다
    while (chars.size() < 9) {
        size_t k = 0;
        for (size_t i = 1; i < chars.size(); ++i)
            if (chars[i].second - chars[i].first > chars[k].second - chars[k].first) k = i;
        const auto [a, b] = chars[k];
        if (b - a < 1.2 * hh) break;
        int best = -1;
        double best_cost = 0;
        for (int m = a + (b - a) / 4; m <= a + (b - a) * 3 / 4; ++m) {
            const double c = nearest(feat(a, m)) + nearest(feat(m, b));
            if (best < 0 || c < best_cost) { best = m; best_cost = c; }
        }
        chars[k] = {a, best};
        chars.insert(chars.begin() + k + 1, {best, b});
    }
    if (chars.size() != 9) return {};
    std::vector<Glyph> out;
    for (auto [a, b] : chars) out.push_back(feat(a, b));
    return out;
}

}  // namespace

bool code_valid(const std::string &c9) {
    if (c9.size() != 9) return false;
    uint64_t n = 0;
    for (int k = 8; k >= 0; --k) {
        const char *p = std::char_traits<char>::find(ALPHABET, 30, c9[k]);
        if (!p) return false;
        n = n * 30 + uint64_t(p - ALPHABET);
    }
    const uint64_t data_id = (((n & 0xFFF) << 20) | ((n >> 14) & 0xFFFFF)) ^ XOR_KEY;
    return ((n >> 12) & 1) == 1 && ((n >> 40) & 0xF) == 8 && ((n >> 34) & 0x3F) == (data_id - 31) % 64;
}


std::string read_card(const uint8_t *pixels) {
    const auto letters = glyphs(pixels, 1920 * 4, Pixel::BGRA32);
    if (letters.size() != 9) return {};
    std::string code;
    for (const auto &g : letters) {
        int best = 0;
        double score = distance(g, 0);
        for (int c = 1; c < 30; ++c) {
            const double next = distance(g, c);
            if (next < score) { best = c; score = next; }
        }
        code += ALPHABET[best];
    }
    return code_valid(code) ? code : std::string{};
}
}  // namespace dc

extern "C" __declspec(dllexport) int dc_read_code(const uint8_t *pixels, int size, char *out, int capacity) noexcept {
    try {
        if (!pixels || size != 1920 * 1080 * 4 || !out || capacity < 9) return 0;
        const auto code = dc::read_card(pixels);
        if (code.size() != 9) return 0;
        std::copy(code.begin(), code.end(), out);
        return 1;
    } catch (...) { return 0; }
}

extern "C" __declspec(dllexport) int dc_valid_code(const char *code, int size) noexcept {
    try { return code && size == 9 && dc::code_valid(std::string(code, 9)); }
    catch (...) { return 0; }
}
