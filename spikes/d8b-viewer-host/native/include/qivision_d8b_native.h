#pragma once

#include <stdint.h>

#if defined(_WIN32)
#  if defined(QV_D8B_NATIVE_EXPORTS)
#    define QV_D8B_API __declspec(dllexport)
#  else
#    define QV_D8B_API __declspec(dllimport)
#  endif
#  define QV_D8B_CALL __cdecl
#else
#  define QV_D8B_API
#  define QV_D8B_CALL
#endif

#ifdef __cplusplus
extern "C" {
#endif

typedef void* qv_d8b_handle;

typedef struct qv_d8b_stats {
    uint64_t point_count;
    uint64_t rendered_frames;
    uint64_t uploaded_frames;
    uint64_t uploaded_bytes;
    uint64_t ui_presented_frames;
    uint64_t ui_present_skipped_frames;
    uint32_t requested_dynamic_hz;
    uint32_t reserved;
    double last_render_submit_ms;
    double last_upload_submit_ms;
} qv_d8b_stats;

QV_D8B_API qv_d8b_handle QV_D8B_CALL qv_d8b_create_hwnd(
    void* parent_hwnd,
    uint32_t width,
    uint32_t height,
    uint64_t point_count);

QV_D8B_API qv_d8b_handle QV_D8B_CALL qv_d8b_create_d3dimage(
    uint32_t width,
    uint32_t height,
    uint64_t point_count);

QV_D8B_API void* QV_D8B_CALL qv_d8b_get_child_hwnd(qv_d8b_handle handle);
QV_D8B_API void* QV_D8B_CALL qv_d8b_get_d3d9_surface(qv_d8b_handle handle);
QV_D8B_API int32_t QV_D8B_CALL qv_d8b_resize(qv_d8b_handle handle, uint32_t width, uint32_t height);
QV_D8B_API int32_t QV_D8B_CALL qv_d8b_set_point_count(qv_d8b_handle handle, uint64_t point_count);
QV_D8B_API int32_t QV_D8B_CALL qv_d8b_set_dynamic_rate(qv_d8b_handle handle, uint32_t dynamic_hz);
QV_D8B_API int32_t QV_D8B_CALL qv_d8b_update_points(qv_d8b_handle handle, uint64_t frame_index);
QV_D8B_API int32_t QV_D8B_CALL qv_d8b_render(qv_d8b_handle handle, double elapsed_seconds);
QV_D8B_API int32_t QV_D8B_CALL qv_d8b_try_begin_ui_present(qv_d8b_handle handle);
QV_D8B_API int32_t QV_D8B_CALL qv_d8b_end_ui_present(qv_d8b_handle handle);
QV_D8B_API int32_t QV_D8B_CALL qv_d8b_get_stats(qv_d8b_handle handle, qv_d8b_stats* stats);
QV_D8B_API void QV_D8B_CALL qv_d8b_destroy(qv_d8b_handle handle);
QV_D8B_API const char* QV_D8B_CALL qv_d8b_last_error(void);

#ifdef __cplusplus
}
#endif
