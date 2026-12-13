#include "detector.h"
#include <algorithm>

struct TrackerDetector {
    dc::Detector core;
    std::deque<dc::Event> transitions;
    explicit TrackerDetector(int interval_ms) { set_interval(interval_ms); }
    void set_interval(int ms) {
        core.set_windows(std::max(3, 1 + 1499 / ms), std::max(2, 1 + 266 / ms));
    }
};

extern "C" {
__declspec(dllexport) TrackerDetector *dc_create(int interval_ms) noexcept {
    try { return interval_ms > 0 ? new TrackerDetector(interval_ms) : nullptr; }
    catch (...) { return nullptr; }
}

__declspec(dllexport) void dc_set_interval(TrackerDetector *detector, int interval_ms) noexcept {
    if (detector && interval_ms > 0) detector->set_interval(interval_ms);
}
__declspec(dllexport) void dc_destroy(TrackerDetector *detector) noexcept { delete detector; }

__declspec(dllexport) int dc_push(TrackerDetector *detector, const uint8_t *pixels, int64_t ticks) noexcept {
    try {
        if (!detector || !pixels) return 0;
        auto sample = dc::make_sample(pixels, 1920, 1080, 1920 * 4, dc::Pixel::BGRA32, ticks);
        const bool dark = sample.top < dc::DARK_TOP;
        detector->core.push(std::move(sample));
        for (const auto &event : detector->core.take_events()) detector->transitions.push_back(event);
        return dark ? 2 : 1;
    } catch (...) { return 0; }
}

// Both entry points consume the same queue. The tracker checks the scene
// preceding the fade as well. Older callers can still request only restarts.
__declspec(dllexport) int64_t dc_take_transition(TrackerDetector *detector, int *kind) noexcept {
    if (!detector || !kind || detector->transitions.empty()) return 0;
    const auto event = detector->transitions.front();
    detector->transitions.pop_front();
    *kind = static_cast<int>(event.kind);
    return event.black_frame;
}

__declspec(dllexport) int64_t dc_take_restart(TrackerDetector *detector) noexcept {
    int kind;
    while (const auto ticks = dc_take_transition(detector, &kind))
        if (kind == static_cast<int>(dc::Kind::Restart)) return ticks;
    return 0;
}
}
