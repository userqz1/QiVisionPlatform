#include "qivision_d8b_native.h"

#include <Windows.h>
#include <d3d9.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi.h>
#include <wrl/client.h>

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstddef>
#include <cstdio>
#include <cstdint>
#include <cstring>
#include <iterator>
#include <limits>
#include <memory>
#include <mutex>
#include <new>
#include <stdexcept>
#include <string>
#include <thread>
#include <utility>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace {

thread_local std::string g_last_error;

constexpr wchar_t kWindowClassName[] = L"QiVisionD8BViewerSpikeWindow";
constexpr uint64_t kMaximumPointCount = 8'000'000;

const char* kShaderSource = R"HLSL(
cbuffer SceneConstants : register(b0)
{
    float sin_angle;
    float cos_angle;
    float aspect;
    float point_scale;
};

struct VsInput
{
    float3 position : POSITION;
    float4 color : COLOR0;
};

struct VsOutput
{
    float4 position : SV_POSITION;
    float4 color : COLOR0;
};

VsOutput vs_main(VsInput input)
{
    VsOutput output;
    float x = input.position.x * cos_angle - input.position.z * sin_angle;
    float z = input.position.x * sin_angle + input.position.z * cos_angle;
    float depth = z + 2.6f;
    output.position = float4((x * 1.55f) / max(aspect, 0.2f), input.position.y * 1.55f, depth - 0.1f, depth);
    output.color = input.color;
    return output;
}

float4 ps_main(VsOutput input) : SV_TARGET
{
    return input.color;
}
)HLSL";

struct Vertex {
    float x;
    float y;
    float z;
    uint32_t rgba;
};

static_assert(sizeof(Vertex) == 16);

struct SceneConstants {
    float sin_angle;
    float cos_angle;
    float aspect;
    float point_scale;
};

[[noreturn]] void throw_hresult(HRESULT hr, const char* stage) {
    char buffer[160]{};
    std::snprintf(buffer, sizeof(buffer), "%s failed with HRESULT 0x%08lX", stage, static_cast<unsigned long>(hr));
    throw std::runtime_error(buffer);
}

void check_hresult(HRESULT hr, const char* stage) {
    if (FAILED(hr)) {
        throw_hresult(hr, stage);
    }
}

double elapsed_ms(std::chrono::steady_clock::time_point start) {
    return std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - start).count();
}

uint32_t hash32(uint32_t value) {
    value ^= value >> 16;
    value *= 0x7feb352du;
    value ^= value >> 15;
    value *= 0x846ca68bu;
    value ^= value >> 16;
    return value;
}

LRESULT CALLBACK spike_window_proc(HWND hwnd, UINT message, WPARAM wparam, LPARAM lparam) {
    if (message == WM_ERASEBKGND) {
        return 1;
    }
    return DefWindowProcW(hwnd, message, wparam, lparam);
}

void register_spike_window_class() {
    static const bool registered = [] {
        WNDCLASSEXW window_class{};
        window_class.cbSize = sizeof(window_class);
        window_class.style = CS_HREDRAW | CS_VREDRAW | CS_OWNDC;
        window_class.lpfnWndProc = spike_window_proc;
        window_class.hInstance = GetModuleHandleW(nullptr);
        window_class.hCursor = LoadCursorW(nullptr, IDC_ARROW);
        window_class.lpszClassName = kWindowClassName;
        const ATOM atom = RegisterClassExW(&window_class);
        if (atom == 0 && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) {
            throw std::runtime_error("RegisterClassExW failed");
        }
        return true;
    }();
    (void)registered;
}

enum class TargetKind {
    child_hwnd,
    d3dimage
};

class Renderer final {
public:
    Renderer(TargetKind kind, HWND parent, uint32_t width, uint32_t height, uint64_t point_count)
        : kind_(kind), width_(std::max(width, 1u)), height_(std::max(height, 1u)) {
        create_device();
        create_pipeline();
        if (kind_ == TargetKind::child_hwnd) {
            create_child_window(parent);
            create_swap_chain();
        } else {
            create_shared_target();
        }
        set_point_count(point_count);
    }

