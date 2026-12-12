// Coreloom's in-game overlay (since 1.9.6): a small DLL Coreloom loads into a game, only when its overlay is set to
// draw inside games, the game is 64-bit DirectX 11 or 12, and it has no anti-cheat. It hooks the game's frame
// presentation (DXGI Present) and, just before each frame is shown, draws one picture into the frame: the overlay,
// which Coreloom renders and hands over through shared memory ("Local\CoreloomOverlay.<pid>"). Nothing else in the
// game is read or changed.
//
// Why: Coreloom's overlay used to be a window on top of the game. A window over a game makes Windows compose the
// game's frames with the desktop instead of showing them directly (independent flip), which costs frames; drawing
// inside the frame, as Steam's, Discord's and Afterburner's overlays do, doesn't.
//
// Safety: every drawing step runs under a structured exception handler; on any fault the DLL stops drawing for good in
// that process and reports it. The game's Direct3D 11 state is swapped out and back as one object
// (SwapDeviceContextState), so the game never sees a changed setting. Direct3D 12 work goes on the game's own direct
// queue with its own allocator, list and fence. The DLL never unloads (it pins itself), so no hook can be left pointing
// at freed code.
//
// Built with MSVC by build/overlay/build-overlay.ps1 (and, to check it compiles, with MinGW). MinHook (BSD 2-clause,
// native/overlay/minhook) does the hooking.

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11_1.h>
#include <d3d12.h>
#include <dxgi1_4.h>
#include <d3dcompiler.h>
#include <cstdint>
#include <cstring>
#include <cmath>
#include "minhook/include/MinHook.h"

#if defined(_MSC_VER)
#define CL_TRY __try
#define CL_EXCEPT __except (EXCEPTION_EXECUTE_HANDLER)
#define CL_EXCEPTION_CODE GetExceptionCode()
#else
// MinGW (used only to check the code compiles here) has no __try; the shipped DLL is built with MSVC.
#define CL_TRY if (true)
#define CL_EXCEPT else
#define CL_EXCEPTION_CODE 0u
#endif

namespace {

// ---- The shared memory Coreloom writes (keep in step with InGameOverlay.cs) ---------------------------------------

constexpr uint32_t Magic = 0x564F4C43;   // "CLOV"
constexpr uint32_t Version = 1;
constexpr uint32_t DllVersion = 1;
constexpr uint32_t HeaderSize = 128;
constexpr uint32_t MaxSide = 2048;

enum State : LONG { StateNone = 0, StateHooked = 1, StateDrawing = 2, StateFailed = 3, StateUnsupported = 4 };

#pragma pack(push, 4)
struct Shared {
    uint32_t magic;            // 0
    uint32_t version;          // 4
    volatile LONG sequence;    // 8   Coreloom: odd while it writes the picture, even when it's whole
    uint32_t visible;          // 12  Coreloom: 1 to draw
    uint32_t width;            // 16  the picture (premultiplied BGRA, rows of width × 4 bytes from offset 128)
    uint32_t height;           // 20
    uint32_t stride;           // 24
    int32_t anchor;            // 28  0..8: top left, top, top right, left, centre, right, bottom left, bottom, bottom right
    int32_t offsetX;           // 32  pixels in from the anchored edge
    int32_t offsetY;           // 36
    uint32_t reserved0[6];     // 40
    volatile LONG state;       // 64  the DLL: State
    uint32_t api;              // 68  11 or 12
    uint32_t backWidth;        // 72  the game's frame
    uint32_t backHeight;       // 76
    uint32_t backFormat;       // 80  DXGI_FORMAT
    volatile LONG framesDrawn; // 84
    uint32_t error;            // 88  the fault or HRESULT that stopped it
    uint32_t dllVersion;       // 92
    volatile LONG heartbeat;   // 96  GetTickCount() at the latest present
    uint32_t reserved1[7];     // 100
};
#pragma pack(pop)
static_assert(sizeof(Shared) == HeaderSize, "shared header layout");

HMODULE g_module = nullptr;
HANDLE g_mapping = nullptr;
Shared* g_shared = nullptr;
volatile LONG g_failed = 0;
volatile LONG g_hooked = 0;

void Report(State state, uint32_t error = 0) {
    if (g_shared) {
        if (error) g_shared->error = error;
        InterlockedExchange(&g_shared->state, state);
    }
}

void Fail(uint32_t error) {
    InterlockedExchange(&g_failed, 1);
    Report(StateFailed, error);
}

// The picture last copied from shared memory.
uint8_t* g_pixels = nullptr;
uint32_t g_width = 0, g_height = 0;
LONG g_copiedSequence = -1;
bool g_dirty = false;

// Copies the picture when Coreloom has written a new one (a sequence lock: never a half-written one).
bool Snapshot() {
    Shared* s = g_shared;
    if (!s || s->magic != Magic || s->version != Version) return false;
    LONG before = s->sequence;
    if (before & 1) return g_pixels != nullptr;             // being written: keep the last one
    if (before == g_copiedSequence) return g_pixels != nullptr;
    uint32_t w = s->width, h = s->height, stride = s->stride;
    if (w == 0 || h == 0 || w > MaxSide || h > MaxSide || stride < w * 4) return false;
    if (w != g_width || h != g_height || !g_pixels) {
        if (g_pixels) HeapFree(GetProcessHeap(), 0, g_pixels);
        g_pixels = static_cast<uint8_t*>(HeapAlloc(GetProcessHeap(), 0, static_cast<SIZE_T>(w) * h * 4));
        if (!g_pixels) { g_width = g_height = 0; return false; }
        g_width = w; g_height = h;
    }
    const uint8_t* src = reinterpret_cast<const uint8_t*>(s) + HeaderSize;
    for (uint32_t y = 0; y < h; ++y) memcpy(g_pixels + static_cast<size_t>(y) * w * 4, src + static_cast<size_t>(y) * stride, static_cast<size_t>(w) * 4);
    MemoryBarrier();
    if (s->sequence != before) return g_pixels != nullptr;  // written meanwhile: try again next frame
    g_copiedSequence = before;
    g_dirty = true;
    return true;
}

// Where the picture goes in a frame of backW × backH.
void Place(uint32_t backW, uint32_t backH, int& x, int& y) {
    int anchor = g_shared ? g_shared->anchor : 0;
    if (anchor < 0 || anchor > 8) anchor = 0;
    int col = anchor % 3, row = anchor / 3;
    int ox = g_shared ? g_shared->offsetX : 0, oy = g_shared ? g_shared->offsetY : 0;
    int w = static_cast<int>(g_width), h = static_cast<int>(g_height);
    x = col == 0 ? ox : col == 1 ? (static_cast<int>(backW) - w) / 2 + ox : static_cast<int>(backW) - w - ox;
    y = row == 0 ? oy : row == 1 ? (static_cast<int>(backH) - h) / 2 + oy : static_cast<int>(backH) - h - oy;
    if (x > static_cast<int>(backW) - w) x = static_cast<int>(backW) - w;
    if (y > static_cast<int>(backH) - h) y = static_cast<int>(backH) - h;
    if (x < 0) x = 0;
    if (y < 0) y = 0;
}

// How the picture's colors are written for the frame's format: as they are (8- and 10-bit), turned linear for an sRGB
// view, or linear and brighter for a 16-bit float (HDR scRGB) frame, where 1.0 is only 80 nits.
int ColorMode(DXGI_FORMAT format) {
    switch (format) {
    case DXGI_FORMAT_R8G8B8A8_UNORM_SRGB:
    case DXGI_FORMAT_B8G8R8A8_UNORM_SRGB:
        return 1;
    case DXGI_FORMAT_R16G16B16A16_FLOAT:
        return 2;
    default:
        return 0;
    }
}

const char* const ShaderSource = R"(
Texture2D picture : register(t0);
SamplerState pointClamp : register(s0);
struct Vertex { float4 position : SV_Position; float2 uv : TEXCOORD0; };
Vertex vs(uint id : SV_VertexID) {
    Vertex v;
    v.uv = float2(id & 1, id >> 1);
    v.position = float4(v.uv.x * 2 - 1, 1 - v.uv.y * 2, 0, 1);
    return v;
}
float4 ps(Vertex v) : SV_Target { return picture.Sample(pointClamp, v.uv); }
float4 linearize(float4 c, float scale) {
    float3 straight = c.a > 0 ? c.rgb / c.a : float3(0, 0, 0);
    return float4(pow(saturate(straight), 2.2) * scale * c.a, c.a);
}
float4 psSrgb(Vertex v) : SV_Target { return linearize(picture.Sample(pointClamp, v.uv), 1.0); }
float4 psHdr(Vertex v) : SV_Target { return linearize(picture.Sample(pointClamp, v.uv), 2.5); }
)";

