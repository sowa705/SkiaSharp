using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Core;
using Silk.NET.Core.Native;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using Silk.NET.Vulkan.Extensions.EXT;
using Silk.NET.Windowing;
using SkiaSharp;
using VkImage = Silk.NET.Vulkan.Image;

using var demo = new VulkanDemo(args);
demo.Run();

sealed unsafe class VulkanDemo : IDisposable
{
    readonly IWindow window;
    readonly Vk vk = Vk.GetApi();
    readonly string[] args;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Controls controls = new();
    Instance instance;
    PhysicalDevice physical;
    Device device;
    Queue queue;
    uint family;
    SurfaceKHR surface;
    KhrSurface surfaceApi = null!;
    KhrSwapchain swapchainApi = null!;
    SwapchainKHR swapchain;
    Fence acquired;
    GRVkExtensions? extensions;
    GRVkBackendContext? backend;
    GRContext? context;
    IInputContext? input;
    GRBackendRenderTarget[] targets = [];
    SKSurface[] surfaces = [];
    Extent2D extent;
    bool dirty = true;
    int frame;
    int resizeCount;
    int frameLimit;
    string gpuName = "";
    bool selfTest;
    ExtDebugUtils? debugApi;
    DebugUtilsMessengerEXT debugMessenger;
    PfnDebugUtilsMessengerCallbackEXT debugCallback;
    int validationErrors;
    bool validation;

    [DllImport("libSkiaSharp", CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)]
    static extern bool demo_flush_present(nint context, nint surface);

    public VulkanDemo(string[] args)
    {
        this.args = args;
        selfTest = args.Contains("--self-test");
        validation = args.Contains("--validate");
        frameLimit = int.TryParse(Option("--frames"), out var n) ? n : selfTest ? 120 : 0;
        var options = WindowOptions.DefaultVulkan;
        options.Size = new Vector2D<int>(1100, 740);
        options.Title = "SkiaSharp · Vulkan on macOS";
        options.FramesPerSecond = 60;
        options.UpdatesPerSecond = 60;
        window = Window.Create(options);
        window.Load += Initialize;
        window.FramebufferResize += _ => dirty = true;
        window.Render += Render;
    }

    string? Option(string key) => Array.IndexOf(args, key) is var i && i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    public void Run() => window.Run();
    static void Check(Result result, string operation)
    {
        if (result != Result.Success) throw new InvalidOperationException($"{operation}: {result}");
    }

