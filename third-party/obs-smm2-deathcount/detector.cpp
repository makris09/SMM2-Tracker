// 트래커용 판정 코어. 표본 간격은 tracker_bridge.cpp에서 설정한다.
#include "detector.h"

#include <algorithm>
#include <cmath>
#include <stdexcept>

namespace dc {

const char *kind_name(Kind k) {
    switch (k) {
    case Kind::Menu: return "menu";
    case Kind::CourseStart: return "course-start";
    case Kind::Restart: return "RESTART";
    case Kind::Move: return "move";
    case Kind::CourseEnd: return "course-end";
    }
    return "?";
}

static inline void rgb_at(const uint8_t *p, Pixel fmt, int &r, int &g, int &b) {
    if (fmt == Pixel::RGB24) { r = p[0]; g = p[1]; b = p[2]; }
    else { b = p[0]; g = p[1]; r = p[2]; }  // BGR24, BGRA32
}
static inline int bpp(Pixel fmt) { return fmt == Pixel::BGRA32 ? 4 : 3; }

// scipy.ndimage.uniform_filter1d(size=21, mode='nearest')와 같은 계산 순서(누적 합을 차례로 더하고 뺌)
static void uniform1d(const double *in, double *out, int len, int step, int size) {
    const int half = size / 2;
    auto get = [&](int k) { k = std::clamp(k, 0, len - 1); return in[size_t(k) * step]; };
    double tmp = 0.0;
    for (int l = -half; l < size - half; ++l) tmp += get(l);
    tmp /= double(size);
    out[0] = tmp;
    for (int l = 1; l < len; ++l) {
        tmp += (get(l + size - half - 1) - get(l - half - 1)) / double(size);
        out[size_t(l) * step] = tmp;
    }
}

Mask glyph_mask(const uint8_t *px, int stride, Pixel fmt) {
    // 파이썬 glyph_mask: 무채색(hi-lo < 40), 주변 21x21 평균보다 25 넘게 밝음, 밝기 > 40
    const int W = ROI_W, H = ROI_H, B = bpp(fmt);
    std::vector<double> gray(size_t(W) * H), tmp(size_t(W) * H), local(size_t(W) * H);
    std::vector<int> span(size_t(W) * H);
    for (int y = 0; y < H; ++y) {
        const uint8_t *row = px + size_t(ROI_Y0 + y) * stride + size_t(ROI_X0) * B;
        for (int x = 0; x < W; ++x) {
            int r, g, b;
            rgb_at(row + size_t(x) * B, fmt, r, g, b);
            gray[size_t(y) * W + x] = double(r + g + b) / 3.0;
            span[size_t(y) * W + x] = std::max({r, g, b}) - std::min({r, g, b});
        }
    }
    for (int x = 0; x < W; ++x) uniform1d(&gray[x], &tmp[x], H, W, 21);              // 축 0(세로) 먼저
    for (int y = 0; y < H; ++y) uniform1d(&tmp[size_t(y) * W], &local[size_t(y) * W], W, 1, 21);  // 축 1
    Mask m(size_t(W) * H);
    for (size_t k = 0; k < m.size(); ++k)
        m[k] = (span[k] < 40) && (gray[k] - local[k] > 25.0) && (gray[k] > 40.0);
    return m;
}

Sample make_sample(const uint8_t *px, int w, int h, int stride, Pixel fmt, int64_t frame) {
    if (w != 1920 || h != 1080) throw std::invalid_argument("make_sample: 1920x1080만 받는다");
    const int B = bpp(fmt);
    Sample s;
    s.frame = frame;
    // lum: 모든 화소·채널 평균
    uint64_t sum = 0;
    for (int y = 0; y < h; ++y) {
        const uint8_t *row = px + size_t(y) * stride;
        if (B == 3) { for (int x = 0; x < w * 3; ++x) sum += row[x]; }
        else for (int x = 0; x < w; ++x) sum += uint32_t(row[x * 4]) + row[x * 4 + 1] + row[x * 4 + 2];
    }
    s.lum = double(sum) / (double(w) * h * 3.0);
    // top: 4칸 간격 표본의 채널 최대값, 상위 0.5% (numpy percentile 선형 보간)
    std::vector<uint8_t> v;
    v.reserve(size_t(w / 4) * (h / 4));
    for (int y = 0; y < h; y += 4) {
        const uint8_t *row = px + size_t(y) * stride;
        for (int x = 0; x < w; x += 4) {
            const uint8_t *p = row + size_t(x) * B;
            v.push_back(std::max({p[0], p[1], p[2]}));
        }
    }
    const double pos = 0.995 * double(v.size() - 1);
    const size_t lo = size_t(std::floor(pos));
    std::nth_element(v.begin(), v.begin() + lo, v.end());
    const double vlo = v[lo];
    double vhi = vlo;
    if (lo + 1 < v.size()) vhi = *std::min_element(v.begin() + lo + 1, v.end());
    s.top = vlo + (vhi - vlo) * (pos - double(lo));
    s.mask = glyph_mask(px, stride, fmt);
    return s;
}

std::vector<Box> hud_boxes(const Mask &m) {
    // 4방향 연결 덩어리(scipy.ndimage.label 기본값)
    const int W = ROI_W, H = ROI_H;
    std::vector<int> lab(m.size(), 0), stack;
    struct Comp { int y0, y1, x0, x1, n; };
    std::vector<Comp> comps;
    for (int y = 0; y < H; ++y)
        for (int x = 0; x < W; ++x) {
            const size_t k0 = size_t(y) * W + x;
            if (!m[k0] || lab[k0]) continue;
            const int id = int(comps.size()) + 1;
            Comp c{y, y + 1, x, x + 1, 0};
            lab[k0] = id;
            stack.assign(1, int(k0));
            while (!stack.empty()) {
                const int k = stack.back();
                stack.pop_back();
                const int cy = k / W, cx = k % W;
                ++c.n;
                c.y0 = std::min(c.y0, cy); c.y1 = std::max(c.y1, cy + 1);
                c.x0 = std::min(c.x0, cx); c.x1 = std::max(c.x1, cx + 1);
                const int nb[4][2] = {{cy - 1, cx}, {cy + 1, cx}, {cy, cx - 1}, {cy, cx + 1}};
                for (auto &q : nb) {
                    if (q[0] < 0 || q[0] >= H || q[1] < 0 || q[1] >= W) continue;
                    const size_t kk = size_t(q[0]) * W + q[1];
                    if (m[kk] && !lab[kk]) { lab[kk] = id; stack.push_back(int(kk)); }
                }
            }
            comps.push_back(c);
        }
    std::vector<Box> cand;
    for (auto &c : comps) {
        const int h = c.y1 - c.y0, w = c.x1 - c.x0;
        if (h >= 12 && h <= 70 && double(c.n) >= 0.2 * h * w) cand.push_back({c.y0, c.y1, c.x0, c.x1});
    }
    auto same = [](const Box &a, const Box &b) { return a.y0 == b.y0 && a.y1 == b.y1 && a.x0 == b.x0 && a.x1 == b.x1; };
    std::vector<Box> outer;
    for (auto &c : cand) {
        bool inside = false;
        for (auto &d : cand)
            if (!same(d, c) && d.y0 <= c.y0 && d.y1 >= c.y1 && d.x0 <= c.x0 && d.x1 >= c.x1) { inside = true; break; }
        if (!inside) outer.push_back(c);
    }
    std::vector<Box> keep;
    for (auto &c : outer) {
        int row = 0;
        for (auto &d : outer)
            if (std::abs(d.y0 - c.y0) <= 4 && std::abs(d.y1 - c.y1) <= 4) ++row;
        if (row >= 2 || (c.x1 - c.x0) >= 2 * (c.y1 - c.y0)) keep.push_back(c);
    }
    return keep;
}

static bool same_place(const Box &p, const Box &q) {
    if (std::abs(p.y0 - q.y0) > 4 || std::abs(p.y1 - q.y1) > 4) return false;
    const int iw = std::min(p.x1, q.x1) - std::max(p.x0, q.x0);
    return iw >= 0.5 * std::min(p.x1 - p.x0, q.x1 - q.x0);
}

Diff hud_diff(const Mask *pre, const Mask &post) {
    if (!pre) return {false, 0.0, 0};
    const auto bp = hud_boxes(*pre), bq = hud_boxes(post);
    if (bp.empty()) return {false, 0.0, 0};
    std::vector<Box> boxes;
    for (auto &p : bp)
        for (auto &q : bq)
            if (same_place(p, q)) { boxes.push_back(p); break; }
    // 점수와 시간을 지나는 중앙 줄이 있으면 위아래 배경 무늬를 글자 수에서 뺀다.
    std::vector<Box> row;
    for (auto &b : boxes)
        if (b.y0 <= ROI_H / 2 && ROI_H / 2 < b.y1) row.push_back(b);
    if (!row.empty()) boxes.swap(row);
    if (!boxes.empty()) {  // 글자 높이 중앙값과 25% 넘게 다른 상자 빼기
        std::vector<int> hs;
        for (auto &b : boxes) hs.push_back(b.y1 - b.y0);
        std::sort(hs.begin(), hs.end());
        const size_t n = hs.size();
        const double med = n % 2 ? double(hs[n / 2]) : (hs[n / 2 - 1] + hs[n / 2]) / 2.0;
        std::vector<Box> kept;
        for (auto &b : boxes)
            if (std::abs(double(b.y1 - b.y0) - med) <= 0.25 * med) kept.push_back(b);
        boxes.swap(kept);
    }
    if (boxes.empty()) return {true, 1.0, 0};
    const int W = ROI_W, H = ROI_H;
    std::vector<uint8_t> sel(size_t(W) * H, 0);
    for (auto &b : boxes)
        for (int y = std::max(b.y0 - 1, 0); y < std::min(b.y1 + 1, H); ++y)
            for (int x = std::max(b.x0 - 1, 0); x < std::min(b.x1 + 1, W); ++x) sel[size_t(y) * W + x] = 1;
    // 압축 영상에서 글자 가장자리가 1화소 흔들려도 같은 글자로 보도록,
    // 한쪽에만 켜진 화소라도 다른 쪽 3×3 이웃에 켜진 화소가 있으면 차이로 세지 않는다
    auto on = [&](const Mask &m, int x, int y) { const size_t k = size_t(y) * W + x; return sel[k] && m[k]; };
    auto near = [&](const Mask &m, int x, int y) {
        for (int dy = -1; dy <= 1; ++dy)
            for (int dx = -1; dx <= 1; ++dx) {
                const int xx = x + dx, yy = y + dy;
                if (xx >= 0 && yy >= 0 && xx < W && yy < H && on(m, xx, yy)) return true;
            }
        return false;
    };
    long uni = 0, dif = 0;
    for (int y = 0; y < H; ++y)
        for (int x = 0; x < W; ++x) {
            const bool a = on(*pre, x, y), c = on(post, x, y);
            if (!a && !c) continue;
            ++uni;
            if (a != c) dif += a ? !near(post, x, y) : !near(*pre, x, y);
        }
    return {true, uni ? double(dif) / double(uni) : 0.0, int(boxes.size())};
}

// ---- 상태 기계: 파이썬 detect() 루프를 표본이 들어오는 대로 이어서 돈다 ----

bool Detector::dark(int64_t k) const { return at(k).top < DARK_TOP; }
bool Detector::steady(int64_t a, int64_t b) const {
    const Sample &r1 = at(a), &r2 = at(b);
    return std::fabs(r1.lum - r2.lum) <= STABLE && std::fabs(r1.top - r2.top) <= 3.0;
}
bool Detector::has_hud(int64_t k) const {
    const Sample &s = at(k);
    if (s.hud < 0) s.hud = hud_boxes(s.mask).empty() ? 0 : 1;
    return s.hud == 1;
}

// 같은 장면에서 페이드 영향을 덜 받은 표본을 고른다.
int64_t Detector::fallback(int64_t lo, int64_t hi, bool before) const {
    int64_t peak = lo;
    for (int64_t k = lo; k < hi; ++k)
        if (at(k).top > at(peak).top) peak = k;
    if (before) {
        // 카드가 사라질 때의 작은 글자가 잠시 HUD처럼 보인다. 밝은 표본 중 시간상 가운데를 쓴다.
        std::vector<int64_t> high;
        for (int64_t k = hi - 1; k >= lo; --k)
            if (at(k).top >= 0.9 * at(peak).top) high.push_back(k);
        return high[high.size() / 2];
    }
    for (int64_t k = lo; k + 1 < hi; ++k)
        if (at(k).top >= 0.8 * at(peak).top && has_hud(k) && has_hud(k + 1)) return k;
    return peak;
}

void Detector::push(Sample s) {
    if (done_) return;
    // 장시간 암전에서도 시작과 끝만 보관한다. 길이는 입력 시각으로 구한다.
    if (s.top < DARK_TOP && rows_.size() >= 2 && dark(n() - 1) && dark(n() - 2)) {
        rows_.back() = std::move(s);
        return;
    }
    rows_.push_back(std::move(s));
    step(false);
    while (!rows_.empty() && base_ < i_ - lookahead_) {
        rows_.pop_front();
        ++base_;
    }
}

void Detector::finish() {
    if (done_) return;
    step(true);
    done_ = true;
}

std::vector<Event> Detector::take_events() {
    std::vector<Event> out;
    out.swap(pending_);
    return out;
}

// 표본이 모자라 결정할 수 없으면 false를 돌려주고 다음 push 때 같은 자리에서 다시 시작한다.
bool Detector::step(bool final) {
    for (;;) {
        if (i_ >= n()) return true;
        if (!dark(i_)) { ++i_; continue; }
        int64_t j = i_;
        while (j + 1 < n() && dark(j + 1)) ++j;
        const int64_t start = j + 1;
        if (start == n()) return final;  // 암전 중에는 직후 화면이 없다.
        // 직후 탐색과 기준 비교를 모두 같은 구간 안에서 마친다. 다음 암전은 포함하지 않는다.
        int64_t end = start;
        while (end < std::min(start + lookahead_, n()) && !dark(end)) ++end;
        const bool closed = final || end < n() || end == start + lookahead_;
        int64_t b = start;
        while (b + 2 < end && !(steady(b, b + 1) && steady(b + 1, b + 2) && has_hud(b))) ++b;
        const bool use_fallback = b + 2 >= end;
        if (!closed && (use_fallback || (ref_ && b + post_window_ > end))) return false;
        if (use_fallback) b = fallback(start, end, false);

        // 이전 암전 안으로 거슬러 가지 않는다. 직전 화면은 안정된 세 표본의 가운데다.
        int64_t lo = i_;
        while (lo > std::max(base_, i_ - lookahead_) && !dark(lo - 1)) --lo;
        int64_t a = i_ - 2;
        while (a > lo && !(steady(a - 1, a) && steady(a, a + 1))) --a;
        if (a <= lo) a = lo < i_ ? fallback(lo, i_, true) : i_;
        const Sample &pre = at(a), &post = at(b);
        const Diff d = hud_diff(&pre.mask, post.mask);
        const bool post_hud = has_hud(b);
        Diff dr{false, 0.0, 0};
        if (ref_ && post_hud) {
            // 재시작 직후 타이머가 바로 1 줄어 직후 한 장만 보면 이동으로 오판한다(300→299).
            // 원형으로 열리는 문과 토관은 점수만 먼저 보인다. 가장 많은 글자가 맞은 표본끼리 비교한다.
            dr = hud_diff(ref_.get(), post.mask);
            for (int64_t c = start, e = std::min(b + post_window_, end); c < e; ++c) {
                if (c == b || !has_hud(c)) continue;
                const Diff dc = hud_diff(ref_.get(), at(c).mask);
                if (dc.nbox > dr.nbox || (dc.nbox == dr.nbox && dc.value < dr.value)) dr = dc;
            }
        }
        Kind kind;
        if (!post_hud) {
            kind = d.has ? Kind::CourseEnd : Kind::Menu;
            if (d.has) course_at_end_ = course_;
            ref_.reset();
            ref_sure_ = false;
            course_ = 0;
        } else if (!d.has) {
            kind = Kind::CourseStart;
            ref_ = std::make_unique<Mask>(post.mask);
            ref_sure_ = true;
            course_ = 0;
        } else if (dr.has && (ref_sure_ || dr.value < REF_SAME)) {
            kind = dr.value < REF_SAME ? Kind::Restart : Kind::Move;
            ref_sure_ = true;  // 후보와 같은 재시작이 또 나왔으면 후보가 맞다
        } else {  // 코스 도중에 추적을 시작해 기준이 없거나 후보와 다르면 직전과 비교한다.
            // 문과 토관은 화면 일부가 먼저 밝아진다. 글자끼리 겹치지 않아도 이 변화는 보인다.
            // 화면을 거의 가린 채 남은 작은 글씨는 제외한다. 대체 표본은 페이드 중일 수 있다.
            const int64_t visible = use_fallback ? end : b + 1;
            double peak_lum = 0.0;
            for (int64_t k = start; k < visible; ++k) peak_lum = std::max(peak_lum, at(k).lum);
            int iris = 0;
            for (int64_t k = start; k < std::min(start + post_window_, visible); ++k) {
                const auto &row = at(k);
                if (row.top >= 0.5 * post.top && row.lum >= 0.02 * peak_lum && row.lum <= 0.25 * peak_lum) ++iris;
            }
            kind = d.value > DIFF && iris < 2 ? Kind::Restart : Kind::Move;
            // 재시작 직후 HUD는 코스 시작 직후와 같으므로 후보로 둔다. 후보가 사실 이동 직후였다면 다음 재시작에서 바뀐다
            if (kind == Kind::Restart && !ref_sure_) ref_ = std::make_unique<Mask>(post.mask);
        }
        if (kind == Kind::Restart) {
            ++total_;
            ++course_;
        }
        Event e{kind, at(i_).frame, at(start).frame - at(i_).frame, pre.frame, post.frame,
                d.has, d.value, dr.has, dr.value, course_, total_, int(n() - 1 - start), use_fallback};
        pending_.push_back(e);
        i_ = j + 1;
    }
}

}  // namespace dc