typedef HRESULT(WINAPI* D3DCompileFn)(LPCVOID, SIZE_T, LPCSTR, const D3D_SHADER_MACRO*, ID3DInclude*, LPCSTR, LPCSTR, UINT, UINT, ID3DBlob**, ID3DBlob**);

ID3DBlob* Compile(const char* entry, const char* target) {
    static D3DCompileFn compile = nullptr;
    if (!compile) {
        HMODULE library = LoadLibraryW(L"d3dcompiler_47.dll");
        if (library) compile = reinterpret_cast<D3DCompileFn>(GetProcAddress(library, "D3DCompile"));
        if (!compile) return nullptr;
    }
    ID3DBlob* code = nullptr;
    ID3DBlob* errors = nullptr;
    HRESULT hr = compile(ShaderSource, strlen(ShaderSource), "coreloom-overlay", nullptr, nullptr, entry, target, D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &code, &errors);
    if (errors) errors->Release();
    return SUCCEEDED(hr) ? code : nullptr;
}

template <typename T> void SafeRelease(T*& p) { if (p) { p->Release(); p = nullptr; } }

// ---- Direct3D 11 ------------------------------------------------------------------------------------------------

struct D3D11Overlay {
    ID3D11Device* device = nullptr;
    ID3DDeviceContextState* state = nullptr;
    ID3D11VertexShader* vs = nullptr;
    ID3D11PixelShader* ps[3] = {};
    ID3D11SamplerState* sampler = nullptr;
    ID3D11BlendState* blend = nullptr;
    ID3D11RasterizerState* raster = nullptr;
    ID3D11DepthStencilState* depth = nullptr;
    ID3D11Texture2D* texture = nullptr;
    ID3D11ShaderResourceView* view = nullptr;
    uint32_t textureW = 0, textureH = 0;

    void Reset() {
        SafeRelease(view); SafeRelease(texture); SafeRelease(depth); SafeRelease(raster); SafeRelease(blend); SafeRelease(sampler);
        for (auto& p : ps) SafeRelease(p);
        SafeRelease(vs); SafeRelease(state); SafeRelease(device);
        textureW = textureH = 0;
    }

    bool Create(ID3D11Device* d) {
        Reset();
        ID3D11Device1* d1 = nullptr;
        if (FAILED(d->QueryInterface(__uuidof(ID3D11Device1), reinterpret_cast<void**>(&d1)))) return false;
        D3D_FEATURE_LEVEL level = d->GetFeatureLevel();
        UINT flags = (d->GetCreationFlags() & D3D11_CREATE_DEVICE_SINGLETHREADED) ? D3D11_1_CREATE_DEVICE_CONTEXT_STATE_SINGLETHREADED : 0;
        HRESULT hr = d1->CreateDeviceContextState(flags, &level, 1, D3D11_SDK_VERSION, __uuidof(ID3D11Device1), nullptr, &state);
        d1->Release();
        if (FAILED(hr)) return false;
        device = d;
        device->AddRef();

        ID3DBlob* code = Compile("vs", "vs_4_0");
        if (!code) return false;
        hr = device->CreateVertexShader(code->GetBufferPointer(), code->GetBufferSize(), nullptr, &vs);
        code->Release();
        if (FAILED(hr)) return false;
        const char* entries[3] = { "ps", "psSrgb", "psHdr" };
        for (int i = 0; i < 3; ++i) {
            code = Compile(entries[i], "ps_4_0");
            if (!code) return false;
            hr = device->CreatePixelShader(code->GetBufferPointer(), code->GetBufferSize(), nullptr, &ps[i]);
            code->Release();
            if (FAILED(hr)) return false;
        }

        D3D11_SAMPLER_DESC sd = {};
        sd.Filter = D3D11_FILTER_MIN_MAG_MIP_POINT;
        sd.AddressU = sd.AddressV = sd.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
        sd.MaxLOD = D3D11_FLOAT32_MAX;
        if (FAILED(device->CreateSamplerState(&sd, &sampler))) return false;

        D3D11_BLEND_DESC bd = {};
        bd.RenderTarget[0].BlendEnable = TRUE;
        bd.RenderTarget[0].SrcBlend = D3D11_BLEND_ONE;            // the picture is premultiplied
        bd.RenderTarget[0].DestBlend = D3D11_BLEND_INV_SRC_ALPHA;
        bd.RenderTarget[0].BlendOp = D3D11_BLEND_OP_ADD;
        bd.RenderTarget[0].SrcBlendAlpha = D3D11_BLEND_ZERO;      // keep the frame's own alpha
        bd.RenderTarget[0].DestBlendAlpha = D3D11_BLEND_ONE;
        bd.RenderTarget[0].BlendOpAlpha = D3D11_BLEND_OP_ADD;
        bd.RenderTarget[0].RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL;
        if (FAILED(device->CreateBlendState(&bd, &blend))) return false;

        D3D11_RASTERIZER_DESC rd = {};
        rd.FillMode = D3D11_FILL_SOLID;
        rd.CullMode = D3D11_CULL_NONE;
        rd.DepthClipEnable = TRUE;
        if (FAILED(device->CreateRasterizerState(&rd, &raster))) return false;

        D3D11_DEPTH_STENCIL_DESC dd = {};
        dd.DepthEnable = FALSE;
        dd.StencilEnable = FALSE;
        if (FAILED(device->CreateDepthStencilState(&dd, &depth))) return false;
        return true;
    }

