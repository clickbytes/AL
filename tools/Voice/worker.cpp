#include "recognizer.h"
#include "benchmark.h"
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
static bool transcribe(std::unique_ptr<Recognizer>& model, const std::string & directory, int threads,
                       bool microphone, bool accelerated) {
    Recording recording(report_level, accelerated);
    bool captured = false; // Protected by output, alongside the event ordering.
    std::thread source([&] {
        // Opening the dialog can warm up the model. Only an explicit Record signal
        // can reach the microphone. Read one byte without buffering a later Stop.
        char command;
        // A Stop byte wakes waveIn via PeekNamedPipe. Consume it before the next request.
        do {
            if (_read(_fileno(stdin), &command, 1) != 1) {
                recording.finish(false);
                return;
            }
        } while (command == 1);
        if (command != 'R') {
            recording.finish(false);
            return;
        }
        const bool ok = microphone ? capture_microphone(recording) : read_pcm(recording);
        if (ok) {
            std::lock_guard lock(output);
            captured = true;
            std::cout << "CAPTURED" << std::endl;
        }
        recording.finish(ok);
    });
    Snapshot frame;
    size_t decoded = 0;
    std::string text;
    try {
        // Model initialization can take longer than the first word. Capture concurrently.
        if (!model) model = std::make_unique<Recognizer>(directory, threads, false);
        while (recording.take(frame)) {
            if (frame.audio.size() != decoded) text = model->decode(frame.audio);
            decoded = frame.audio.size();
            std::lock_guard lock(output);
            if (captured && !frame.final) continue;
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
    if (argc != 5) return 2;
    const std::string mode(argv[1]);
    const std::string provider(argv[4]);
    if (provider != "cpu" && provider != "cuda") return 2;
    if (mode != "--mic" && mode != "--replay" && mode != "--benchmark") return 2;
    const int threads = std::atoi(argv[3]);
    if (threads < 1 || threads > 32) return 2;
    _setmode(_fileno(stdin), _O_BINARY);
    std::cin.tie(nullptr);
    std::unique_ptr<Recognizer> model;
    if (provider == "cuda" || mode == "--benchmark") {
        // Validate CUDA before accepting a microphone command. A failed trial can safely retry on CPU.
        model = std::make_unique<Recognizer>(argv[2], threads, provider == "cuda");
        warm_up(*model, provider == "cuda");
        if (mode == "--benchmark") {
            std::cout << "BENCH " << provider << " " << benchmark(*model) << std::endl;
            return 0;
        }
    }
    do {
        std::cout << "ARMED " << provider << std::endl;
        if (!transcribe(model, argv[2], threads, mode == "--mic", provider == "cuda")) return 4;
    } while (mode == "--mic");
    return 0;
} catch (const std::exception & e) {
    std::cerr << e.what() << std::endl;
    return 3;
}