    ~Renderer() {
        d3d9_surface_.Reset();
        d3d9_texture_.Reset();
        d3d9_device_.Reset();
        d3d9_.Reset();
        shared_target_.Reset();
        render_target_.Reset();
        swap_chain_.Reset();
        if (child_hwnd_ != nullptr) {
            DestroyWindow(child_hwnd_);
            child_hwnd_ = nullptr;
        }
    }

    Renderer(const Renderer&) = delete;
    Renderer& operator=(const Renderer&) = delete;

    HWND child_hwnd() const noexcept { return child_hwnd_; }
    IDirect3DSurface9* d3d9_surface() const noexcept { return d3d9_surface_.Get(); }

    void resize(uint32_t width, uint32_t height) {
        width = std::max(width, 1u);
        height = std::max(height, 1u);
        if (width == width_ && height == height_) {
            return;
        }
        width_ = width;
        height_ = height;

        context_->OMSetRenderTargets(0, nullptr, nullptr);
        render_target_.Reset();
        if (kind_ == TargetKind::child_hwnd) {
            SetWindowPos(child_hwnd_, nullptr, 0, 0, static_cast<int>(width_), static_cast<int>(height_), SWP_NOZORDER | SWP_NOACTIVATE);
            check_hresult(swap_chain_->ResizeBuffers(0, width_, height_, DXGI_FORMAT_UNKNOWN, 0), "IDXGISwapChain::ResizeBuffers");
            create_swap_chain_target();
        } else {
            d3d9_surface_.Reset();
            d3d9_texture_.Reset();
            shared_target_.Reset();
            create_shared_target();
        }
    }

    void set_point_count(uint64_t point_count) {
        if (point_count == 0 || point_count > kMaximumPointCount) {
            throw std::runtime_error("point_count must be between 1 and 8,000,000");
        }
        if (point_count > static_cast<uint64_t>(std::numeric_limits<UINT>::max() / sizeof(Vertex))) {
            throw std::runtime_error("point buffer exceeds D3D11 ByteWidth");
        }

        D3D11_BUFFER_DESC description{};
        description.ByteWidth = static_cast<UINT>(point_count * sizeof(Vertex));
        description.Usage = D3D11_USAGE_DYNAMIC;
        description.BindFlags = D3D11_BIND_VERTEX_BUFFER;
        description.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;

        ComPtr<ID3D11Buffer> replacement;
        check_hresult(device_->CreateBuffer(&description, nullptr, &replacement), "ID3D11Device::CreateBuffer(vertex)");
        point_buffer_ = std::move(replacement);
        point_count_ = point_count;
        source_frames_[0].resize(static_cast<size_t>(point_count_));
        source_frames_[1].resize(static_cast<size_t>(point_count_));
        generate_frame(source_frames_[0], 0);
        generate_frame(source_frames_[1], 1);
        update_points(0);
    }

    void update_points(uint64_t frame_index) {
        const auto start = std::chrono::steady_clock::now();
        D3D11_MAPPED_SUBRESOURCE mapped{};
        check_hresult(context_->Map(point_buffer_.Get(), 0, D3D11_MAP_WRITE_DISCARD, 0, &mapped), "ID3D11DeviceContext::Map(points)");

        const auto& source = source_frames_[frame_index & 1u];
        std::memcpy(mapped.pData, source.data(), source.size() * sizeof(Vertex));
        context_->Unmap(point_buffer_.Get(), 0);

        ++stats_.uploaded_frames;
        stats_.uploaded_bytes += point_count_ * sizeof(Vertex);
        stats_.last_upload_submit_ms = elapsed_ms(start);
        stats_.point_count = point_count_;
    }

