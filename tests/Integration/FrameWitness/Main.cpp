#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <algorithm>
#include <filesystem>
#include <string>
#include "Capture.h"

namespace fs = std::filesystem;

struct Search {
    DWORD pid;
    HWND hwnd;
};

BOOL CALLBACK match_child(HWND window, LPARAM parameter) {
    auto& search = *reinterpret_cast<Search*>(parameter);
    DWORD actual{};
    GetWindowThreadProcessId(window, &actual);
    if (actual == search.pid && IsWindowVisible(window)) {
        RECT client{};
        if (GetClientRect(window, &client) && client.right >= 600 && client.bottom >= 340) {
            search.hwnd = window;
            return FALSE;
        }
    }
    return TRUE;
}

int wmain(int argc, wchar_t** argv) {
    if (argc != 2 || !GetEnvironmentVariableW(L"AL_SESSION_INSTANCE", nullptr, 0) ||
        !fs::exists("TerminalFixture.exe") || !fs::exists("AL.SessionProbe.exe") ||
        !fs::exists("AL.SessionHost.exe") || !fs::exists("session.images")) return 2;
    fs::path report = fs::absolute(argv[1]);
    if (report.extension() != ".json" || fs::exists(report) ||
        report.native().find(L'"') != std::wstring::npos) return 2;
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    winrt::init_apartment();
    auto exe = fs::absolute("AL.Desktop.exe");
    std::wstring command = L"\"AL.Desktop.exe\" --perf echo \"" + report.native() + L"\"";
    STARTUPINFOW startup{};
    startup.cb = sizeof(startup);
    PROCESS_INFORMATION process{};
    if (!CreateProcessW(exe.c_str(), command.data(), nullptr, nullptr, FALSE, 0, nullptr,
        nullptr, &startup, &process)) return 3;
    CloseHandle(process.hThread);
    int status = 0;
    try {
        Search search{process.dwProcessId, nullptr};
        auto start = GetTickCount64();
        while (GetTickCount64() - start < 8000 && !search.hwnd &&
            WaitForSingleObject(process.hProcess, 15) == WAIT_TIMEOUT)
            EnumWindows(match_child, reinterpret_cast<LPARAM>(&search));
        if (!search.hwnd || WaitForSingleObject(process.hProcess, 0) != WAIT_TIMEOUT) {
            std::fprintf(stderr, "test window not found\n");
            throw winrt::hresult_invalid_argument();
        }
        wchar_t instance[48]{};
        DWORD length = GetEnvironmentVariableW(L"AL_SESSION_INSTANCE", instance, 48);
        if (!length || length >= 48) throw winrt::hresult_invalid_argument();
        std::printf("identity,%lu,%ls\n", process.dwProcessId, instance);
        std::puts("frame,qpc100ns,red,green,marker");
        witness::Capture capture(search.hwnd, process.dwProcessId);
        while (WaitForSingleObject(process.hProcess, 0) == WAIT_TIMEOUT && GetTickCount64() - start < 55000) {
            if (!capture.next()) WaitForSingleObject(process.hProcess, 4);
        }
    }
    catch (winrt::hresult_error const& error) {
        std::fprintf(stderr, "capture HRESULT %08X\n", static_cast<unsigned>(error.code().value));
        status = 4;
    }
    DWORD code{};
    if (WaitForSingleObject(process.hProcess, 15000) != WAIT_OBJECT_0) {
        TerminateProcess(process.hProcess, 5);
        WaitForSingleObject(process.hProcess, 5000);
        status = 5;
    }
    if (!GetExitCodeProcess(process.hProcess, &code) || code != 0) status = 6;
    CloseHandle(process.hProcess);
    return status;
}