    void Initialize()
    {
        var names = new List<string>();
        var required = window.VkSurface!.GetRequiredExtensions(out var count);
        for (var i = 0; i < count; i++) names.Add(Marshal.PtrToStringUTF8((nint)required[i])!);
        names.Add("VK_KHR_portability_enumeration");
        names.Add("VK_KHR_get_physical_device_properties2");
        if (validation) names.Add("VK_EXT_debug_utils");
        var instanceNames = names.Distinct().ToArray();
        using var nativeNames = new Utf8Names(instanceNames);
        using var layers = new Utf8Names(validation ? ["VK_LAYER_KHRONOS_validation"] : []);
        debugCallback = new PfnDebugUtilsMessengerCallbackEXT((severity, type, data, user) =>
        {
            if ((severity & DebugUtilsMessageSeverityFlagsEXT.ErrorBitExt) != 0) Interlocked.Increment(ref validationErrors);
            Console.Error.WriteLine($"Vulkan validation [{severity}]: {Marshal.PtrToStringUTF8((nint)data->PMessage)}");
            return 0;
        });
        var debugInfo = new DebugUtilsMessengerCreateInfoEXT
        {
            SType = StructureType.DebugUtilsMessengerCreateInfoExt,
            MessageSeverity = DebugUtilsMessageSeverityFlagsEXT.WarningBitExt | DebugUtilsMessageSeverityFlagsEXT.ErrorBitExt,
            MessageType = DebugUtilsMessageTypeFlagsEXT.GeneralBitExt | DebugUtilsMessageTypeFlagsEXT.ValidationBitExt | DebugUtilsMessageTypeFlagsEXT.PerformanceBitExt,
            PfnUserCallback = debugCallback
        };
        var app = new ApplicationInfo { SType = StructureType.ApplicationInfo, ApiVersion = Vk.Version11 };
        var create = new InstanceCreateInfo
        {
            SType = StructureType.InstanceCreateInfo, PApplicationInfo = &app,
            Flags = InstanceCreateFlags.EnumeratePortabilityBitKhr,
            EnabledExtensionCount = (uint)instanceNames.Length, PpEnabledExtensionNames = nativeNames.Pointer,
            EnabledLayerCount = validation ? 1u : 0u, PpEnabledLayerNames = layers.Pointer,
            PNext = validation ? &debugInfo : null
        };
        Check(vk.CreateInstance(in create, null, out instance), "Create instance");
        vk.CurrentInstance = instance;
        if (validation)
        {
            if (!vk.TryGetInstanceExtension(instance, out debugApi)) throw new Exception("Missing VK_EXT_debug_utils");
            Check(debugApi!.CreateDebugUtilsMessenger(instance, in debugInfo, null, out debugMessenger), "Create validation messenger");
            Console.WriteLine("Khronos validation layer and debug messenger enabled.");
        }
        if (!vk.TryGetInstanceExtension(instance, out surfaceApi)) throw new Exception("Missing VK_KHR_surface");
        surface = window.VkSurface.Create<AllocationCallbacks>(new VkHandle(instance.Handle), null).ToSurface();

        uint deviceCount = 0;
        Check(vk.EnumeratePhysicalDevices(instance, ref deviceCount, null), "Enumerate GPUs");
        var devices = new PhysicalDevice[deviceCount];
        fixed (PhysicalDevice* ptr = devices) Check(vk.EnumeratePhysicalDevices(instance, ref deviceCount, ptr), "Enumerate GPUs");
        foreach (var candidate in devices)
        {
            uint queueCount = 0;
            vk.GetPhysicalDeviceQueueFamilyProperties(candidate, ref queueCount, null);
            var queues = new QueueFamilyProperties[queueCount];
            fixed (QueueFamilyProperties* ptr = queues) vk.GetPhysicalDeviceQueueFamilyProperties(candidate, ref queueCount, ptr);
            for (uint i = 0; i < queueCount; i++)
            {
                Check(surfaceApi.GetPhysicalDeviceSurfaceSupport(candidate, i, surface, out var present), "Surface support");
                if ((queues[i].QueueFlags & QueueFlags.GraphicsBit) == 0 || !present) continue;
                physical = candidate; family = i; break;
            }
            if (physical.Handle != 0) break;
        }
        if (physical.Handle == 0) throw new Exception("No graphics queue can present to this window.");
        vk.GetPhysicalDeviceProperties(physical, out var properties);
        gpuName = Marshal.PtrToStringUTF8((nint)properties.DeviceName)!;
        uint extensionCount = 0;
        Check(vk.EnumerateDeviceExtensionProperties(physical, (byte*)null, ref extensionCount, null), "Device extensions");
        var available = new ExtensionProperties[extensionCount];
        fixed (ExtensionProperties* ptr = available)
            Check(vk.EnumerateDeviceExtensionProperties(physical, (byte*)null, ref extensionCount, ptr), "Device extensions");
        var deviceNames = new List<string> { "VK_KHR_swapchain" };
        foreach (var extension in available)
        {
            var copy = extension;
            if (Marshal.PtrToStringUTF8((nint)copy.ExtensionName) == "VK_KHR_portability_subset")
                deviceNames.Add("VK_KHR_portability_subset");
        }
        using var nativeDeviceNames = new Utf8Names(deviceNames.ToArray());
        float priority = 1;
        var queueInfo = new DeviceQueueCreateInfo
        { SType = StructureType.DeviceQueueCreateInfo, QueueFamilyIndex = family, QueueCount = 1, PQueuePriorities = &priority };
        vk.GetPhysicalDeviceFeatures(physical, out var features);
        var deviceInfo = new DeviceCreateInfo
        {
            SType = StructureType.DeviceCreateInfo, QueueCreateInfoCount = 1, PQueueCreateInfos = &queueInfo,
            EnabledExtensionCount = (uint)deviceNames.Count, PpEnabledExtensionNames = nativeDeviceNames.Pointer,
            PEnabledFeatures = &features
        };
        Check(vk.CreateDevice(physical, in deviceInfo, null, out device), "Create device");
        vk.CurrentDevice = device;
        vk.GetDeviceQueue(device, family, 0, out queue);
        if (!vk.TryGetDeviceExtension(instance, device, out swapchainApi)) throw new Exception("Missing VK_KHR_swapchain");
        var fenceInfo = new FenceCreateInfo { SType = StructureType.FenceCreateInfo };
        Check(vk.CreateFence(device, in fenceInfo, null, out acquired), "Create acquire fence");

        GRVkGetProcedureAddressDelegate getProc = (name, inst, dev) => dev != 0
            ? vk.GetDeviceProcAddr(new Device(dev), name)
            : vk.GetInstanceProcAddr(new Instance(inst), name);
        extensions = GRVkExtensions.Create(getProc, instance.Handle, physical.Handle, instanceNames, deviceNames.ToArray());
        backend = new GRVkBackendContext
        {
            VkInstance = instance.Handle, VkPhysicalDevice = physical.Handle, VkDevice = device.Handle,
            VkQueue = queue.Handle, GraphicsQueueIndex = family, MaxAPIVersion = Vk.Version11,
            Extensions = extensions, GetProcedureAddress = getProc
        };
        // The native call copies feature values; retain this allocation until context teardown
        // as GRVkBackendContext also stores the pointer for subsequent native conversions.
        backend.VkPhysicalDeviceFeatures = Marshal.AllocHGlobal(sizeof(PhysicalDeviceFeatures));
        *(PhysicalDeviceFeatures*)backend.VkPhysicalDeviceFeatures = features;
        context = GRContext.CreateVulkan(backend) ?? throw new Exception("Skia Vulkan context creation failed. Build natives with SUPPORT_VULKAN=true.");
        if (context.Backend != GRBackend.Vulkan) throw new Exception("Expected a Vulkan Skia context.");
        input = window.CreateInput();
        foreach (var mouse in input.Mice)
        {
            mouse.MouseDown += (m, button) => { if (button == MouseButton.Left) controls.Press(m.Position); };
            mouse.MouseUp += (_, _) => controls.Release();
            mouse.MouseMove += (_, position) => controls.Move(position);
        }
        foreach (var keyboard in input.Keyboards)
            keyboard.KeyDown += (_, key, _) => { if (key == Key.Escape) window.Close(); };
        Console.WriteLine($"GPU: {gpuName}; Skia backend: {context.Backend}; API: Vulkan 1.1; driver: {Environment.GetEnvironmentVariable("VK_DRIVER_FILES")}");
    }