    void generate_frame(std::vector<Vertex>& vertices, uint64_t frame_index) const {
        const uint64_t side = static_cast<uint64_t>(std::ceil(std::sqrt(static_cast<double>(point_count_))));
        const float denominator = static_cast<float>(std::max<uint64_t>(side - 1, 1));
        const uint32_t frame_seed = static_cast<uint32_t>(frame_index * 0x9e3779b9u);
        for (uint64_t index = 0; index < point_count_; ++index) {
            const uint64_t column = index % side;
            const uint64_t row = index / side;
            const uint32_t mixed = hash32(static_cast<uint32_t>(index) ^ frame_seed);
            const float x = (static_cast<float>(column) / denominator) * 2.0f - 1.0f;
            const float y = (static_cast<float>(row) / denominator) * 2.0f - 1.0f;
            const float z = (static_cast<float>(mixed & 0xffffu) / 65535.0f - 0.5f) * 0.55f;
            const uint32_t r = 40u + (mixed & 0xbfu);
            const uint32_t g = 40u + ((mixed >> 8u) & 0xbfu);
            const uint32_t b = 80u + ((mixed >> 16u) & 0x7fu);
            vertices[index] = Vertex{x, -y, z, r | (g << 8u) | (b << 16u) | 0xff000000u};
        }
    }

    void render(double elapsed_seconds) {
        const auto start = std::chrono::steady_clock::now();
        const float clear_color[] = {0.025f, 0.035f, 0.055f, 1.0f};
        context_->OMSetRenderTargets(1, render_target_.GetAddressOf(), nullptr);
        context_->ClearRenderTargetView(render_target_.Get(), clear_color);

        D3D11_VIEWPORT viewport{};
        viewport.Width = static_cast<float>(width_);
        viewport.Height = static_cast<float>(height_);
        viewport.MinDepth = 0.0f;
        viewport.MaxDepth = 1.0f;
        context_->RSSetViewports(1, &viewport);

        const UINT stride = sizeof(Vertex);
        const UINT offset = 0;
        ID3D11Buffer* vertex_buffer = point_buffer_.Get();
        context_->IASetVertexBuffers(0, 1, &vertex_buffer, &stride, &offset);
        context_->IASetInputLayout(input_layout_.Get());
        context_->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
        context_->VSSetShader(vertex_shader_.Get(), nullptr, 0);
        context_->PSSetShader(pixel_shader_.Get(), nullptr, 0);

        SceneConstants constants{};
        const float angle = static_cast<float>(elapsed_seconds * 0.35);
        constants.sin_angle = std::sin(angle);
        constants.cos_angle = std::cos(angle);
        constants.aspect = static_cast<float>(width_) / static_cast<float>(height_);
        constants.point_scale = 1.0f;
        context_->UpdateSubresource(scene_constants_.Get(), 0, nullptr, &constants, 0, 0);
        ID3D11Buffer* constant_buffer = scene_constants_.Get();
        context_->VSSetConstantBuffers(0, 1, &constant_buffer);

        context_->Draw(static_cast<UINT>(point_count_), 0);
        if (kind_ == TargetKind::child_hwnd) {
            check_hresult(swap_chain_->Present(0, 0), "IDXGISwapChain::Present");
        } else {
            context_->Flush();
        }

        ++stats_.rendered_frames;
        stats_.last_render_submit_ms = elapsed_ms(start);
    }

    qv_d8b_stats stats() const noexcept { return stats_; }

private:
    void create_device() {
        constexpr D3D_FEATURE_LEVEL requested[] = {
            D3D_FEATURE_LEVEL_11_1,
            D3D_FEATURE_LEVEL_11_0,
            D3D_FEATURE_LEVEL_10_1,
            D3D_FEATURE_LEVEL_10_0
        };
        D3D_FEATURE_LEVEL selected{};
        UINT flags = D3D11_CREATE_DEVICE_BGRA_SUPPORT;
        HRESULT hr = D3D11CreateDevice(
            nullptr,
            D3D_DRIVER_TYPE_HARDWARE,
            nullptr,
            flags,
            requested,
            static_cast<UINT>(std::size(requested)),
            D3D11_SDK_VERSION,
            &device_,
            &selected,
            &context_);
        if (hr == E_INVALIDARG) {
            hr = D3D11CreateDevice(
                nullptr,
                D3D_DRIVER_TYPE_HARDWARE,
                nullptr,
                flags,
                requested + 1,
                static_cast<UINT>(std::size(requested) - 1),
                D3D11_SDK_VERSION,
                &device_,
                &selected,
                &context_);
        }
        check_hresult(hr, "D3D11CreateDevice");
        (void)selected;
    }