    bool Upload(ID3D11DeviceContext* context) {
        if (!texture || textureW != g_width || textureH != g_height) {
            SafeRelease(view); SafeRelease(texture);
            D3D11_TEXTURE2D_DESC td = {};
            td.Width = g_width; td.Height = g_height; td.MipLevels = 1; td.ArraySize = 1;
            td.Format = DXGI_FORMAT_B8G8R8A8_UNORM; td.SampleDesc.Count = 1;
            td.Usage = D3D11_USAGE_DYNAMIC; td.BindFlags = D3D11_BIND_SHADER_RESOURCE; td.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
            if (FAILED(device->CreateTexture2D(&td, nullptr, &texture))) return false;
            if (FAILED(device->CreateShaderResourceView(texture, nullptr, &view))) return false;
            textureW = g_width; textureH = g_height;
            g_dirty = true;
        }
        if (!g_dirty) return true;
        D3D11_MAPPED_SUBRESOURCE mapped = {};
        if (FAILED(context->Map(texture, 0, D3D11_MAP_WRITE_DISCARD, 0, &mapped))) return false;
        for (uint32_t y = 0; y < g_height; ++y)
            memcpy(static_cast<uint8_t*>(mapped.pData) + static_cast<size_t>(y) * mapped.RowPitch, g_pixels + static_cast<size_t>(y) * g_width * 4, static_cast<size_t>(g_width) * 4);
        context->Unmap(texture, 0);
        g_dirty = false;
        return true;
    }

    void Draw(IDXGISwapChain* swapChain, ID3D11Device* d) {
        if (d != device && !Create(d)) { Reset(); Fail(0xC0DE0011); return; }
        ID3D11DeviceContext* context = nullptr;
        device->GetImmediateContext(&context);
        ID3D11DeviceContext1* context1 = nullptr;
        if (FAILED(context->QueryInterface(__uuidof(ID3D11DeviceContext1), reinterpret_cast<void**>(&context1)))) { context->Release(); return; }

        ID3D11Texture2D* back = nullptr;
        ID3D11RenderTargetView* target = nullptr;
        if (SUCCEEDED(swapChain->GetBuffer(0, __uuidof(ID3D11Texture2D), reinterpret_cast<void**>(&back)))) {
            D3D11_TEXTURE2D_DESC desc = {};
            back->GetDesc(&desc);
            if (g_shared) { g_shared->backWidth = desc.Width; g_shared->backHeight = desc.Height; g_shared->backFormat = desc.Format; g_shared->api = 11; }
            ID3DDeviceContextState* previous = nullptr;
            // Everything below happens in Coreloom's own pipeline state; the game's comes back whole afterwards.
            context1->SwapDeviceContextState(state, &previous);
            if (Upload(context) && SUCCEEDED(device->CreateRenderTargetView(back, nullptr, &target))) {
                int x = 0, y = 0;
                Place(desc.Width, desc.Height, x, y);
                D3D11_VIEWPORT viewport = { static_cast<float>(x), static_cast<float>(y), static_cast<float>(g_width), static_cast<float>(g_height), 0.0f, 1.0f };
                float factor[4] = { 0, 0, 0, 0 };
                context->OMSetRenderTargets(1, &target, nullptr);
                context->RSSetViewports(1, &viewport);
                context->RSSetState(raster);
                context->OMSetBlendState(blend, factor, 0xFFFFFFFF);
                context->OMSetDepthStencilState(depth, 0);
                context->IASetInputLayout(nullptr);
                context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
                context->VSSetShader(vs, nullptr, 0);
                context->PSSetShader(ps[ColorMode(desc.Format)], nullptr, 0);
                context->PSSetShaderResources(0, 1, &view);
                context->PSSetSamplers(0, 1, &sampler);
                context->Draw(4, 0);
                ID3D11RenderTargetView* none = nullptr;
                context->OMSetRenderTargets(1, &none, nullptr);
                InterlockedIncrement(&g_shared->framesDrawn);
                Report(StateDrawing);
            }
            context1->SwapDeviceContextState(previous, nullptr);
            SafeRelease(previous);
            SafeRelease(target);
            back->Release();
        }
        context1->Release();
        context->Release();
    }
} g11;

// ---- Direct3D 12 ------------------------------------------------------------------------------------------------

constexpr UINT Frames = 3;

typedef HRESULT(WINAPI* SerializeRootFn)(const D3D12_ROOT_SIGNATURE_DESC*, D3D_ROOT_SIGNATURE_VERSION, ID3DBlob**, ID3DBlob**);
typedef void(STDMETHODCALLTYPE* ExecuteFn)(ID3D12CommandQueue*, UINT, ID3D12CommandList* const*);
ExecuteFn g_execute = nullptr;

// The game's direct queues as they're used: the last one each thread submitted to (the one a frame is presented on
// is nearly always the queue submitted to just before Present on the same thread), and the last one of all.
thread_local ID3D12CommandQueue* t_lastQueue = nullptr;
ID3D12CommandQueue* volatile g_lastQueue = nullptr;

