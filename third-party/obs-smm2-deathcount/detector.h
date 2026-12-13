// SMM2 데스카운트 판정 코어 (OBS 비의존, C++17).
// 트래커에서는 tracker_bridge.cpp가 캡처 간격에 맞춰 탐색 범위를 정한다.
//
// 1920x1080 프레임을 push()하고 take_events()에서 결과를 가져온다.
// 암전 직후부터 lookahead 표본 안에서 판정한다. 스트림 끝에서는 finish()를 부른다.
#pragma once
#include <cstdint>
#include <deque>
#include <memory>
#include <string>
#include <vector>

namespace dc {

enum class Kind { Menu, CourseStart, Restart, Move, CourseEnd };
const char *kind_name(Kind k);

struct Event {
    Kind kind;
    int64_t black_frame;   // 암전 시작 시각. 트래커는 100ns 단위로 넘긴다.
    int64_t black_len;     // 암전 시작부터 첫 밝은 표본까지의 간격
    int64_t pre_frame, post_frame;
    bool has_diff_prev;
    double diff_prev;      // 직전과 직후 HUD 불일치
    bool has_diff_start;
    double diff_start;     // 코스 시작 기준 HUD와 직후 HUD 불일치
    int course_count;      // 이 사건 뒤 맵별 횟수
    int total_count;       // 이 사건 뒤 전체 누적
    int wait_samples;      // 암전 뒤 첫 표본부터 판정 시점까지 지난 표본 간격 수
    bool fallback;         // 안정된 HUD가 없어 대체 표본을 선택함
};

// HUD 영역(1080p 기준)과 판정 상수. detector.py와 같아야 한다.
constexpr int ROI_X0 = 1500, ROI_Y0 = 20, ROI_X1 = 1920, ROI_Y1 = 130;
constexpr int ROI_W = ROI_X1 - ROI_X0, ROI_H = ROI_Y1 - ROI_Y0;
constexpr double DARK_TOP = 24.0, STABLE = 1.0, DIFF = 0.03, REF_SAME = 0.03;
constexpr int LOOKAHEAD = 45;   // 암전 직후부터 기준 비교까지 쓰는 전체 표본 수
constexpr int POST_WIN = 8;     // 직후 표본 뒤로 더 보는 표본 수(기준 HUD 비교 최소값)

struct Box { int y0, y1, x0, x1; };  // 끝은 미포함(파이썬 슬라이스와 같음)
using Mask = std::vector<uint8_t>;   // ROI_W*ROI_H, 0/1

// 화소 형식: RGB24 또는 BGRA32 / BGR24 (stride 바이트)
enum class Pixel { RGB24, BGR24, BGRA32 };

struct Sample {
    int64_t frame;
    double lum, top;
    Mask mask;
    mutable int hud = -1;  // hud_boxes 결과 캐시: -1 미계산, 0 없음, 1 있음
};

// 한 표본 만들기(1920x1080 입력)
Sample make_sample(const uint8_t *px, int w, int h, int stride, Pixel fmt, int64_t frame);
Mask glyph_mask(const uint8_t *px, int stride, Pixel fmt);  // ROI 영역만
std::vector<Box> hud_boxes(const Mask &m);
// 반환: has=false면 None(직전에 HUD 없음)
struct Diff { bool has; double value; int nbox; };
Diff hud_diff(const Mask *pre, const Mask &post);

class Detector {
public:
    Detector(int lookahead = LOOKAHEAD, int post_window = POST_WIN) : lookahead_(lookahead), post_window_(post_window) {}
    void set_windows(int lookahead, int post_window) {
        lookahead_ = lookahead;
        post_window_ = post_window;
    }
    void push(Sample s);
    void finish();                         // 스트림 끝: 남은 판정을 파이썬과 같게 마무리
    std::vector<Event> take_events();      // 새로 나온 사건을 꺼냄
    int course() const { return course_; }
    int total() const { return total_; }
    int course_at_end() const { return course_at_end_; }  // 마지막 「코스 끝」 직전의 맵별 횟수(Session이 엔드리스 재도전에 씀)
    // 손으로 고치기(단축키 ±1·초기화)와 OBS를 다시 켰을 때 이전 횟수 되살리기
    void set_counts(int course, int total) { course_ = course; total_ = total; }

private:
    bool step(bool final);
    bool dark(int64_t k) const;
    bool steady(int64_t a, int64_t b) const;
    bool has_hud(int64_t k) const;
    int64_t fallback(int64_t lo, int64_t hi, bool before) const;
    const Sample &at(int64_t k) const { return rows_[size_t(k - base_)]; }
    int64_t n() const { return base_ + int64_t(rows_.size()); }

    int lookahead_, post_window_;
    std::deque<Sample> rows_;
    int64_t base_ = 0;     // rows_[0]의 전체 순번
    int64_t i_ = 0;        // 다음 판정의 시작 위치
    std::unique_ptr<Mask> ref_;
    // 코스 도중에 추적을 시작했다면 다음 재시작의 HUD가 후보와 일치할 때 확정한다.
    bool ref_sure_ = false;
    int course_ = 0, total_ = 0, course_at_end_ = 0;
    bool done_ = false;
    std::vector<Event> pending_;
};

}  // namespace dc