    static ComPtr<ID3DBlob> compile_shader(const char* entry, const char* profile) {
        ComPtr<ID3DBlob> shader;
        ComPtr<ID3DBlob> errors;
        const HRESULT hr = D3DCompile(
            kShaderSource,
            std::strlen(kShaderSource),
            "qivision_d8b_inline.hlsl",
            nullptr,
            nullptr,
            entry,
            profile,
            D3DCOMPILE_OPTIMIZATION_LEVEL3,
            0,
            &shader,
            &errors);
        if (FAILED(hr)) {
            const std::string details = errors ? static_cast<const char*>(errors->GetBufferPointer()) : "no compiler diagnostics";
            throw std::runtime_error(std::string("D3DCompile failed: ") + details);
        }
        return shader;
    }

    void create_pipeline() {
        const auto vertex_blob = compile_shader("vs_main", "vs_5_0");
        const auto pixel_blob = compile_shader("ps_main", "ps_5_0");
        check_hresult(device_->CreateVertexShader(vertex_blob->GetBufferPointer(), vertex_blob->GetBufferSize(), nullptr, &vertex_shader_), "CreateVertexShader");
        check_hresult(device_->CreatePixelShader(pixel_blob->GetBufferPointer(), pixel_blob->GetBufferSize(), nullptr, &pixel_shader_), "CreatePixelShader");

        const D3D11_INPUT_ELEMENT_DESC elements[] = {
            {"POSITION", 0, DXGI_FORMAT_R32G32B32_FLOAT, 0, 0, D3D11_INPUT_PER_VERTEX_DATA, 0},
            {"COLOR", 0, DXGI_FORMAT_R8G8B8A8_UNORM, 0, 12, D3D11_INPUT_PER_VERTEX_DATA, 0}
        };
        check_hresult(device_->CreateInputLayout(
            elements,
            static_cast<UINT>(std::size(elements)),
            vertex_blob->GetBufferPointer(),
            vertex_blob->GetBufferSize(),
            &input_layout_), "CreateInputLayout");

        D3D11_BUFFER_DESC constants{};
        constants.ByteWidth = sizeof(SceneConstants);
        constants.Usage = D3D11_USAGE_DEFAULT;
        constants.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
        check_hresult(device_->CreateBuffer(&constants, nullptr, &scene_constants_), "CreateBuffer(constants)");
    }

    void create_child_window(HWND parent) {
        if (parent == nullptr) {
            throw std::runtime_error("parent_hwnd is null");
        }
        register_spike_window_class();
        child_hwnd_ = CreateWindowExW(
            0,
            kWindowClassName,
            L"QiVision D8-B Native Child",
            WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS | WS_CLIPCHILDREN,
            0,
            0,
            static_cast<int>(width_),
            static_cast<int>(height_),
            parent,
            nullptr,
            GetModuleHandleW(nullptr),
            nullptr);
        if (child_hwnd_ == nullptr) {
            throw std::runtime_error("CreateWindowExW failed");
        }
    }