struct D3D12Overlay {
    ID3D12Device* device = nullptr;
    ID3D12CommandQueue* queue = nullptr;
    ID3D12DescriptorHeap* targets = nullptr;
    ID3D12DescriptorHeap* views = nullptr;
    ID3D12RootSignature* root = nullptr;
    ID3D12PipelineState* pipelines[8] = {};
    DXGI_FORMAT pipelineFormats[8] = {};
    ID3D12CommandAllocator* allocators[Frames] = {};
    ID3D12GraphicsCommandList* list = nullptr;
    ID3D12Fence* fence = nullptr;
    UINT64 fenceValues[Frames] = {};
    UINT64 nextValue = 0;
    UINT64 uploadValue = 0;
    HANDLE idle = nullptr;
    ID3D12Resource* texture = nullptr;
    ID3D12Resource* upload = nullptr;
    uint8_t* uploadData = nullptr;
    UINT uploadPitch = 0;
    uint32_t textureW = 0, textureH = 0;
    bool textureFilled = false;
    UINT frame = 0;
    // A game whose frames come through more than one queue (frame generation presenting from its own) would have
    // everything rebuilt for each: after a few switches in a short while, Coreloom stops drawing in it instead.
    DWORD switchesSince = 0;
    int switches = 0;
    ID3DBlob* vsCode = nullptr;
    ID3DBlob* psCode[3] = {};

    void WaitIdle() {
        if (fence && idle && fence->GetCompletedValue() < nextValue) {
            if (SUCCEEDED(fence->SetEventOnCompletion(nextValue, idle))) WaitForSingleObject(idle, 500);
        }
    }

    void Reset() {
        WaitIdle();
        SafeRelease(upload); uploadData = nullptr; SafeRelease(texture); textureFilled = false;
        SafeRelease(fence); SafeRelease(list);
        for (auto& a : allocators) SafeRelease(a);
        for (auto& p : pipelines) SafeRelease(p);
        SafeRelease(root); SafeRelease(views); SafeRelease(targets); SafeRelease(queue); SafeRelease(device);
        textureW = textureH = 0;
        for (auto& v : fenceValues) v = 0;
        nextValue = uploadValue = 0;
    }

