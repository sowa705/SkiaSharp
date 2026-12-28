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
// A 4x4 lossless JPEG XL image of one colour, (200, 100, 50): the decoder is an opt-in part of the native build.
using var jxl = SKBitmap.Decode(Convert.FromBase64String("/woYEBAJCAQBAGAASxiLFcIJMm+o7gfYOxIAsBhRAMCzAAAA"));
if (jxl is null || jxl.GetPixel(2, 2) != new SKColor(200, 100, 50))
    throw new Exception("The native JPEG XL decoder is missing or wrong.");
Console.WriteLine($"PASS: NuGet restore, transitive native deployment, Vulkan symbols, Silk.NET adapter, raster roundtrip, JPEG XL decode ({typeof(SKCanvas).Assembly.GetName().Version})");