    void create_swap_chain() {
        ComPtr<IDXGIDevice> dxgi_device;
        check_hresult(device_.As(&dxgi_device), "Query IDXGIDevice");
        ComPtr<IDXGIAdapter> adapter;
        check_hresult(dxgi_device->GetAdapter(&adapter), "IDXGIDevice::GetAdapter");
        ComPtr<IDXGIFactory> factory;
        check_hresult(adapter->GetParent(IID_PPV_ARGS(&factory)), "IDXGIAdapter::GetParent");

        DXGI_SWAP_CHAIN_DESC description{};
        description.BufferDesc.Width = width_;
        description.BufferDesc.Height = height_;
        description.BufferDesc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        description.SampleDesc.Count = 1;
        description.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
        description.BufferCount = 2;
        description.OutputWindow = child_hwnd_;
        description.Windowed = TRUE;
        description.SwapEffect = DXGI_SWAP_EFFECT_DISCARD;
        check_hresult(factory->CreateSwapChain(device_.Get(), &description, &swap_chain_), "IDXGIFactory::CreateSwapChain");
        create_swap_chain_target();
    }

    void create_swap_chain_target() {
        ComPtr<ID3D11Texture2D> back_buffer;
        check_hresult(swap_chain_->GetBuffer(0, IID_PPV_ARGS(&back_buffer)), "IDXGISwapChain::GetBuffer");
        check_hresult(device_->CreateRenderTargetView(back_buffer.Get(), nullptr, &render_target_), "CreateRenderTargetView(swapchain)");
    }

    void create_shared_target() {
        D3D11_TEXTURE2D_DESC texture{};
        texture.Width = width_;
        texture.Height = height_;
        texture.MipLevels = 1;
        texture.ArraySize = 1;
        texture.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        texture.SampleDesc.Count = 1;
        texture.Usage = D3D11_USAGE_DEFAULT;
        texture.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        texture.MiscFlags = D3D11_RESOURCE_MISC_SHARED;
        check_hresult(device_->CreateTexture2D(&texture, nullptr, &shared_target_), "CreateTexture2D(shared)");
        check_hresult(device_->CreateRenderTargetView(shared_target_.Get(), nullptr, &render_target_), "CreateRenderTargetView(shared)");

        ComPtr<IDXGIResource> resource;
        check_hresult(shared_target_.As(&resource), "Query IDXGIResource");
        HANDLE shared_handle = nullptr;
        check_hresult(resource->GetSharedHandle(&shared_handle), "IDXGIResource::GetSharedHandle");
        if (shared_handle == nullptr) {
            throw std::runtime_error("shared texture returned a null handle");
        }

        if (!d3d9_) {
            check_hresult(Direct3DCreate9Ex(D3D_SDK_VERSION, &d3d9_), "Direct3DCreate9Ex");
            D3DPRESENT_PARAMETERS presentation{};
            presentation.Windowed = TRUE;
            presentation.SwapEffect = D3DSWAPEFFECT_DISCARD;
            presentation.hDeviceWindow = GetDesktopWindow();
            presentation.BackBufferFormat = D3DFMT_UNKNOWN;
            presentation.BackBufferWidth = 1;
            presentation.BackBufferHeight = 1;
            check_hresult(d3d9_->CreateDeviceEx(
                D3DADAPTER_DEFAULT,
                D3DDEVTYPE_HAL,
                presentation.hDeviceWindow,
                D3DCREATE_HARDWARE_VERTEXPROCESSING | D3DCREATE_MULTITHREADED | D3DCREATE_FPU_PRESERVE,
                &presentation,
                nullptr,
                &d3d9_device_), "IDirect3D9Ex::CreateDeviceEx");
        }

        check_hresult(d3d9_device_->CreateTexture(
            width_,
            height_,
            1,
            D3DUSAGE_RENDERTARGET,
            D3DFMT_A8R8G8B8,
            D3DPOOL_DEFAULT,
            &d3d9_texture_,
            &shared_handle), "IDirect3DDevice9Ex::CreateTexture(shared)");
        check_hresult(d3d9_texture_->GetSurfaceLevel(0, &d3d9_surface_), "IDirect3DTexture9::GetSurfaceLevel");
    }

    TargetKind kind_;
    uint32_t width_;
    uint32_t height_;
    uint64_t point_count_{};
    HWND child_hwnd_{};