    void RecreateSwapchain()
    {
        Check(vk.DeviceWaitIdle(device), "Wait before resize");
        DestroySwapchain();
        Check(surfaceApi.GetPhysicalDeviceSurfaceCapabilities(physical, surface, out var caps), "Surface capabilities");
        uint count = 0;
        Check(surfaceApi.GetPhysicalDeviceSurfaceFormats(physical, surface, ref count, null), "Surface formats");
        var formats = new SurfaceFormatKHR[count];
        fixed (SurfaceFormatKHR* ptr = formats)
            Check(surfaceApi.GetPhysicalDeviceSurfaceFormats(physical, surface, ref count, ptr), "Surface formats");
        var format = formats.FirstOrDefault(f => f.Format == Format.B8G8R8A8Unorm && f.ColorSpace == ColorSpaceKHR.SpaceSrgbNonlinearKhr);
        if (format.Format == Format.Undefined) throw new Exception("This demo requires BGRA8 UNORM with sRGB nonlinear color space.");
        extent = caps.CurrentExtent.Width != uint.MaxValue ? caps.CurrentExtent : new Extent2D
        {
            Width = Math.Clamp((uint)window.FramebufferSize.X, caps.MinImageExtent.Width, caps.MaxImageExtent.Width),
            Height = Math.Clamp((uint)window.FramebufferSize.Y, caps.MinImageExtent.Height, caps.MaxImageExtent.Height)
        };
        var imageCount = caps.MinImageCount + 1;
        if (caps.MaxImageCount > 0) imageCount = Math.Min(imageCount, caps.MaxImageCount);
        var alpha = new[] { CompositeAlphaFlagsKHR.OpaqueBitKhr, CompositeAlphaFlagsKHR.PreMultipliedBitKhr,
            CompositeAlphaFlagsKHR.PostMultipliedBitKhr, CompositeAlphaFlagsKHR.InheritBitKhr }
            .First(a => (caps.SupportedCompositeAlpha & a) != 0);
        // Ganesh requires transfer source/destination support even for a wrapped render target.
        var usage = ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.TransferSrcBit | ImageUsageFlags.TransferDstBit;
        if ((caps.SupportedUsageFlags & usage) != usage)
            throw new Exception("The swapchain must support color attachment and transfer source/destination usage.");
        var create = new SwapchainCreateInfoKHR
        {
            SType = StructureType.SwapchainCreateInfoKhr, Surface = surface, MinImageCount = imageCount,
            ImageFormat = format.Format, ImageColorSpace = format.ColorSpace, ImageExtent = extent, ImageArrayLayers = 1,
            ImageUsage = usage, ImageSharingMode = SharingMode.Exclusive,
            PreTransform = caps.CurrentTransform, CompositeAlpha = alpha, PresentMode = PresentModeKHR.FifoKhr, Clipped = true
        };
        Check(swapchainApi.CreateSwapchain(device, in create, null, out swapchain), "Create swapchain");
        Check(swapchainApi.GetSwapchainImages(device, swapchain, ref imageCount, null), "Swapchain images");
        var images = new VkImage[imageCount];
        fixed (VkImage* ptr = images) Check(swapchainApi.GetSwapchainImages(device, swapchain, ref imageCount, ptr), "Swapchain images");
        targets = new GRBackendRenderTarget[imageCount];
        surfaces = new SKSurface[imageCount];
        for (var i = 0; i < imageCount; i++)
        {
            targets[i] = new GRBackendRenderTarget((int)extent.Width, (int)extent.Height, new GRVkImageInfo
            {
                Image = images[i].Handle, ImageTiling = (uint)ImageTiling.Optimal,
                ImageLayout = (uint)ImageLayout.Undefined, Format = (uint)format.Format,
                ImageUsageFlags = (uint)create.ImageUsage, SampleCount = 1, LevelCount = 1,
                CurrentQueueFamily = family, SharingMode = (uint)SharingMode.Exclusive
            });
            surfaces[i] = SKSurface.Create(context, targets[i], GRSurfaceOrigin.TopLeft, SKColorType.Bgra8888)
                ?? throw new Exception("Could not wrap swapchain image in a Skia GPU surface.");
        }
        dirty = false;
        resizeCount++;
        Console.WriteLine($"Swapchain #{resizeCount}: {extent.Width}x{extent.Height}; {imageCount} images");
    }

