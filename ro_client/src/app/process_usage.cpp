#include "app/process_usage.hpp"

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
// after windows.h
#include <dxgi1_4.h>
#include <psapi.h>
#include <tlhelp32.h>
#include <wrl/client.h>
#endif

namespace client {

#ifdef _WIN32
namespace {

std::uint64_t gpu_bytes() {
    using Microsoft::WRL::ComPtr;
    // The adapters stay open: opening them each time takes some milliseconds.
    static const ComPtr<IDXGIFactory1> factory = [] {
        ComPtr<IDXGIFactory1> made;
        CreateDXGIFactory1(IID_PPV_ARGS(&made));
        return made;
    }();
    std::uint64_t sum = 0;
    ComPtr<IDXGIAdapter1> adapter;
    for (UINT i = 0; factory && factory->EnumAdapters1(i, adapter.ReleaseAndGetAddressOf()) == S_OK; ++i) {
        ComPtr<IDXGIAdapter3> budget;
        DXGI_QUERY_VIDEO_MEMORY_INFO info{};
        if (SUCCEEDED(adapter.As(&budget)) &&
            SUCCEEDED(budget->QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &info)))
            sum += info.CurrentUsage;
    }
    return sum;
}

unsigned thread_count() {
    const HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
    if (snapshot == INVALID_HANDLE_VALUE) return 0;
    unsigned count = 0;
    THREADENTRY32 entry{};
    entry.dwSize = sizeof entry;
    for (BOOL more = Thread32First(snapshot, &entry); more; more = Thread32Next(snapshot, &entry))
        count += entry.th32OwnerProcessID == GetCurrentProcessId();
    CloseHandle(snapshot);
    return count;
}

} // namespace

ProcessUsage process_usage() {
    ProcessUsage out;
    const HANDLE self = GetCurrentProcess();
    PROCESS_MEMORY_COUNTERS_EX memory{};
    if (GetProcessMemoryInfo(self, reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&memory), sizeof memory)) {
        out.private_bytes = memory.PrivateUsage;
        out.working_set = memory.WorkingSetSize;
    }
    DWORD handles = 0;
    if (GetProcessHandleCount(self, &handles)) out.handles = handles;
    out.gdi_objects = GetGuiResources(self, GR_GDIOBJECTS);
    out.user_objects = GetGuiResources(self, GR_USEROBJECTS);
    out.threads = thread_count();
    out.gpu_bytes = gpu_bytes();
    return out;
}
#else
ProcessUsage process_usage() { return {}; }
#endif

} // namespace client