    ComPtr<ID3D11Device> device_;
    ComPtr<ID3D11DeviceContext> context_;
    ComPtr<IDXGISwapChain> swap_chain_;
    ComPtr<ID3D11Texture2D> shared_target_;
    ComPtr<ID3D11RenderTargetView> render_target_;
    ComPtr<ID3D11Buffer> point_buffer_;
    ComPtr<ID3D11Buffer> scene_constants_;
    ComPtr<ID3D11VertexShader> vertex_shader_;
    ComPtr<ID3D11PixelShader> pixel_shader_;
    ComPtr<ID3D11InputLayout> input_layout_;
    std::vector<Vertex> source_frames_[2];

    ComPtr<IDirect3D9Ex> d3d9_;
    ComPtr<IDirect3DDevice9Ex> d3d9_device_;
    ComPtr<IDirect3DTexture9> d3d9_texture_;
    ComPtr<IDirect3DSurface9> d3d9_surface_;

    qv_d8b_stats stats_{};
};

class AsyncRenderer final {
public:
    AsyncRenderer(TargetKind kind, HWND parent, uint32_t width, uint32_t height, uint64_t point_count)
        : kind_(kind), requested_point_count_(point_count), renderer_(std::make_unique<Renderer>(kind, parent, width, height, point_count)) {
        cached_stats_ = renderer_->stats();
        worker_ = std::jthread([this](std::stop_token stop_token) { run(stop_token); });
    }

    ~AsyncRenderer() {
        worker_.request_stop();
        if (worker_.joinable()) {
            worker_.join();
        }
    }

    AsyncRenderer(const AsyncRenderer&) = delete;
    AsyncRenderer& operator=(const AsyncRenderer&) = delete;

    HWND child_hwnd() {
        std::scoped_lock lock(render_mutex_);
        throw_if_worker_failed();
        return renderer_->child_hwnd();
    }

    IDirect3DSurface9* d3d9_surface() {
        std::scoped_lock lock(render_mutex_);
        throw_if_worker_failed();
        return renderer_->d3d9_surface();
    }

    void resize(uint32_t width, uint32_t height) {
        std::scoped_lock lock(render_mutex_);
        throw_if_worker_failed();
        renderer_->resize(width, height);
    }

    void set_point_count(uint64_t point_count) {
        if (point_count == 0 || point_count > kMaximumPointCount) {
            throw std::runtime_error("point_count must be between 1 and 8,000,000");
        }
        requested_point_count_.store(point_count, std::memory_order_release);
    }

    void set_dynamic_rate(uint32_t dynamic_hz) {
        if (dynamic_hz > 120) {
            throw std::runtime_error("dynamic_hz must be between 0 and 120");
        }
        requested_dynamic_hz_.store(dynamic_hz, std::memory_order_release);
    }

    void request_frame(uint64_t frame_index) noexcept {
        requested_frame_.store(frame_index, std::memory_order_release);
        manual_frame_serial_.fetch_add(1, std::memory_order_acq_rel);
    }

    void pulse(double elapsed_seconds) {
        (void)elapsed_seconds;
        throw_if_worker_failed();
    }

    int32_t try_begin_ui_present() {
        if (kind_ != TargetKind::d3dimage) {
            throw std::runtime_error("UI surface presentation is only valid for the D3DImage target");
        }
        if (!render_mutex_.try_lock()) {
            ui_present_skipped_frames_.fetch_add(1, std::memory_order_relaxed);
            return 0;
        }
        present_owner_ = std::this_thread::get_id();
        try {
            throw_if_worker_failed();
        } catch (...) {
            present_owner_ = {};
            render_mutex_.unlock();
            throw;
        }
        return 1;
    }

    void end_ui_present() {
        if (present_owner_ != std::this_thread::get_id()) {
            throw std::runtime_error("UI presentation lock is not owned by the calling thread");
        }
        ui_presented_frames_.fetch_add(1, std::memory_order_relaxed);
        present_owner_ = {};
        render_mutex_.unlock();
    }