    bool Create(ID3D12Device* d, ID3D12CommandQueue* q) {
        Reset();
        device = d; device->AddRef();
        queue = q; queue->AddRef();
        D3D12_DESCRIPTOR_HEAP_DESC hd = {};
        hd.Type = D3D12_DESCRIPTOR_HEAP_TYPE_RTV; hd.NumDescriptors = 1;
        if (FAILED(device->CreateDescriptorHeap(&hd, __uuidof(ID3D12DescriptorHeap), reinterpret_cast<void**>(&targets)))) return false;
        hd.Type = D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV; hd.Flags = D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE;
        if (FAILED(device->CreateDescriptorHeap(&hd, __uuidof(ID3D12DescriptorHeap), reinterpret_cast<void**>(&views)))) return false;

        D3D12_DESCRIPTOR_RANGE range = {};
        range.RangeType = D3D12_DESCRIPTOR_RANGE_TYPE_SRV; range.NumDescriptors = 1;
        D3D12_ROOT_PARAMETER parameter = {};
        parameter.ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
        parameter.DescriptorTable.NumDescriptorRanges = 1;
        parameter.DescriptorTable.pDescriptorRanges = &range;
        parameter.ShaderVisibility = D3D12_SHADER_VISIBILITY_PIXEL;
        D3D12_STATIC_SAMPLER_DESC sampler = {};
        sampler.Filter = D3D12_FILTER_MIN_MAG_MIP_POINT;
        sampler.AddressU = sampler.AddressV = sampler.AddressW = D3D12_TEXTURE_ADDRESS_MODE_CLAMP;
        sampler.MaxLOD = D3D12_FLOAT32_MAX;
        sampler.ShaderVisibility = D3D12_SHADER_VISIBILITY_PIXEL;
        D3D12_ROOT_SIGNATURE_DESC rd = {};
        rd.NumParameters = 1; rd.pParameters = &parameter; rd.NumStaticSamplers = 1; rd.pStaticSamplers = &sampler;
        HMODULE d3d12 = GetModuleHandleW(L"d3d12.dll");
        auto serialize = d3d12 ? reinterpret_cast<SerializeRootFn>(GetProcAddress(d3d12, "D3D12SerializeRootSignature")) : nullptr;
        ID3DBlob* blob = nullptr;
        if (!serialize || FAILED(serialize(&rd, D3D_ROOT_SIGNATURE_VERSION_1, &blob, nullptr))) return false;
        HRESULT hr = device->CreateRootSignature(0, blob->GetBufferPointer(), blob->GetBufferSize(), __uuidof(ID3D12RootSignature), reinterpret_cast<void**>(&root));
        blob->Release();
        if (FAILED(hr)) return false;

        if (!vsCode) vsCode = Compile("vs", "vs_5_0");
        const char* entries[3] = { "ps", "psSrgb", "psHdr" };
        for (int i = 0; i < 3; ++i) if (!psCode[i]) psCode[i] = Compile(entries[i], "ps_5_0");
        if (!vsCode || !psCode[0] || !psCode[1] || !psCode[2]) return false;

        for (auto& a : allocators)
            if (FAILED(device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, __uuidof(ID3D12CommandAllocator), reinterpret_cast<void**>(&a)))) return false;
        if (FAILED(device->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, allocators[0], nullptr, __uuidof(ID3D12GraphicsCommandList), reinterpret_cast<void**>(&list)))) return false;
        list->Close();
        if (FAILED(device->CreateFence(0, D3D12_FENCE_FLAG_NONE, __uuidof(ID3D12Fence), reinterpret_cast<void**>(&fence)))) return false;
        if (!idle) idle = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        return idle != nullptr;
    }

    ID3D12PipelineState* Pipeline(DXGI_FORMAT format) {
        for (int i = 0; i < 8; ++i) if (pipelines[i] && pipelineFormats[i] == format) return pipelines[i];
        D3D12_GRAPHICS_PIPELINE_STATE_DESC pd = {};
        pd.pRootSignature = root;
        pd.VS = { vsCode->GetBufferPointer(), vsCode->GetBufferSize() };
        ID3DBlob* ps = psCode[ColorMode(format)];
        pd.PS = { ps->GetBufferPointer(), ps->GetBufferSize() };
        auto& rt = pd.BlendState.RenderTarget[0];
        rt.BlendEnable = TRUE;
        rt.SrcBlend = D3D12_BLEND_ONE; rt.DestBlend = D3D12_BLEND_INV_SRC_ALPHA; rt.BlendOp = D3D12_BLEND_OP_ADD;
        rt.SrcBlendAlpha = D3D12_BLEND_ZERO; rt.DestBlendAlpha = D3D12_BLEND_ONE; rt.BlendOpAlpha = D3D12_BLEND_OP_ADD;
        rt.LogicOp = D3D12_LOGIC_OP_NOOP;
        rt.RenderTargetWriteMask = D3D12_COLOR_WRITE_ENABLE_ALL;
        pd.SampleMask = UINT_MAX;
        pd.RasterizerState.FillMode = D3D12_FILL_MODE_SOLID;
        pd.RasterizerState.CullMode = D3D12_CULL_MODE_NONE;
        pd.RasterizerState.DepthClipEnable = TRUE;
        pd.DepthStencilState.DepthEnable = FALSE;
        pd.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE;
        pd.NumRenderTargets = 1;
        pd.RTVFormats[0] = format;
        pd.SampleDesc.Count = 1;
        for (int i = 0; i < 8; ++i) {
            if (!pipelines[i]) {
                if (FAILED(device->CreateGraphicsPipelineState(&pd, __uuidof(ID3D12PipelineState), reinterpret_cast<void**>(&pipelines[i])))) return nullptr;
                pipelineFormats[i] = format;
                return pipelines[i];
            }
        }
        return nullptr;
    }

    // Puts the picture in the upload buffer (only once the GPU has finished copying the last one) and records its copy.
    bool Upload(ID3D12GraphicsCommandList* commands) {
        if (!texture || textureW != g_width || textureH != g_height) {
            WaitIdle();
            SafeRelease(upload); uploadData = nullptr; SafeRelease(texture); textureFilled = false;
            D3D12_HEAP_PROPERTIES heap = {};
            heap.Type = D3D12_HEAP_TYPE_DEFAULT;
            D3D12_RESOURCE_DESC td = {};
            td.Dimension = D3D12_RESOURCE_DIMENSION_TEXTURE2D; td.Width = g_width; td.Height = g_height; td.DepthOrArraySize = 1; td.MipLevels = 1;
            td.Format = DXGI_FORMAT_B8G8R8A8_UNORM; td.SampleDesc.Count = 1; td.Layout = D3D12_TEXTURE_LAYOUT_UNKNOWN;
            if (FAILED(device->CreateCommittedResource(&heap, D3D12_HEAP_FLAG_NONE, &td, D3D12_RESOURCE_STATE_COPY_DEST, nullptr, __uuidof(ID3D12Resource), reinterpret_cast<void**>(&texture)))) return false;
            uploadPitch = (g_width * 4 + D3D12_TEXTURE_DATA_PITCH_ALIGNMENT - 1) & ~(D3D12_TEXTURE_DATA_PITCH_ALIGNMENT - 1);
            heap.Type = D3D12_HEAP_TYPE_UPLOAD;
            D3D12_RESOURCE_DESC bd = {};
            bd.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER; bd.Width = static_cast<UINT64>(uploadPitch) * g_height; bd.Height = 1; bd.DepthOrArraySize = 1; bd.MipLevels = 1;
            bd.SampleDesc.Count = 1; bd.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
            if (FAILED(device->CreateCommittedResource(&heap, D3D12_HEAP_FLAG_NONE, &bd, D3D12_RESOURCE_STATE_GENERIC_READ, nullptr, __uuidof(ID3D12Resource), reinterpret_cast<void**>(&upload)))) return false;
            D3D12_RANGE none = { 0, 0 };
            if (FAILED(upload->Map(0, &none, reinterpret_cast<void**>(&uploadData)))) return false;
            D3D12_SHADER_RESOURCE_VIEW_DESC sd = {};
            sd.Format = DXGI_FORMAT_B8G8R8A8_UNORM; sd.ViewDimension = D3D12_SRV_DIMENSION_TEXTURE2D;
            sd.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING; sd.Texture2D.MipLevels = 1;
            device->CreateShaderResourceView(texture, &sd, views->GetCPUDescriptorHandleForHeapStart());
            textureW = g_width; textureH = g_height;
            g_dirty = true;
        }
        if (!g_dirty) return textureFilled;
        if (fence->GetCompletedValue() < uploadValue) return textureFilled; // the last copy is still reading the buffer
        for (uint32_t y = 0; y < g_height; ++y)
            memcpy(uploadData + static_cast<size_t>(y) * uploadPitch, g_pixels + static_cast<size_t>(y) * g_width * 4, static_cast<size_t>(g_width) * 4);
        D3D12_RESOURCE_BARRIER barrier = {};
        barrier.Type = D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
        barrier.Transition.pResource = texture;
        barrier.Transition.Subresource = D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
        if (textureFilled) {
            barrier.Transition.StateBefore = D3D12_RESOURCE_STATE_PIXEL_SHADER_RESOURCE;
            barrier.Transition.StateAfter = D3D12_RESOURCE_STATE_COPY_DEST;
            commands->ResourceBarrier(1, &barrier);
        }
        D3D12_TEXTURE_COPY_LOCATION to = {};
        to.pResource = texture; to.Type = D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX; to.SubresourceIndex = 0;
        D3D12_TEXTURE_COPY_LOCATION from = {};
        from.pResource = upload; from.Type = D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
        from.PlacedFootprint.Footprint.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        from.PlacedFootprint.Footprint.Width = g_width; from.PlacedFootprint.Footprint.Height = g_height; from.PlacedFootprint.Footprint.Depth = 1;
        from.PlacedFootprint.Footprint.RowPitch = uploadPitch;
        commands->CopyTextureRegion(&to, 0, 0, 0, &from, nullptr);
        barrier.Transition.StateBefore = D3D12_RESOURCE_STATE_COPY_DEST;
        barrier.Transition.StateAfter = D3D12_RESOURCE_STATE_PIXEL_SHADER_RESOURCE;
        commands->ResourceBarrier(1, &barrier);
        textureFilled = true;
        g_dirty = false;
        uploadValue = nextValue + 1; // this frame's fence value
        return true;
    }

    void Draw(IDXGISwapChain* swapChain, ID3D12Device* d) {
        ID3D12CommandQueue* q = t_lastQueue ? t_lastQueue : g_lastQueue;
        if (!q) return; // no work submitted yet: nothing to draw with
        ID3D12Device* queueDevice = nullptr;
        if (FAILED(q->GetDevice(__uuidof(ID3D12Device), reinterpret_cast<void**>(&queueDevice)))) return;
        bool same = queueDevice == d;
        queueDevice->Release();
        if (!same) return;
        if (queue && q != queue && d == device) {
            DWORD now = GetTickCount();
            if (now - switchesSince > 2000) { switchesSince = now; switches = 0; }
            if (++switches > 3) { Reset(); Fail(0xC0DE0014); return; }
        }
        if ((d != device || q != queue) && !Create(d, q)) { Reset(); Fail(0xC0DE0012); return; }

        IDXGISwapChain3* swapChain3 = nullptr;
        if (FAILED(swapChain->QueryInterface(__uuidof(IDXGISwapChain3), reinterpret_cast<void**>(&swapChain3)))) return;
        UINT index = swapChain3->GetCurrentBackBufferIndex();
        ID3D12Resource* back = nullptr;
        HRESULT hr = swapChain3->GetBuffer(index, __uuidof(ID3D12Resource), reinterpret_cast<void**>(&back));
        swapChain3->Release();
        if (FAILED(hr)) return;

        UINT slot = frame % Frames;
        if (fence->GetCompletedValue() < fenceValues[slot]) { back->Release(); return; } // the GPU is behind: skip a frame, never wait
        D3D12_RESOURCE_DESC desc = back->GetDesc();
        if (g_shared) { g_shared->backWidth = static_cast<uint32_t>(desc.Width); g_shared->backHeight = desc.Height; g_shared->backFormat = desc.Format; g_shared->api = 12; }
        ID3D12PipelineState* pipeline = Pipeline(desc.Format);
        if (!pipeline) { back->Release(); Fail(0xC0DE0013); return; }

        allocators[slot]->Reset();
        list->Reset(allocators[slot], pipeline);
        if (!Upload(list)) { list->Close(); back->Release(); return; }

        D3D12_RESOURCE_BARRIER barrier = {};
        barrier.Type = D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
        barrier.Transition.pResource = back;
        barrier.Transition.Subresource = D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
        barrier.Transition.StateBefore = D3D12_RESOURCE_STATE_PRESENT;
        barrier.Transition.StateAfter = D3D12_RESOURCE_STATE_RENDER_TARGET;
        list->ResourceBarrier(1, &barrier);

        D3D12_CPU_DESCRIPTOR_HANDLE target = targets->GetCPUDescriptorHandleForHeapStart();
        device->CreateRenderTargetView(back, nullptr, target);
        int x = 0, y = 0;
        Place(static_cast<uint32_t>(desc.Width), desc.Height, x, y);
        D3D12_VIEWPORT viewport = { static_cast<float>(x), static_cast<float>(y), static_cast<float>(g_width), static_cast<float>(g_height), 0.0f, 1.0f };
        D3D12_RECT scissor = { x, y, x + static_cast<LONG>(g_width), y + static_cast<LONG>(g_height) };
        list->OMSetRenderTargets(1, &target, FALSE, nullptr);
        list->RSSetViewports(1, &viewport);
        list->RSSetScissorRects(1, &scissor);
        list->SetGraphicsRootSignature(root);
        list->SetDescriptorHeaps(1, &views);
        list->SetGraphicsRootDescriptorTable(0, views->GetGPUDescriptorHandleForHeapStart());
        list->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        list->DrawInstanced(4, 1, 0, 0);

        barrier.Transition.StateBefore = D3D12_RESOURCE_STATE_RENDER_TARGET;
        barrier.Transition.StateAfter = D3D12_RESOURCE_STATE_PRESENT;
        list->ResourceBarrier(1, &barrier);
        if (SUCCEEDED(list->Close())) {
            ID3D12CommandList* lists[] = { list };
            g_execute(queue, 1, lists); // the original: not seen by Coreloom's own hook
            fenceValues[slot] = ++nextValue;
            queue->Signal(fence, nextValue);
            ++frame;
            InterlockedIncrement(&g_shared->framesDrawn);
            Report(StateDrawing);
        }
        back->Release();
    }
} g12;

