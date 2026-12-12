#include "detector.h"
#include <algorithm>

struct TrackerDetector {
    dc::Detector core;
    std::deque<int64_t> restarts;
    TrackerDetector(int interval_ms) : core(std::max(3, (1500 + interval_ms - 1) / interval_ms),
        std::max(2, (267 + interval_ms - 1) / interval_ms)) {}
};

extern "C" {
__declspec(dllexport) TrackerDetector *dc_create(int interval_ms) noexcept {
    try { return interval_ms > 0 ? new TrackerDetector(interval_ms) : nullptr; }
    catch (...) { return nullptr; }
}

__declspec(dllexport) void dc_destroy(TrackerDetector *detector) noexcept { delete detector; }

__declspec(dllexport) int dc_push(TrackerDetector *detector, const uint8_t *pixels, int64_t ticks) noexcept {
    try {
        auto sample = dc::make_sample(pixels, 1920, 1080, 1920 * 4, dc::Pixel::BGRA32, ticks);
        const bool dark = sample.top < dc::DARK_TOP;
        detector->core.push(std::move(sample));
        for (const auto &event : detector->core.take_events())
            if (event.kind == dc::Kind::Restart) detector->restarts.push_back(event.black_frame);
        return dark ? 2 : 1;
    } catch (...) { return 0; }
}

__declspec(dllexport) int64_t dc_take_restart(TrackerDetector *detector) noexcept {
    if (detector->restarts.empty()) return 0;
    const auto ticks = detector->restarts.front();
    detector->restarts.pop_front();
    return ticks;
}
}