    qv_d8b_stats stats() {
        throw_if_worker_failed();
        std::scoped_lock lock(stats_mutex_);
        auto result = cached_stats_;
        result.ui_presented_frames = ui_presented_frames_.load(std::memory_order_relaxed);
        result.ui_present_skipped_frames = ui_present_skipped_frames_.load(std::memory_order_relaxed);
        result.requested_dynamic_hz = requested_dynamic_hz_.load(std::memory_order_acquire);
        return result;
    }

private:
    void run(std::stop_token stop_token) noexcept {
        try {
            using clock = std::chrono::steady_clock;
            constexpr auto render_period = std::chrono::duration<double>(1.0 / 60.0);
            const auto started = clock::now();
            auto next_render = started;
            auto next_upload = started;
            uint64_t applied_point_count = requested_point_count_.load(std::memory_order_acquire);
            uint64_t applied_manual_serial = manual_frame_serial_.load(std::memory_order_acquire);
            uint32_t applied_dynamic_hz = 0;
            uint64_t dynamic_frame = 0;

            while (!stop_token.stop_requested()) {
                const auto now = clock::now();
                const uint64_t requested_count = requested_point_count_.load(std::memory_order_acquire);
                const uint64_t manual_serial = manual_frame_serial_.load(std::memory_order_acquire);
                const uint32_t dynamic_hz = requested_dynamic_hz_.load(std::memory_order_acquire);

                {
                    std::scoped_lock lock(render_mutex_);
                    if (requested_count != applied_point_count) {
                        renderer_->set_point_count(requested_count);
                        applied_point_count = requested_count;
                    }
                    if (manual_serial != applied_manual_serial) {
                        renderer_->update_points(requested_frame_.load(std::memory_order_acquire));
                        applied_manual_serial = manual_serial;
                    }
                    if (dynamic_hz != applied_dynamic_hz) {
                        applied_dynamic_hz = dynamic_hz;
                        next_upload = now;
                    }
                    if (dynamic_hz > 0 && now >= next_upload) {
                        renderer_->update_points(++dynamic_frame);
                        next_upload = clock::now() + std::chrono::duration_cast<clock::duration>(std::chrono::duration<double>(1.0 / dynamic_hz));
                    }
                    renderer_->render(std::chrono::duration<double>(now - started).count());
                    const auto snapshot = renderer_->stats();
                    {
                        std::scoped_lock stats_lock(stats_mutex_);
                        cached_stats_ = snapshot;
                    }
                }

                next_render = std::max(next_render + std::chrono::duration_cast<clock::duration>(render_period), clock::now());
                std::this_thread::sleep_until(next_render);
            }
        } catch (const std::exception& error) {
            std::scoped_lock lock(error_mutex_);
            worker_error_ = error.what();
        } catch (...) {
            std::scoped_lock lock(error_mutex_);
            worker_error_ = "unknown native render-thread failure";
        }
    }

    void throw_if_worker_failed() {
        std::scoped_lock lock(error_mutex_);
        if (!worker_error_.empty()) {
            throw std::runtime_error(worker_error_);
        }
    }

    TargetKind kind_;
    std::atomic<uint64_t> requested_point_count_;
    std::atomic<uint32_t> requested_dynamic_hz_{0};
    std::atomic<uint64_t> requested_frame_{0};
    std::atomic<uint64_t> manual_frame_serial_{0};
    std::atomic<uint64_t> ui_presented_frames_{0};
    std::atomic<uint64_t> ui_present_skipped_frames_{0};
    std::mutex render_mutex_;
    std::mutex error_mutex_;
    std::mutex stats_mutex_;
    std::thread::id present_owner_{};
    std::string worker_error_;
    qv_d8b_stats cached_stats_{};
    std::unique_ptr<Renderer> renderer_;
    std::jthread worker_;
};

AsyncRenderer* as_renderer(qv_d8b_handle handle) {
    if (handle == nullptr) {
        throw std::runtime_error("renderer handle is null");
    }
    return static_cast<AsyncRenderer*>(handle);
}

