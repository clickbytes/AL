#pragma once
#include "level.h"
#include <algorithm>
#include <condition_variable>
#include <cstdint>
#include <functional>
#include <mutex>
#include <vector>

using Samples = std::vector<int16_t>;
constexpr size_t rate = 16000;
constexpr size_t limit = 30 * rate;

struct Snapshot {
    Samples audio;
    bool final = false;
};

// Keep one bounded recording. While the decoder is busy, newer audio replaces
// the pending preview. The final pass always sees every sample, even a short tail.
class Recording {
    mutable std::mutex guard;
    std::condition_variable ready;
    Samples audio;
    bool finished = false;
    bool failed = false;
    const bool accelerated;
    size_t next;
    LevelMeter meter{rate};
    const std::function<void(int)> level;
    const std::function<void(const int16_t *, size_t)> keep;

public:
    // `copy` receives exactly the samples that the recording stores, before the decoder can take them.
    explicit Recording(std::function<void(int)> report = {}, bool fast = false,
                       std::function<void(const int16_t *, size_t)> copy = {})
        : accelerated(fast), next((fast ? 440 : 600) * rate / 1000), level(std::move(report)), keep(std::move(copy)) {}

    bool append(const int16_t * data, size_t count) {
        // The single capture thread also drives the meter, independently of decoding.
        if (level) meter.accept(data, count, level);
        std::lock_guard lock(guard);
        if (finished) return false;
        const size_t accepted = std::min(count, limit - audio.size());
        if (keep && accepted) keep(data, accepted);
        audio.insert(audio.end(), data, data + accepted);
        // The producer closes the device before publishing the final frame,
        // including when the sample cap itself ended the capture.
        if (audio.size() == limit) return false;
        if (audio.size() >= next) ready.notify_one();
        return true;
    }

    void finish(bool success) {
        std::lock_guard lock(guard);
        finished = true;
        failed = !success;
        ready.notify_one();
    }

    bool take(Snapshot & out) {
        std::unique_lock lock(guard);
        ready.wait(lock, [&] { return finished || audio.size() >= next; });
        if (failed) return false;
        out = {audio, finished};
        const size_t ms = audio.size() < rate * 6 ? (accelerated ? 320 : 600)
            : audio.size() < rate * 15 ? (accelerated ? 600 : 900) : (accelerated ? 1000 : 1500);
        next = audio.size() + ms * rate / 1000;
        return true;
    }
};

bool capture_microphone(Recording & recording, const std::function<void()> & listening);
