#include "recognizer.h"
#include <array>
#include <cstdlib>
#include <fcntl.h>
#include <io.h>
#include <iostream>
#include <thread>

// Keep each pipe event intact when recognition and capture report concurrently.
static std::mutex output;

static void report_level(int percent) {
    std::lock_guard lock(output);
    std::cout << "LEVEL " << percent << std::endl;
}

static bool read_pcm(Recording & recording) {
    std::array<int16_t, rate / 50> chunk;
    while (std::cin.read(reinterpret_cast<char *>(chunk.data()), sizeof(chunk))) {
        if (!recording.append(chunk.data(), chunk.size())) return true;
    }
    const auto bytes = std::cin.gcount();
    if (!std::cin.eof() || bytes % 2) return false;
    if (bytes) recording.append(chunk.data(), bytes / 2);
    return true;
}

// The same scheduling and decoder serve a microphone or a paced replay.
static bool transcribe(const std::string & directory, int threads, bool microphone) {
    Recording recording(report_level);
    std::thread source([&] {
        // Opening the dialog can warm up the model. Only an explicit Record signal
        // can reach the microphone. Read one byte without buffering a later Stop.
        char command;
        if (_read(_fileno(stdin), &command, 1) != 1 || command != 'R') {
            recording.finish(false);
            return;
        }
        recording.finish(microphone ? capture_microphone(recording) : read_pcm(recording));
    });
    Snapshot frame;
    size_t decoded = 0;
    std::string text;
    try {
        // Model initialization can take longer than the first word. Capture concurrently.
        Recognizer model(directory, threads);
        while (recording.take(frame)) {
            if (frame.audio.size() != decoded) text = model.decode(frame.audio);
            decoded = frame.audio.size();
            std::lock_guard lock(output);
            std::cout << (frame.final ? "FINAL " : "PART ") << decoded << " " << text << std::endl;
            if (frame.final) break;
        }
    } catch (const std::exception & e) {
        std::cerr << e.what() << std::endl;
        std::_Exit(5); // A pipe reader can still be waiting for input.
    }
    source.join();
    return frame.final;
}

int main(int argc, char ** argv) try {
    if (argc != 4) return 2;
    const std::string mode(argv[1]);
    if (mode != "--mic" && mode != "--replay") return 2;
    const int threads = std::atoi(argv[3]);
    if (threads < 1 || threads > 32) return 2;
    _setmode(_fileno(stdin), _O_BINARY);
    std::cin.tie(nullptr);
    std::cout << "ARMED" << std::endl;
    return transcribe(argv[2], threads, mode == "--mic") ? 0 : 4;
} catch (const std::exception & e) {
    std::cerr << e.what() << std::endl;
    return 3;
}
