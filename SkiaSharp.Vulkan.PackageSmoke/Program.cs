using SkiaSharp;

// Run against restored nupkgs, with no source project references or copied natives.
using var extensions = new GRVkExtensions();
if (extensions.Handle == 0)
    throw new Exception("The native Vulkan backend was compiled out.");
using var backend = new GRSilkNetBackendContext();
using var surface = SKSurface.Create(new SKImageInfo(16, 16)) ?? throw new Exception("Native surface creation failed.");
surface.Canvas.Clear(SKColors.CornflowerBlue);
using var bitmap = new SKBitmap(new SKImageInfo(16, 16));
if (!surface.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0) || bitmap.GetPixel(8, 8) != SKColors.CornflowerBlue)
    throw new Exception("Packaged native/managed raster roundtrip failed.");
Console.WriteLine($"PASS: NuGet restore, transitive native deployment, Vulkan symbols, Silk.NET adapter, raster roundtrip ({typeof(SKCanvas).Assembly.GetName().Version})");