// ---- The hooks --------------------------------------------------------------------------------------------------

// DXGI may present Direct3D 11 (bitblt or flip model) and Direct3D 12 swap chains through different functions, so
// each distinct Present, Present1, ResizeBuffers and ResizeBuffers1 found is hooked in a slot of its own.
typedef HRESULT(STDMETHODCALLTYPE* PresentFn)(IDXGISwapChain*, UINT, UINT);
typedef HRESULT(STDMETHODCALLTYPE* Present1Fn)(IDXGISwapChain1*, UINT, UINT, const DXGI_PRESENT_PARAMETERS*);
typedef HRESULT(STDMETHODCALLTYPE* ResizeFn)(IDXGISwapChain*, UINT, UINT, UINT, DXGI_FORMAT, UINT);
typedef HRESULT(STDMETHODCALLTYPE* Resize1Fn)(IDXGISwapChain3*, UINT, UINT, UINT, DXGI_FORMAT, UINT, const UINT*, IUnknown* const*);
constexpr int Slots = 3;
PresentFn g_present[Slots] = {};
Present1Fn g_present1[Slots] = {};
ResizeFn g_resize[Slots] = {};
Resize1Fn g_resize1[Slots] = {};
void* g_presentTargets[Slots] = {};
void* g_present1Targets[Slots] = {};
void* g_resizeTargets[Slots] = {};
void* g_resize1Targets[Slots] = {};
thread_local int t_depth = 0;
CRITICAL_SECTION g_lock;

// Frames too small to be a game's (a launcher, a video in a corner) are left alone.
bool IsGameFrame(IDXGISwapChain* swapChain) {
    DXGI_SWAP_CHAIN_DESC desc = {};
    if (FAILED(swapChain->GetDesc(&desc))) return false;
    return desc.BufferDesc.Width >= 320 && desc.BufferDesc.Height >= 240 && desc.OutputWindow && IsWindowVisible(desc.OutputWindow);
}

void DrawInto(IDXGISwapChain* swapChain) {
    if (!g_shared) return;
    InterlockedExchange(&g_shared->heartbeat, static_cast<LONG>(GetTickCount()));
    if (!g_shared->visible || !Snapshot() || !IsGameFrame(swapChain)) return;
    ID3D12Device* d12 = nullptr;
    if (SUCCEEDED(swapChain->GetDevice(__uuidof(ID3D12Device), reinterpret_cast<void**>(&d12)))) {
        g12.Draw(swapChain, d12);
        d12->Release();
        return;
    }
    ID3D11Device* d11 = nullptr;
    if (SUCCEEDED(swapChain->GetDevice(__uuidof(ID3D11Device), reinterpret_cast<void**>(&d11)))) {
        g11.Draw(swapChain, d11);
        d11->Release();
        return;
    }
    Report(StateUnsupported);
}

