// Demo-local bridge: SkiaSharp currently exposes neither presentation flushes nor
// Vulkan semaphore submission. Keep this outside the shipping C API.
#include "include/core/SkSurface.h"
#include "include/gpu/ganesh/GrDirectContext.h"
#include "include/gpu/ganesh/SkSurfaceGanesh.h"

extern "C" __attribute__((visibility("default"))) bool demo_flush_present(
    GrDirectContext* context, SkSurface* surface) {
    // Let Skia record the layout/queue-family transition; never guess its layout.
    (void)context->flush(surface, SkSurfaces::BackendSurfaceAccess::kPresent, {});
    // Deliberately serialized demo. A production host should expose wait/signal
    // semaphores in its Skia bridge and pipeline frames instead of waiting on CPU.
    return context->submit(GrSyncCpu::kYes);
}
