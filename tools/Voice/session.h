#pragma once
#include "recording.h"
#include <exception>
#include <iostream>
#include <memory>
#include <ostream>
#include <string>
#include <thread>

// The audio as text, so that it travels in the same lines as the other events.
inline std::string base64(const int16_t * data, size_t count) {
    static const char digits[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    const auto * bytes = reinterpret_cast<const unsigned char *>(data);
    const size_t size = count * sizeof(int16_t);
    std::string text;
    text.reserve((size + 2) / 3 * 4);
    for (size_t i = 0; i < size; i += 3) {
        const unsigned chunk = bytes[i] << 16 | (i + 1 < size ? bytes[i + 1] << 8 : 0) |
            (i + 2 < size ? bytes[i + 2] : 0);
        text += digits[chunk >> 18 & 63];
        text += digits[chunk >> 12 & 63];
        text += i + 1 < size ? digits[chunk >> 6 & 63] : '=';
        text += i + 2 < size ? digits[chunk & 63] : '=';
    }
    return text;
}

// The lines of the protocol. Capture and recognition report concurrently, so every line goes through one lock: a line
// stays whole, and no preview follows CAPTURED.
class Events {
    std::mutex guard;
    std::ostream & out;
    bool released = false;

    void write(const std::string & line) {
        std::lock_guard lock(guard);
        out << line << std::endl;
    }

public:
    explicit Events(std::ostream & stream) : out(stream) {}

    void armed(const std::string & provider) {
        std::lock_guard lock(guard);
        released = false;
        out << "ARMED " << provider << std::endl;
    }
    void listening() { write("LISTENING"); }
    void level(int percent) { write("LEVEL " + std::to_string(percent)); }
    void samples(const int16_t * data, size_t count) { write("PCM " + base64(data, count)); }
    void captured() {
        std::lock_guard lock(guard);
        released = true;
        out << "CAPTURED" << std::endl;
    }
    void capture_lost() { write("ERROR capture"); }
    void fallback() { write("FALLBACK cpu"); }
    // A preview that was decoded while the microphone was released is out of date.
    void text(bool final, size_t length, const std::string & words) {
        std::lock_guard lock(guard);
        if (released && !final) return;
        out << (final ? "FINAL " : "PART ") << length << " " << words << std::endl;
    }
};

// What a recording takes from the worker. The checks put substitutes here for the recognizer and the devices.
template <class Model>
struct Session {
    std::function<std::unique_ptr<Model>()> load;     // the model that the worker was started for
    std::function<std::unique_ptr<Model>()> load_cpu; // empty when the recording must not leave the GPU
    std::function<int()> command;                     // the next control byte, negative at the end of the input
    std::function<bool(Recording &)> capture;         // false when the audio could not be captured
    std::function<void()> give_up;                    // the recognizer cannot go on
    bool accelerated = false;
    bool send_samples = false;                        // only audio of a microphone goes back to the desktop
};

enum class Outcome { done, fell_back, capture_failed, recognition_failed };

// The same scheduling and decoder serve a microphone or a paced replay.
template <class Model>
Outcome transcribe(std::unique_ptr<Model> & model, Events & events, const Session<Model> & session) {
    std::function<void(const int16_t *, size_t)> copy;
    if (session.send_samples) copy = [&](const int16_t * data, size_t count) { events.samples(data, count); };
    Recording recording([&](int percent) { events.level(percent); }, session.accelerated, copy);
    std::thread source([&] {
        // Opening the dialog can warm up the model. Only an explicit Record signal can reach the microphone.
        // The Stop byte of the last recording is skipped.
        int command;
        do { command = session.command(); } while (command == 1);
        if (command != 'R') {
            recording.finish(false);
            return;
        }
        const bool ok = session.capture(recording);
        if (ok) events.captured();
        else events.capture_lost();
        recording.finish(ok);
    });
    Snapshot frame;
    size_t decoded = 0;
    std::string text;
    bool fell_back = false;
    const auto decode = [&](const Samples & audio) {
        try {
            return model->decode(audio);
        } catch (const std::exception & e) {
            // Out of GPU memory, for example: the CPU takes over once and the recording goes on.
            if (!session.load_cpu || fell_back) throw;
            std::cerr << e.what() << std::endl;
            model.reset();
            model = session.load_cpu();
            fell_back = true;
            events.fallback();
            return model->decode(audio);
        }
    };
    try {
        // Model initialization can take longer than the first word. Capture concurrently.
        if (!model) model = session.load();
        while (recording.take(frame)) {
            if (frame.audio.size() != decoded) text = decode(frame.audio);
            decoded = frame.audio.size();
            events.text(frame.final, decoded, text);
            if (frame.final) break;
        }
    } catch (const std::exception & e) {
        std::cerr << e.what() << std::endl;
        session.give_up(); // The worker ends here: its reader can still be waiting for input.
        source.join();
        return Outcome::recognition_failed;
    }
    source.join();
    if (!frame.final) return Outcome::capture_failed;
    return fell_back ? Outcome::fell_back : Outcome::done;
}
