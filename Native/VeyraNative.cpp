#include <windows.h>
#include <unordered_map>

namespace {
    std::unordered_map<HWND, LONG_PTR> originalStyles;
}

extern "C" __declspec(dllexport) int __stdcall VeyraSetClickThrough(HWND hwnd, int enabled)
{
    if (!IsWindow(hwnd)) return 0;

    LONG_PTR style = GetWindowLongPtrW(hwnd, GWL_EXSTYLE);
    if (enabled)
    {
        if (originalStyles.find(hwnd) == originalStyles.end())
            originalStyles.emplace(hwnd, style);
        style |= WS_EX_LAYERED | WS_EX_TRANSPARENT;
    }
    else
    {
        const auto it = originalStyles.find(hwnd);
        if (it != originalStyles.end())
        {
            style = it->second;
            originalStyles.erase(it);
        }
        else
        {
            style &= ~static_cast<LONG_PTR>(WS_EX_TRANSPARENT);
        }
    }

    SetLastError(0);
    SetWindowLongPtrW(hwnd, GWL_EXSTYLE, style);
    if (GetLastError() != 0) return 0;
    SetWindowPos(hwnd, nullptr, 0, 0, 0, 0,
        SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    return 1;
}

extern "C" __declspec(dllexport) int __stdcall VeyraSetTopmost(HWND hwnd, int enabled)
{
    if (!IsWindow(hwnd)) return 0;
    return SetWindowPos(hwnd, enabled ? HWND_TOPMOST : HWND_NOTOPMOST,
        0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE) ? 1 : 0;
}
