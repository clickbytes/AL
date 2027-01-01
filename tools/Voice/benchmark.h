#pragma once
#include "recognizer.h"
#include <array>
#include <chrono>
#define NOMINMAX
#include <windows.h>

// Deterministic non-silent input exercises inference without opening a microphone.
// This measures compute cost, not the accuracy of speech recognition.
inline Samples probe_audio(size_t count) {
    Samples audio(count);
    unsigned value = 17;
    for (auto & sample : audio) {
        value = value * 1664525u + 1013904223u;
        sample = static_cast<int16_t>(static_cast<int>(value >> 19) - 4096);
    }
    return audio;
}

inline void warm_up(Recognizer & model, bool cuda) {
    model.decode(probe_audio(rate * (cuda ? 440 : 600) / 1000));
    if (!cuda) return;
    // Reject a silent ONNX Runtime provider fallback in this isolated worker.
    auto driver = GetModuleHandleW(L"nvcuda.dll");
    using Query = int (WINAPI *)(int, unsigned*, int*);
    auto state = driver ? reinterpret_cast<Query>(GetProcAddress(driver, "cuDevicePrimaryCtxGetState")) : nullptr;
    unsigned flags = 0;
    int active = 0;
    if (!GetModuleHandleW(L"onnxruntime_providers_cuda.dll") || !state ||
        state(0, &flags, &active) != 0 || !active)
        throw std::runtime_error("CUDA execution was not confirmed.");
}

inline long long benchmark(Recognizer & model) {
    const auto audio = probe_audio(rate * 3);
    std::array<long long, 3> times{};
    for (auto & value : times) {
        const auto start = std::chrono::steady_clock::now();
        model.decode(audio);
        value = std::chrono::duration_cast<std::chrono::microseconds>(std::chrono::steady_clock::now() - start).count();
    }
    std::sort(times.begin(), times.end());
    return times[1];
}