    void Render(double delta)
    {
        if (context is null || window.FramebufferSize.X <= 0 || window.FramebufferSize.Y <= 0) return;
        if (dirty) RecreateSwapchain();
        Check(vk.ResetFences(device, 1, in acquired), "Reset acquire fence");
        uint index = 0;
        var result = swapchainApi.AcquireNextImage(device, swapchain, ulong.MaxValue, default, acquired, ref index);
        if (result == Result.ErrorOutOfDateKhr) { dirty = true; return; }
        if (result != Result.SuboptimalKhr) Check(result, "Acquire image");
        Check(vk.WaitForFences(device, 1, in acquired, true, ulong.MaxValue), "Wait for acquired image");
        if (result == Result.SuboptimalKhr) dirty = true;
        var skSurface = surfaces[index];
        var canvas = skSurface.Canvas;
        canvas.Save();
        canvas.Scale(extent.Width / (float)window.Size.X, extent.Height / (float)window.Size.Y);
        controls.Draw(canvas, window.Size.X, window.Size.Y, clock.Elapsed.TotalSeconds, gpuName, frame);
        canvas.Restore();
        // Readback is used only for a requested screenshot/self-test, never to present.
        if (frame == (selfTest ? 90 : 5) && Option("--screenshot") is { } path)
        {
            using var image = skSurface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var file = File.Create(path);
            data.SaveTo(file);
            Console.WriteLine($"Saved GPU readback: {Path.GetFullPath(path)}");
        }
        if (!demo_flush_present(context.Handle, skSurface.Handle)) throw new Exception("Skia submit failed.");
        var chain = swapchain;
        var present = new PresentInfoKHR { SType = StructureType.PresentInfoKhr, SwapchainCount = 1, PSwapchains = &chain, PImageIndices = &index };
        result = swapchainApi.QueuePresent(queue, in present);
        if (result is Result.ErrorOutOfDateKhr or Result.SuboptimalKhr) dirty = true;
        else Check(result, "Present");
        Check(vk.QueueWaitIdle(queue), "Wait for present");
        frame++;
        if (selfTest)
        {
            if (frame == 20) { controls.Press(new Vector2(90, 279)); controls.Release(); }
            if (frame == 30) { controls.Press(new Vector2(480, 370)); controls.Release(); }
            if (frame == 40) window.Size = new Vector2D<int>(940, 660);
            if (frame == 65) window.Size = new Vector2D<int>(1100, 740);
        }
        if (frameLimit > 0 && frame >= frameLimit)
        {
            if (selfTest && (resizeCount < 3 || controls.Running || controls.Value < .8f))
                throw new Exception("Self-test failed: resize or control state mismatch.");
            if (validationErrors != 0) throw new Exception($"Vulkan validation reported {validationErrors} errors.");
            Console.WriteLine($"PASS: {frame} Vulkan frames, {resizeCount} swapchains, controls {(selfTest ? "verified" : "interactive")}, validation errors: {validationErrors}");
            window.Close();
        }
    }