// The drawing, behind a fault barrier: one fault and this process gets no more drawing from Coreloom.
void SafeDraw(IDXGISwapChain* swapChain) {
    if (g_failed || t_depth > 0) return;
    ++t_depth;
    EnterCriticalSection(&g_lock);
    CL_TRY {
        DrawInto(swapChain);
    }
    CL_EXCEPT {
        Fail(CL_EXCEPTION_CODE);
    }
    LeaveCriticalSection(&g_lock);
    --t_depth;
}

template <int N> HRESULT STDMETHODCALLTYPE HookPresent(IDXGISwapChain* swapChain, UINT sync, UINT flags) {
    if (!(flags & DXGI_PRESENT_TEST)) SafeDraw(swapChain);
    ++t_depth; // Present may call Present1 inside DXGI: draw once
    HRESULT hr = g_present[N](swapChain, sync, flags);
    --t_depth;
    return hr;
}

template <int N> HRESULT STDMETHODCALLTYPE HookPresent1(IDXGISwapChain1* swapChain, UINT sync, UINT flags, const DXGI_PRESENT_PARAMETERS* parameters) {
    if (!(flags & DXGI_PRESENT_TEST)) SafeDraw(swapChain);
    ++t_depth;
    HRESULT hr = g_present1[N](swapChain, sync, flags, parameters);
    --t_depth;
    return hr;
}

// Before the game resizes its frames, Coreloom's own Direct3D 12 work on them must be done.
void BeforeResize() {
    if (!g_hooked) return;
    EnterCriticalSection(&g_lock);
    CL_TRY {
        g12.WaitIdle();
    }
    CL_EXCEPT {
    }
    LeaveCriticalSection(&g_lock);
}

template <int N> HRESULT STDMETHODCALLTYPE HookResize(IDXGISwapChain* swapChain, UINT count, UINT width, UINT height, DXGI_FORMAT format, UINT flags) {
    BeforeResize();
    return g_resize[N](swapChain, count, width, height, format, flags);
}

template <int N> HRESULT STDMETHODCALLTYPE HookResize1(IDXGISwapChain3* swapChain, UINT count, UINT width, UINT height, DXGI_FORMAT format, UINT flags, const UINT* masks, IUnknown* const* queues) {
    BeforeResize();
    return g_resize1[N](swapChain, count, width, height, format, flags, masks, queues);
}

void STDMETHODCALLTYPE HookExecute(ID3D12CommandQueue* queue, UINT count, ID3D12CommandList* const* lists) {
    CL_TRY {
        if (queue->GetDesc().Type == D3D12_COMMAND_LIST_TYPE_DIRECT) {
            t_lastQueue = queue;
            g_lastQueue = queue;
        }
    }
    CL_EXCEPT {
    }
    g_execute(queue, count, lists);
}

// ---- Finding the functions to hook ------------------------------------------------------------------------------

typedef HRESULT(WINAPI* CreateDeviceFn)(IDXGIAdapter*, D3D_DRIVER_TYPE, HMODULE, UINT, const D3D_FEATURE_LEVEL*, UINT, UINT, ID3D11Device**, D3D_FEATURE_LEVEL*, ID3D11DeviceContext**);
typedef HRESULT(WINAPI* CreateDevice12Fn)(IUnknown*, D3D_FEATURE_LEVEL, REFIID, void**);
typedef HRESULT(WINAPI* CreateFactoryFn)(REFIID, void**);

LRESULT CALLBACK DummyProc(HWND hwnd, UINT message, WPARAM w, LPARAM l) { return DefWindowProcW(hwnd, message, w, l); }

// Hooks target in the first free slot unless it's hooked already; false only when MinHook refuses it.
template <typename Fn>
bool HookSlot(void* target, void* (&targets)[Slots], Fn (&originals)[Slots], void* const (&detours)[Slots]) {
    if (!target) return false;
    for (int i = 0; i < Slots; ++i) if (targets[i] == target) return true;
    for (int i = 0; i < Slots; ++i) {
        if (!targets[i]) {
            if (MH_CreateHook(target, detours[i], reinterpret_cast<void**>(&originals[i])) != MH_OK) return false;
            targets[i] = target;
            return true;
        }
    }
    return true; // all slots in use: more variants than expected; the ones hooked still draw
}

void* const PresentDetours[Slots] = { reinterpret_cast<void*>(&HookPresent<0>), reinterpret_cast<void*>(&HookPresent<1>), reinterpret_cast<void*>(&HookPresent<2>) };
void* const Present1Detours[Slots] = { reinterpret_cast<void*>(&HookPresent1<0>), reinterpret_cast<void*>(&HookPresent1<1>), reinterpret_cast<void*>(&HookPresent1<2>) };
void* const ResizeDetours[Slots] = { reinterpret_cast<void*>(&HookResize<0>), reinterpret_cast<void*>(&HookResize<1>), reinterpret_cast<void*>(&HookResize<2>) };
void* const Resize1Detours[Slots] = { reinterpret_cast<void*>(&HookResize1<0>), reinterpret_cast<void*>(&HookResize1<1>), reinterpret_cast<void*>(&HookResize1<2>) };

// Hooks a swap chain's Present (8), ResizeBuffers (13), Present1 (22) and ResizeBuffers1 (39).
bool HookSwapChain(IDXGISwapChain* swapChain) {
    void** table = *reinterpret_cast<void***>(swapChain);
    bool ok = HookSlot(table[8], g_presentTargets, g_present, PresentDetours)
           && HookSlot(table[13], g_resizeTargets, g_resize, ResizeDetours);
    IDXGISwapChain1* swapChain1 = nullptr;
    if (ok && SUCCEEDED(swapChain->QueryInterface(__uuidof(IDXGISwapChain1), reinterpret_cast<void**>(&swapChain1)))) {
        void** table1 = *reinterpret_cast<void***>(swapChain1);
        HookSlot(table1[22], g_present1Targets, g_present1, Present1Detours);
        swapChain1->Release();
    }
    IDXGISwapChain3* swapChain3 = nullptr;
    if (ok && SUCCEEDED(swapChain->QueryInterface(__uuidof(IDXGISwapChain3), reinterpret_cast<void**>(&swapChain3)))) {
        void** table3 = *reinterpret_cast<void***>(swapChain3);
        HookSlot(table3[39], g_resize1Targets, g_resize1, Resize1Detours);
        swapChain3->Release();
    }
    return ok;
}

DXGI_SWAP_CHAIN_DESC1 FlipDesc() {
    DXGI_SWAP_CHAIN_DESC1 desc = {};
    desc.Width = 64; desc.Height = 64;
    desc.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
    desc.SampleDesc.Count = 1;
    desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
    desc.BufferCount = 2;
    desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
    return desc;
}

