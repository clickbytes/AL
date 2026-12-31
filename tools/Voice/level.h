#pragma once
#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>

// 80 ms RMS in a fixed -60..0 dBFS range. Keep silence at zero across devices.
class LevelMeter {
    const size_t window;
    size_t samples = 0;
    double energy = 0;

public:
    explicit LevelMeter(size_t rate) : window(rate * 80 / 1000) {}

    template<class Report>
    void accept(const int16_t * pcm, size_t count, Report report) {
        for (size_t i = 0; i < count; ++i) {
            const double value = pcm[i] / 32768.0;
            energy += value * value;
            if (++samples == window) {
                const double db = 10 * std::log10(std::max(1e-6, energy / samples));
                report(static_cast<int>(std::round((db + 60) * 100 / 60)));
                energy = 0;
                samples = 0;
            }
        }
    }
};
