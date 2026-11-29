#include <windows.h>
#include <dwmapi.h>
#include <d2d1effects.h>
#include <DispatcherQueue.h>
#include <windows.ui.composition.interop.h>
#include <windows.graphics.effects.interop.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Graphics.Effects.h>
#include <winrt/Windows.System.h>
#include <winrt/Windows.UI.Composition.h>
#include <winrt/Windows.UI.Composition.Desktop.h>
#include <memory>

namespace wgc = winrt::Windows::Graphics::Effects;
namespace wuc = winrt::Windows::UI::Composition;
namespace abiEffects = ABI::Windows::Graphics::Effects;

struct BlurEffect : winrt::implements<BlurEffect, wgc::IGraphicsEffect, wgc::IGraphicsEffectSource, abiEffects::IGraphicsEffectD2D1Interop>
{
    wgc::IGraphicsEffectSource source{ nullptr };
    winrt::hstring name{ L"Blur" };
    winrt::hstring Name() const { return name; }
    void Name(winrt::hstring const& value) { name = value; }
    HRESULT __stdcall GetEffectId(GUID* value) noexcept override { *value = CLSID_D2D1GaussianBlur; return S_OK; }
    HRESULT __stdcall GetNamedPropertyMapping(LPCWSTR property, UINT* index, abiEffects::GRAPHICS_EFFECT_PROPERTY_MAPPING* mapping) noexcept override
    {
        if (wcscmp(property, L"Amount") != 0) return E_INVALIDARG;
        *index = 0; *mapping = abiEffects::GRAPHICS_EFFECT_PROPERTY_MAPPING_DIRECT; return S_OK;
    }
    HRESULT __stdcall GetPropertyCount(UINT* count) noexcept override { *count = 3; return S_OK; }
    HRESULT __stdcall GetProperty(UINT index, ABI::Windows::Foundation::IPropertyValue** value) noexcept override
    {
        try
        {
            winrt::Windows::Foundation::IInspectable property{ nullptr };
            if (index == 0) property = winrt::Windows::Foundation::PropertyValue::CreateSingle(18.0f);
            else if (index == 1) property = winrt::Windows::Foundation::PropertyValue::CreateUInt32(1);
            else if (index == 2) property = winrt::Windows::Foundation::PropertyValue::CreateUInt32(1);
            else return E_INVALIDARG;
            return property.as<ABI::Windows::Foundation::IPropertyValue>().copy_to(value), S_OK;
        }
        catch (...) { return winrt::to_hresult(); }
    }
    HRESULT __stdcall GetSourceCount(UINT* count) noexcept override { *count = 1; return S_OK; }
    HRESULT __stdcall GetSource(UINT index, abiEffects::IGraphicsEffectSource** value) noexcept override
    {
        if (index != 0) return E_INVALIDARG;
        return source.as<abiEffects::IGraphicsEffectSource>().copy_to(value), S_OK;
    }
};

static LRESULT CALLBACK BackdropProc(HWND window, UINT message, WPARAM wp, LPARAM lp)
{
    if (message == WM_NCHITTEST) return HTTRANSPARENT;
    if (message == WM_MOUSEACTIVATE) return MA_NOACTIVATE;
    return DefWindowProc(window, message, wp, lp);
}

struct Glass
{
    HWND main{}, window{};
    winrt::Windows::System::DispatcherQueueController queue{ nullptr };
    wuc::Compositor compositor{ nullptr };
    winrt::Windows::UI::Composition::Desktop::DesktopWindowTarget target{ nullptr };
    wuc::ContainerVisual root{ nullptr };
    wuc::SpriteVisual blur{ nullptr }, tint{ nullptr };
    wuc::CompositionEffectBrush brush{ nullptr };
    wuc::CompositionRoundedRectangleGeometry geometry{ nullptr };