    void DestroySwapchain()
    {
        foreach (var item in surfaces) item?.Dispose();
        foreach (var item in targets) item?.Dispose();
        surfaces = []; targets = [];
        if (swapchain.Handle != 0) swapchainApi.DestroySwapchain(device, swapchain, null);
        swapchain = default;
    }

    public void Dispose()
    {
        if (device.Handle != 0) vk.DeviceWaitIdle(device);
        input?.Dispose();
        controls.Dispose();
        DestroySwapchain();
        context?.Dispose();
        if (backend is not null)
        {
            Marshal.FreeHGlobal(backend.VkPhysicalDeviceFeatures);
            backend.Dispose();
        }
        extensions?.Dispose();
        if (acquired.Handle != 0) vk.DestroyFence(device, acquired, null);
        if (device.Handle != 0) vk.DestroyDevice(device, null);
        if (surface.Handle != 0) surfaceApi.DestroySurface(instance, surface, null);
        if (debugMessenger.Handle != 0) debugApi!.DestroyDebugUtilsMessenger(instance, debugMessenger, null);
        if (instance.Handle != 0) vk.DestroyInstance(instance, null);
        debugCallback.Dispose(); debugApi?.Dispose();
        swapchainApi?.Dispose(); surfaceApi?.Dispose(); vk.Dispose(); window.Dispose();
        if (validation && validationErrors != 0) Environment.ExitCode = 1;
    }
}

sealed unsafe class Utf8Names : IDisposable
{
    readonly nint[] strings;
    public byte** Pointer { get; }
    public Utf8Names(string[] names)
    {
        strings = names.Select(Marshal.StringToCoTaskMemUTF8).ToArray();
        Pointer = (byte**)Marshal.AllocHGlobal(names.Length * sizeof(nint));
        for (var i = 0; i < names.Length; i++) Pointer[i] = (byte*)strings[i];
    }
    public void Dispose()
    {
        foreach (var ptr in strings) Marshal.FreeCoTaskMem(ptr);
        Marshal.FreeHGlobal((nint)Pointer);
    }
}
