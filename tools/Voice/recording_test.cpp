#include "recording.h"
#include <iostream>

int main() {
    LevelMeter meter(rate);
    std::vector<int> levels;
    auto report = [&](int level) { levels.push_back(level); };
    Samples block(rate * 80 / 1000);
    meter.accept(block.data(), 3, report);
    meter.accept(block.data() + 3, block.size() - 3, report);
    for (int16_t sample : {-32768, 32767, 3277, 1}) {
        std::fill(block.begin(), block.end(), sample);
        meter.accept(block.data(), block.size(), report);
    }
    if (levels != std::vector<int>{0, 100, 100, 67, 0}) return 6;
    std::cout << "PASS level across partial blocks, silence, clipping and -20 dBFS\n";
    Recording queue;
    Samples pcm(limit, 17);
    Snapshot frame;
    queue.append(pcm.data(), rate);
    if (!queue.take(frame) || frame.final || frame.audio.size() != rate) return 1;
    // Simulate a slow decode. Only the newest prefix should be taken.
    for (int i = 0; i < 10; ++i) queue.append(pcm.data(), rate);
    if (!queue.take(frame) || frame.final || frame.audio.size() != rate * 11) return 2;
    queue.append(pcm.data(), 3);
    queue.finish(true);
    if (!queue.take(frame) || !frame.final || frame.audio.size() != rate * 11 + 3) return 3;
    Recording full;
    full.append(pcm.data(), rate);
    if (full.append(pcm.data(), limit) || !full.take(frame) || !frame.final || frame.audio != pcm) return 4;
    Recording broken;
    broken.finish(false);
    if (broken.take(frame)) return 5;
    std::cout << "PASS latest preview, final tail, time limit and capture failure\n";
}
