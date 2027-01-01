// The order of the events of a recording, with a substitute recognizer and microphone. No model and no device.
#include "session.h"
#include <chrono>
#include <condition_variable>
#include <stdexcept>
#include <streambuf>

namespace {
// Its words name it, so a check sees which recognizer spoke.
struct Model {
    std::string name;
    bool out_of_memory = false;
    std::string decode(const Samples &) const {
        if (out_of_memory) throw std::runtime_error("substitute out of memory");
        return name;
    }
};

// Collects the lines of the protocol, so that the substitute microphone can wait for one of them.
class Lines : public std::streambuf {
    std::mutex guard;
    std::condition_variable added;
    std::vector<std::string> lines;
    std::string line;

    int overflow(int ch) override {
        if (ch != '\n') {
            line += static_cast<char>(ch);
            return ch;
        }
        std::lock_guard lock(guard);
        lines.push_back(line);
        line.clear();
        added.notify_all();
        return ch;
    }

public:
    bool wait(const std::string & start) {
        std::unique_lock lock(guard);
        return added.wait_for(lock, std::chrono::seconds(5), [&] {
            return std::any_of(lines.begin(), lines.end(),
                [&](const std::string & seen) { return seen.rfind(start, 0) == 0; });
        });
    }
    std::vector<std::string> all() {
        std::lock_guard lock(guard);
        return lines;
    }
};

struct Result {
    std::vector<std::string> lines;
    Outcome outcome;
    int given_up = 0;
    Samples spoken;

    size_t first(const std::string & start) const {
        size_t i = 0;
        while (i < lines.size() && lines[i].rfind(start, 0) != 0) ++i;
        return i;
    }
    size_t count(const std::string & start) const {
        return std::count_if(lines.begin(), lines.end(),
            [&](const std::string & line) { return line.rfind(start, 0) == 0; });
    }
};

// What the desktop would keep of the PCM lines that came before the line at `end`.
Samples received(const std::vector<std::string> & lines, size_t end) {
    const std::string digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    std::vector<unsigned char> bytes;
    for (size_t n = 0; n < end && n < lines.size(); ++n) {
        if (lines[n].rfind("PCM ", 0) != 0) continue;
        unsigned value = 0;
        int bits = 0;
        for (size_t i = 4; i < lines[n].size() && lines[n][i] != '='; ++i) {
            value = value << 6 | static_cast<unsigned>(digits.find(lines[n][i]));
            bits += 6;
            if (bits >= 8) {
                bits -= 8;
                bytes.push_back(static_cast<unsigned char>(value >> bits & 255));
            }
        }
    }
    Samples samples;
    for (size_t i = 0; i + 1 < bytes.size(); i += 2)
        samples.push_back(static_cast<int16_t>(bytes[i] | bytes[i + 1] << 8));
    return samples;
}

// Speaks in the blocks of the microphone until the recording takes no more.
void say(Recording & recording, Samples & spoken, size_t count) {
    Samples block(rate / 25);
    while (count) {
        const size_t size = std::min(block.size(), count);
        for (size_t i = 0; i < size; ++i) block[i] = static_cast<int16_t>((spoken.size() + i) % 3000 - 1500);
        const size_t room = limit - spoken.size();
        spoken.insert(spoken.end(), block.begin(), block.begin() + std::min(size, room));
        if (!recording.append(block.data(), size)) return;
        count -= size;
    }
}

Result run(bool out_of_memory, bool fallback,
           const std::function<bool(Recording &, Lines &, Samples &)> & microphone) {
    Lines buffer;
    std::ostream out(&buffer);
    Events events(out);
    Result result{};
    std::unique_ptr<Model> model;
    Session<Model> session;
    session.load = [&] { return std::make_unique<Model>(Model{"gpu", out_of_memory}); };
    if (fallback) session.load_cpu = [] { return std::make_unique<Model>(Model{"cpu"}); };
    // The Stop byte of an earlier recording is still there.
    std::vector<int> commands{1, 'R'};
    size_t next = 0;
    session.command = [&] { return next < commands.size() ? commands[next++] : -1; };
    session.capture = [&](Recording & recording) {
        events.listening();
        return microphone(recording, buffer, result.spoken);
    };
    session.give_up = [&] { ++result.given_up; };
    session.send_samples = true;
    result.outcome = transcribe(model, events, session);
    result.lines = buffer.all();
    return result;
}
}

int main() {
    const int16_t known[]{1, 2, 3};
    if (base64(known, 3) != "AQACAAMA" || base64(known, 1) != "AQA=" || base64(known, 2) != "AQACAA==") return 1;

    const auto normal = run(false, false, [](Recording & recording, Lines & lines, Samples & spoken) {
        say(recording, spoken, rate);
        const bool seen = lines.wait("PART ");
        say(recording, spoken, rate / 10);
        return seen;
    });
    const size_t released = normal.first("CAPTURED");
    if (normal.outcome != Outcome::done || normal.given_up || normal.first("LISTENING") != 0 ||
        normal.first("PART ") > released || released + 2 != normal.lines.size() ||
        normal.lines.back() != "FINAL " + std::to_string(rate + rate / 10) + " gpu") return 2;
    if (received(normal.lines, released) != normal.spoken) return 3;
    std::cout << "PASS listening, samples and previews before CAPTURED, then FINAL\n";

    const auto fallen = run(true, true, [](Recording & recording, Lines & lines, Samples & spoken) {
        say(recording, spoken, rate);
        const bool seen = lines.wait("FALLBACK cpu") && lines.wait("PART ");
        say(recording, spoken, rate);
        return seen;
    });
    if (fallen.outcome != Outcome::fell_back || fallen.given_up || fallen.count("FALLBACK cpu") != 1 ||
        fallen.first("FALLBACK cpu") > fallen.first("PART ") ||
        fallen.lines.back() != "FINAL " + std::to_string(2 * rate) + " cpu" ||
        received(fallen.lines, fallen.first("CAPTURED")) != fallen.spoken) return 4;
    std::cout << "PASS one FALLBACK to the CPU, the recording goes on and no sample is lost\n";

    const auto stuck = run(true, false, [](Recording & recording, Lines &, Samples & spoken) {
        say(recording, spoken, rate);
        return true;
    });
    if (stuck.outcome != Outcome::recognition_failed || stuck.given_up != 1 || stuck.count("FALLBACK") ||
        stuck.count("PART ") || stuck.count("FINAL ")) return 5;
    std::cout << "PASS no fallback without a CPU model\n";

    const auto unplugged = run(false, false, [](Recording & recording, Lines &, Samples & spoken) {
        say(recording, spoken, rate);
        return false;
    });
    if (unplugged.outcome != Outcome::capture_failed || unplugged.count("ERROR capture") != 1 ||
        unplugged.count("CAPTURED") || unplugged.count("FINAL ") ||
        received(unplugged.lines, unplugged.first("ERROR capture")) != unplugged.spoken) return 6;
    std::cout << "PASS a lost microphone is reported after its samples\n";

    const auto longest = run(false, false, [](Recording & recording, Lines &, Samples & spoken) {
        say(recording, spoken, limit + rate);
        return true;
    });
    if (longest.outcome != Outcome::done || longest.spoken.size() != limit ||
        received(longest.lines, longest.first("CAPTURED")) != longest.spoken ||
        longest.lines.back() != "FINAL " + std::to_string(limit) + " gpu") return 7;
    std::cout << "PASS the samples stop at the time limit\n";
}
