#include "recording.h"
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <mmsystem.h>
#include <array>
#include <iostream>

namespace {
constexpr size_t buffers = 12;
struct Device {
    HANDLE event = CreateEventW(nullptr, FALSE, FALSE, nullptr);
    HWAVEIN input = nullptr;
    std::array<WAVEHDR, buffers> headers{};
    std::array<std::array<int16_t, rate / 25>, buffers> data{};

    ~Device() {
        if (input) {
            waveInReset(input);
            for (auto & h : headers)
                if (h.dwFlags & WHDR_PREPARED) waveInUnprepareHeader(input, &h, sizeof(h));
            waveInClose(input);
        }
        if (event) CloseHandle(event);
    }

    bool start() {
        WAVEFORMATEX format{ WAVE_FORMAT_PCM, 1, rate, 2 * rate, 2, 16, 0 };
        if (!event || waveInOpen(&input, WAVE_MAPPER, &format, reinterpret_cast<DWORD_PTR>(event),
                                  0, CALLBACK_EVENT) != MMSYSERR_NOERROR) return false;
        for (size_t i = 0; i < buffers; ++i) {
            auto & h = headers[i];
            h.lpData = reinterpret_cast<char *>(data[i].data());
            h.dwBufferLength = sizeof(data[i]);
            if (waveInPrepareHeader(input, &h, sizeof(h)) || waveInAddBuffer(input, &h, sizeof(h))) return false;
        }
        return waveInStart(input) == MMSYSERR_NOERROR;
    }
};
}

bool capture_microphone(Recording & recording) {
    Device device;
    auto control = GetStdHandle(STD_INPUT_HANDLE);
    if (GetFileType(control) != FILE_TYPE_PIPE || !device.start()) return false;
    std::cout << "LISTENING" << std::endl;
    size_t index = 0;
    const auto started = GetTickCount64();
    while (GetTickCount64() - started < 32000) {
        DWORD available = 0;
        if (!PeekNamedPipe(control, nullptr, 0, nullptr, &available, nullptr)) return false;
        // The desktop writes a byte to stop. Reset also returns the partially filled buffer.
        if (available && waveInReset(device.input)) return false;
        for (size_t n = 0; n < buffers; ++n) {
            auto & h = device.headers[index];
            if (!(h.dwFlags & WHDR_DONE)) break;
            if (!recording.append(device.data[index].data(), h.dwBytesRecorded / sizeof(int16_t))) return true;
            if (!available && waveInAddBuffer(device.input, &h, sizeof(h))) return false;
            index = (index + 1) % buffers;
        }
        if (available) return true;
        if (WaitForSingleObject(device.event, 20) == WAIT_FAILED) return false;
    }
    return false;
}
