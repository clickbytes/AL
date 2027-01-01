#include "recognizer.h"
#include "benchmark.h"
#include "session.h"
#include <array>
#include <cstdlib>
#include <fcntl.h>
#include <io.h>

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

// Read one byte without buffering a later Stop. A Stop byte wakes waveIn via PeekNamedPipe.
static int read_command() {
    unsigned char command;
    return _read(_fileno(stdin), &command, 1) == 1 ? command : -1;
}

int main(int argc, char ** argv) try {
    if (argc != 5 && argc != 6) return 2;
    const std::string mode(argv[1]);
    const std::string provider(argv[4]);
    if (provider != "cpu" && provider != "cuda") return 2;
    if (mode != "--mic" && mode != "--replay" && mode != "--benchmark") return 2;
    const int threads = std::atoi(argv[3]);
    if (threads < 1 || threads > 32) return 2;
    const bool cuda = provider == "cuda";
    // The CPU model, given when a recording that starts on the GPU may finish on the CPU.
    const std::string fallback = cuda && argc == 6 ? argv[5] : "";
    _setmode(_fileno(stdin), _O_BINARY);
    std::cin.tie(nullptr);
    std::unique_ptr<Recognizer> model;
    if (cuda || mode == "--benchmark") {
        // Validate CUDA before accepting a microphone command. A failed trial can safely retry on CPU.
        model = std::make_unique<Recognizer>(argv[2], threads, cuda);
        warm_up(*model, cuda);
        if (mode == "--benchmark") {
            std::cout << "BENCH " << provider << " " << benchmark(*model) << std::endl;
            return 0;
        }
    }
    Events events(std::cout);
    Session<Recognizer> session;
    session.load = [&] { return std::make_unique<Recognizer>(argv[2], threads, cuda); };
    if (!fallback.empty()) session.load_cpu = [&] { return std::make_unique<Recognizer>(fallback, threads, false); };
    session.command = read_command;
    session.capture = [&](Recording & recording) {
        return mode == "--mic" ? capture_microphone(recording, [&] { events.listening(); }) : read_pcm(recording);
    };
    session.give_up = [] { std::_Exit(5); };
    session.accelerated = cuda;
    session.send_samples = mode == "--mic";
    do {
        events.armed(provider);
        const auto outcome = transcribe(model, events, session);
        // A worker that left the GPU is not armed again: it is no longer what it was started as.
        if (outcome == Outcome::fell_back) return 0;
        if (outcome != Outcome::done) return 4;
    } while (mode == "--mic");
    return 0;
} catch (const std::exception & e) {
    std::cerr << e.what() << std::endl;
    return 3;
}