// Throwaway swap chains give the addresses of DXGI's Present, Present1 and ResizeBuffers(1): a Direct3D 11 one on WARP
// (nothing on the graphics card) in the bitblt and flip models, and in a Direct3D 12 game a flip-model one on a
// throwaway queue of its device (the default adapter's device is the one the game made), which also gives
// ExecuteCommandLists.
DWORD WINAPI Install(LPVOID) {
    if (MH_Initialize() != MH_OK) { Report(StateFailed, 0xC0DE0001); return 0; }
    WNDCLASSEXW wc = { sizeof(wc) };
    wc.lpfnWndProc = DummyProc;
    wc.hInstance = g_module;
    wc.lpszClassName = L"CoreloomOverlayProbe";
    RegisterClassExW(&wc);
    HWND window = CreateWindowExW(0, wc.lpszClassName, L"", WS_OVERLAPPEDWINDOW, 0, 0, 64, 64, nullptr, nullptr, g_module, nullptr);
    bool ok = false;

    HMODULE dxgi = LoadLibraryW(L"dxgi.dll");
    auto createFactory = dxgi ? reinterpret_cast<CreateFactoryFn>(GetProcAddress(dxgi, "CreateDXGIFactory1")) : nullptr;
    IDXGIFactory2* factory = nullptr;
    if (createFactory) createFactory(__uuidof(IDXGIFactory2), reinterpret_cast<void**>(&factory));

    HMODULE d3d11 = LoadLibraryW(L"d3d11.dll");
    auto create11 = d3d11 ? reinterpret_cast<CreateDeviceFn>(GetProcAddress(d3d11, "D3D11CreateDevice")) : nullptr;
    ID3D11Device* device11 = nullptr;
    ID3D11DeviceContext* context11 = nullptr;
    if (window && factory && create11 && SUCCEEDED(create11(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, 0, nullptr, 0, D3D11_SDK_VERSION, &device11, nullptr, &context11))) {
        DXGI_SWAP_CHAIN_DESC1 desc = FlipDesc();
        IDXGISwapChain1* flip = nullptr;
        if (SUCCEEDED(factory->CreateSwapChainForHwnd(device11, window, &desc, nullptr, nullptr, &flip))) {
            ok = HookSwapChain(flip);
            flip->Release();
        }
        desc.BufferCount = 1;
        desc.SwapEffect = DXGI_SWAP_EFFECT_DISCARD;
        IDXGISwapChain1* blt = nullptr;
        if (SUCCEEDED(factory->CreateSwapChainForHwnd(device11, window, &desc, nullptr, nullptr, &blt))) {
            ok = HookSwapChain(blt) || ok;
            blt->Release();
        }
        context11->Release();
        device11->Release();
    }

    HMODULE d3d12 = GetModuleHandleW(L"d3d12.dll");
    auto create12 = d3d12 ? reinterpret_cast<CreateDevice12Fn>(GetProcAddress(d3d12, "D3D12CreateDevice")) : nullptr;
    if (window && factory && create12) {
        ID3D12Device* device = nullptr;
        if (SUCCEEDED(create12(nullptr, D3D_FEATURE_LEVEL_11_0, __uuidof(ID3D12Device), reinterpret_cast<void**>(&device)))) {
            D3D12_COMMAND_QUEUE_DESC qd = {};
            qd.Type = D3D12_COMMAND_LIST_TYPE_DIRECT;
            ID3D12CommandQueue* queue = nullptr;
            if (SUCCEEDED(device->CreateCommandQueue(&qd, __uuidof(ID3D12CommandQueue), reinterpret_cast<void**>(&queue)))) {
                void** table = *reinterpret_cast<void***>(queue);
                bool execute = MH_CreateHook(table[10], reinterpret_cast<void*>(&HookExecute), reinterpret_cast<void**>(&g_execute)) == MH_OK;
                DXGI_SWAP_CHAIN_DESC1 desc = FlipDesc();
                IDXGISwapChain1* flip = nullptr;
                if (execute && SUCCEEDED(factory->CreateSwapChainForHwnd(queue, window, &desc, nullptr, nullptr, &flip))) {
                    ok = HookSwapChain(flip) || ok;
                    flip->Release();
                }
                queue->Release();
            }
            device->Release();
        }
    }
    if (factory) factory->Release();
    if (window) DestroyWindow(window);
    UnregisterClassW(L"CoreloomOverlayProbe", g_module);

    if (!ok || MH_EnableHook(MH_ALL_HOOKS) != MH_OK) {
        MH_Uninitialize();
        Report(StateFailed, ok ? 0xC0DE0003 : 0xC0DE0002);
        return 0;
    }
    InterlockedExchange(&g_hooked, 1);
    Report(StateHooked);
    return 0;
}

bool OpenShared() {
    wchar_t name[64];
    wsprintfW(name, L"Local\\CoreloomOverlay.%lu", GetCurrentProcessId());
    g_mapping = OpenFileMappingW(FILE_MAP_READ | FILE_MAP_WRITE, FALSE, name);
    if (!g_mapping) return false;
    g_shared = static_cast<Shared*>(MapViewOfFile(g_mapping, FILE_MAP_READ | FILE_MAP_WRITE, 0, 0, 0));
    if (!g_shared || g_shared->magic != Magic || g_shared->version != Version) {
        if (g_shared) UnmapViewOfFile(g_shared);
        CloseHandle(g_mapping);
        g_shared = nullptr; g_mapping = nullptr;
        return false;
    }
    g_shared->dllVersion = DllVersion;
    return true;
}

} // namespace

// The hook procedure Windows loads the DLL into the game with (SetWindowsHookEx, WH_GETMESSAGE); it does nothing.
extern "C" __declspec(dllexport) LRESULT CALLBACK CoreloomOverlayHook(int code, WPARAM w, LPARAM l) {
    return CallNextHookEx(nullptr, code, w, l);
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID) {
    if (reason != DLL_PROCESS_ATTACH) return TRUE;
    g_module = module;
    DisableThreadLibraryCalls(module);
    // Only a process Coreloom prepared for it (the shared memory exists) gets the overlay; anywhere else (Coreloom
    // itself loading the DLL, say) it stays idle.
    if (!OpenShared()) return TRUE;
    InitializeCriticalSection(&g_lock);
    HMODULE pinned = nullptr;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN, reinterpret_cast<LPCWSTR>(&DllMain), &pinned);
    HANDLE thread = CreateThread(nullptr, 0, Install, nullptr, 0, nullptr);
    if (thread) CloseHandle(thread);
    return TRUE;
}