    explicit Glass(HWND mainWindow) : main(mainWindow)
    {
        if (!winrt::Windows::System::DispatcherQueue::GetForCurrentThread())
        {
            DispatcherQueueOptions options{ sizeof(options), DQTYPE_THREAD_CURRENT, DQTAT_COM_STA };
            winrt::check_hresult(CreateDispatcherQueueController(options, reinterpret_cast<ABI::Windows::System::IDispatcherQueueController**>(winrt::put_abi(queue))));
        }
        WNDCLASSW cls{}; cls.hInstance = GetModuleHandle(nullptr); cls.lpfnWndProc = BackdropProc; cls.lpszClassName = L"ApexDockGlassBackdrop";
        RegisterClassW(&cls);
        window = CreateWindowExW(WS_EX_NOREDIRECTIONBITMAP | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT,
            cls.lpszClassName, L"APEX Dock Glass", WS_POPUP, 0, 0, 1, 1, GetWindow(main, GW_OWNER), nullptr, cls.hInstance, nullptr);
        if (!window) winrt::throw_last_error();
        BOOL enable = TRUE;
        DwmSetWindowAttribute(window, DWMWA_USE_HOSTBACKDROPBRUSH, &enable, sizeof(enable));
        DWM_WINDOW_CORNER_PREFERENCE corner = DWMWCP_DONOTROUND;
        DwmSetWindowAttribute(window, DWMWA_WINDOW_CORNER_PREFERENCE, &corner, sizeof(corner));
        compositor = wuc::Compositor();
        auto interop = compositor.as<ABI::Windows::UI::Composition::Desktop::ICompositorDesktopInterop>();
        winrt::check_hresult(interop->CreateDesktopWindowTarget(window, FALSE,
            reinterpret_cast<ABI::Windows::UI::Composition::Desktop::IDesktopWindowTarget**>(winrt::put_abi(target))));
        root = compositor.CreateContainerVisual();
        target.Root(root);
        auto effect = winrt::make_self<BlurEffect>();
        effect->source = wuc::CompositionEffectSourceParameter(L"background");
        auto factory = compositor.CreateEffectFactory(effect.as<wgc::IGraphicsEffect>(), { L"Blur.Amount" });
        brush = factory.CreateBrush();
        brush.SetSourceParameter(L"background", compositor.CreateHostBackdropBrush());
        blur = compositor.CreateSpriteVisual(); blur.Brush(brush);
        tint = compositor.CreateSpriteVisual();
        tint.Brush(compositor.CreateColorBrush(winrt::Windows::UI::Color{ 255, 24, 33, 47 }));
        root.Children().InsertAtTop(blur); root.Children().InsertAtTop(tint);
        geometry = compositor.CreateRoundedRectangleGeometry();
        root.Clip(compositor.CreateGeometricClip(geometry));
    }

    void Update(int x, int y, int width, int height, float scale, float transparency, float amount, bool enabled, unsigned int color)
    {
        auto size = winrt::Windows::Foundation::Numerics::float2{ static_cast<float>(width), static_cast<float>(height) };
        root.Size(size); blur.Size(size); tint.Size(size); geometry.Size(size);
        geometry.CornerRadius({ 24.0f * scale, 24.0f * scale });
        brush.Properties().InsertScalar(L"Blur.Amount", amount * scale);
        // The unblurred desktop is the other part of the blend, so blur zero is truly clear.
        blur.Opacity(enabled && amount > 0 ? 1.0f : 0.0f);
        tint.Opacity(enabled ? 1.0f - transparency : 1.0f);
        tint.Brush().as<wuc::CompositionColorBrush>().Color(winrt::Windows::UI::Color{255, static_cast<BYTE>(color >> 16), static_cast<BYTE>(color >> 8), static_cast<BYTE>(color)});
        SetWindowLongPtr(window, GWLP_HWNDPARENT, reinterpret_cast<LONG_PTR>(GetWindow(main, GW_OWNER)));
        bool topmost = (GetWindowLongPtr(main, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
        SetWindowPos(window, topmost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        SetWindowPos(window, main, x, y, width, height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    ~Glass()
    {
        try { if (target) { target.Root(nullptr); target.Close(); } } catch (...) { }
        if (window) DestroyWindow(window);
    }
};

extern "C" __declspec(dllexport) HRESULT GlassCreate(HWND main, void** result) noexcept
{
    try { *result = new Glass(main); return S_OK; } catch (...) { *result = nullptr; return winrt::to_hresult(); }
}
extern "C" __declspec(dllexport) HRESULT GlassUpdate(void* instance, int x, int y, int width, int height, float scale, float transparency, float amount, BOOL enabled, unsigned int color) noexcept
{
    try { static_cast<Glass*>(instance)->Update(x, y, width, height, scale, transparency, amount, enabled != FALSE, color); return S_OK; } catch (...) { return winrt::to_hresult(); }
}
extern "C" __declspec(dllexport) void GlassDestroy(void* instance) noexcept { delete static_cast<Glass*>(instance); }
