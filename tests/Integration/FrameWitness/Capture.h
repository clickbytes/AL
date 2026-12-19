#pragma once
#include <windows.h>
#include <d3d11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <array>
#include <cstdio>

namespace witness {
using namespace winrt;
using namespace winrt::Windows::Graphics;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Graphics::DirectX::Direct3D11;

class Capture {
    com_ptr<ID3D11Device> device;
    com_ptr<ID3D11DeviceContext> context;
    com_ptr<ID3D11Texture2D> staging;
    GraphicsCaptureItem item{nullptr};
    Direct3D11CaptureFramePool pool{nullptr};
    GraphicsCaptureSession session{nullptr};
    D3D11_BOX region{};
    int frames = 0;
    double dpiScale = 1;

    int decode(const unsigned* row, UINT width) const {
        auto color = [&](UINT x) {
            if (x >= width) return -1;
            unsigned rgb = row[x] & 0xFFFFFF;
            return rgb == 0xC50F1F ? 0 : rgb == 0x13A10E ? 1 : -1;
        };
        // Skip the label. Find the first red guard cell beyond the uncolored gap.
        UINT x = static_cast<UINT>(122 * dpiScale);
        while (x < width && color(x) != 0) ++x;
        if (x >= width) return -1;
        auto pair = [&](int number) { return color(x + static_cast<UINT>((number * 18 + 9) * dpiScale)); };
        if (pair(0) != 0 || pair(1) != 1) return -1;
        int marker = 0;
        for (int bit = 0; bit < 7; ++bit) {
            int value = pair(bit + 2);
            if (value < 0) return -1;
            marker |= value << bit;
        }
        return marker;
    }

    static bool owned(HWND hwnd, DWORD pid) {
        DWORD actual{};
        return GetWindowThreadProcessId(hwnd, &actual) && actual == pid;
    }

public:
    Capture(HWND hwnd, DWORD child) {
        if (!GraphicsCaptureSession::IsSupported() || !owned(hwnd, child)) throw hresult_access_denied();
        auto interop = get_activation_factory<GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
        check_hresult(interop->CreateForWindow(hwnd, guid_of<IGraphicsCaptureItem>(), put_abi(item)));
        if (!owned(hwnd, child)) throw hresult_access_denied();

        check_hresult(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
            D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION, device.put(),
            nullptr, context.put()));
        com_ptr<::IInspectable> bridge;
        check_hresult(CreateDirect3D11DeviceFromDXGIDevice(device.as<IDXGIDevice>().get(), bridge.put()));

        // Only a narrow strip in the fixture's third row crosses to the CPU.
        // Tolerate a small client/frame origin difference in non-client borders.
        auto size = item.Size();
        double scale = GetDpiForWindow(hwnd) / 96.0;
        RECT client{};
        check_bool(GetClientRect(hwnd, &client));
        UINT left = static_cast<UINT>(218 * scale);
        UINT top = static_cast<UINT>(166 * scale) + (std::max)(0L, size.Height - client.bottom - 12);
        dpiScale = scale;
        UINT width = static_cast<UINT>(334 * scale);
        UINT height = static_cast<UINT>(54 * scale);
        if (!width || !height || left + width > static_cast<UINT>(size.Width) ||
            top + height > static_cast<UINT>(size.Height)) throw hresult_invalid_argument();
        region = {left, top, 0, left + width, top + height, 1};
        D3D11_TEXTURE2D_DESC desc{};
        desc.Width = width;
        desc.Height = height;
        desc.MipLevels = desc.ArraySize = desc.SampleDesc.Count = 1;
        desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.Usage = D3D11_USAGE_STAGING;
        desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        check_hresult(device->CreateTexture2D(&desc, nullptr, staging.put()));

        pool = Direct3D11CaptureFramePool::CreateFreeThreaded(bridge.as<IDirect3DDevice>(),
            DirectXPixelFormat::B8G8R8A8UIntNormalized, 3, size);
        session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled(false);
        session.StartCapture();
    }

    bool next() {
        auto frame = pool.TryGetNextFrame();
        if (!frame) return false;
        auto time = frame.SystemRelativeTime().count();
        auto access = frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>();
        com_ptr<ID3D11Texture2D> texture;
        check_hresult(access->GetInterface(__uuidof(ID3D11Texture2D), texture.put_void()));
        auto size = frame.ContentSize();
        if (size.Width < static_cast<int>(region.right) || size.Height < static_cast<int>(region.bottom))
            throw hresult_invalid_argument();
        context->CopySubresourceRegion(staging.get(), 0, 0, 0, 0, texture.get(), 0, &region);
        D3D11_MAPPED_SUBRESOURCE map{};
        check_hresult(context->Map(staging.get(), 0, D3D11_MAP_READ, 0, &map));
        unsigned red = 0, green = 0;
        std::array<int, 128> bins{};
        for (UINT y = 0; y < region.bottom - region.top; ++y) {
            auto line = reinterpret_cast<const unsigned*>(
                static_cast<const BYTE*>(map.pData) + y * map.RowPitch);
            auto marker = decode(line, region.right - region.left);
            if (marker >= 0) ++bins[marker];
            for (UINT x = 0; x < static_cast<UINT>(76 * dpiScale); ++x) {
                unsigned rgb = line[x] & 0xFFFFFF;
                red += rgb == 0xC50F1F;
                green += rgb == 0x13A10E;
            }
        }
        context->Unmap(staging.get(), 0);
        auto best = std::max_element(bins.begin(), bins.end());
        int marker = *best >= 5 ? static_cast<int>(best - bins.begin()) : -1;
        std::printf("%d,%lld,%u,%u,%d\n", ++frames, static_cast<long long>(time), red, green, marker);
        return true;
    }

    ~Capture() {
        if (session) session.Close();
        if (pool) pool.Close();
    }
};
}