template <typename Function>
int32_t invoke_guarded(Function&& function) noexcept {
    try {
        function();
        g_last_error.clear();
        return 0;
    } catch (const std::exception& error) {
        g_last_error = error.what();
        return -1;
    } catch (...) {
        g_last_error = "unknown native failure";
        return -1;
    }
}

template <typename Function>
qv_d8b_handle create_guarded(Function&& function) noexcept {
    try {
        auto renderer = function();
        g_last_error.clear();
        return renderer.release();
    } catch (const std::exception& error) {
        g_last_error = error.what();
        return nullptr;
    } catch (...) {
        g_last_error = "unknown native creation failure";
        return nullptr;
    }
}

} // namespace

qv_d8b_handle QV_D8B_CALL qv_d8b_create_hwnd(void* parent_hwnd, uint32_t width, uint32_t height, uint64_t point_count) {
    return create_guarded([&] {
        return std::make_unique<AsyncRenderer>(TargetKind::child_hwnd, static_cast<HWND>(parent_hwnd), width, height, point_count);
    });
}

qv_d8b_handle QV_D8B_CALL qv_d8b_create_d3dimage(uint32_t width, uint32_t height, uint64_t point_count) {
    return create_guarded([&] {
        return std::make_unique<AsyncRenderer>(TargetKind::d3dimage, nullptr, width, height, point_count);
    });
}

void* QV_D8B_CALL qv_d8b_get_child_hwnd(qv_d8b_handle handle) {
    try {
        return as_renderer(handle)->child_hwnd();
    } catch (const std::exception& error) {
        g_last_error = error.what();
        return nullptr;
    }
}

void* QV_D8B_CALL qv_d8b_get_d3d9_surface(qv_d8b_handle handle) {
    try {
        return as_renderer(handle)->d3d9_surface();
    } catch (const std::exception& error) {
        g_last_error = error.what();
        return nullptr;
    }
}

int32_t QV_D8B_CALL qv_d8b_resize(qv_d8b_handle handle, uint32_t width, uint32_t height) {
    return invoke_guarded([&] { as_renderer(handle)->resize(width, height); });
}

int32_t QV_D8B_CALL qv_d8b_set_point_count(qv_d8b_handle handle, uint64_t point_count) {
    return invoke_guarded([&] { as_renderer(handle)->set_point_count(point_count); });
}

int32_t QV_D8B_CALL qv_d8b_set_dynamic_rate(qv_d8b_handle handle, uint32_t dynamic_hz) {
    return invoke_guarded([&] { as_renderer(handle)->set_dynamic_rate(dynamic_hz); });
}

int32_t QV_D8B_CALL qv_d8b_update_points(qv_d8b_handle handle, uint64_t frame_index) {
    return invoke_guarded([&] { as_renderer(handle)->request_frame(frame_index); });
}

int32_t QV_D8B_CALL qv_d8b_render(qv_d8b_handle handle, double elapsed_seconds) {
    return invoke_guarded([&] { as_renderer(handle)->pulse(elapsed_seconds); });
}

int32_t QV_D8B_CALL qv_d8b_try_begin_ui_present(qv_d8b_handle handle) {
    int32_t acquired = 0;
    const int32_t result = invoke_guarded([&] { acquired = as_renderer(handle)->try_begin_ui_present(); });
    return result == 0 ? acquired : -1;
}

int32_t QV_D8B_CALL qv_d8b_end_ui_present(qv_d8b_handle handle) {
    return invoke_guarded([&] { as_renderer(handle)->end_ui_present(); });
}

int32_t QV_D8B_CALL qv_d8b_get_stats(qv_d8b_handle handle, qv_d8b_stats* stats) {
    if (stats == nullptr) {
        g_last_error = "stats pointer is null";
        return -1;
    }
    return invoke_guarded([&] { *stats = as_renderer(handle)->stats(); });
}

void QV_D8B_CALL qv_d8b_destroy(qv_d8b_handle handle) {
    delete static_cast<AsyncRenderer*>(handle);
}

const char* QV_D8B_CALL qv_d8b_last_error() {
    return g_last_error.c_str();
}
