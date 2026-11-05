using System.Numerics;
using SkiaSharp;

// All visual elements are drawn by SKCanvas into Vulkan swapchain images.
sealed class Controls : IDisposable
{
    public bool Running { get; private set; } = true;
    public float Value { get; private set; } = .62f;
    bool dragging;
    bool glow = true;
    double animationTime;
    double lastTime;
    readonly SKTypeface face = SKTypeface.FromFamilyName("Helvetica Neue");
    readonly SKPaint paint = new() { IsAntialias = true };

    public void Press(Vector2 position)
    {
        if (new SKRect(56, 252, 238, 304).Contains(position.X, position.Y)) Running = !Running;
        if (new SKRect(270, 252, 510, 304).Contains(position.X, position.Y)) glow = !glow;
        if (new SKRect(56, 346, 510, 395).Contains(position.X, position.Y)) { dragging = true; Move(position); }
    }
    public void Move(Vector2 position)
    {
        if (dragging) Value = Math.Clamp((position.X - 72) / 422, 0, 1);
    }
    public void Release() => dragging = false;

    public void Draw(SKCanvas canvas, int width, int height, double seconds, string gpu, int frame)
    {
        if (Running) animationTime += seconds - lastTime;
        lastTime = seconds;
        canvas.Clear(SKColor.Parse("#10151F"));
        Text(canvas, "SKIA / VULKAN LAB", 40, 48, 14, "#9EABC0");
        Round(canvas, new SKRect(width - 223, 24, width - 40, 58), 17, "#183F38");
        Text(canvas, "●  GPU ACCELERATED", width - 208, 46, 12, "#8EEBC1");
        Text(canvas, "Native pixels. Vulkan pipeline.", 40, 111, 34, "#F3F6FA");
        Text(canvas, "SkiaSharp / Vulkan / Metal · Silk.NET window", 42, 145, 16, "#99A9BF");

        Round(canvas, new SKRect(32, 182, 538, height - 90), 24, "#1B2331");
        Text(canvas, "Interactive controls", 56, 222, 20, "#F3F6FA");
        Round(canvas, new SKRect(56, 252, 238, 304), 12, "#A5B7FF");
        Text(canvas, Running ? "Pause animation" : "Resume animation", 73, 285, 15, "#15213C");
        Round(canvas, new SKRect(270, 252, 510, 304), 12, "#29354A");
        Round(canvas, new SKRect(287, 268, 326, 290), 11, glow ? "#6DDDB7" : "#66758A");
        Circle(canvas, glow ? 315 : 298, 279, 8, "#F4F9FF");
        Text(canvas, "Soft glow", 342, 285, 15, "#E1E9F4");
        Text(canvas, "Intensity", 56, 338, 14, "#99A9BF");
        Text(canvas, $"{Value:P0}", 462, 338, 14, "#C8D3E4");
        Round(canvas, new SKRect(72, 365, 494, 375), 5, "#354156");
        Round(canvas, new SKRect(72, 365, 72 + 422 * Value, 375), 5, "#96AAFF");
        Circle(canvas, 72 + 422 * Value, 370, 12, "#DFE6FF");
        Text(canvas, "RENDER PATH", 56, 430, 11, "#8596AF");
        Text(canvas, "Ganesh Vulkan", 56, 461, 23, "#F3F6FA");
        Text(canvas, gpu, 56, 490, 15, "#A4B5CD");
        Text(canvas, "BGRA8 · FIFO · Retina aware", 56, 522, 14, "#A4B5CD");
        if (height > 700) Text(canvas, "Resize the window. Drag the slider.", 56, 573, 14, "#7589A4");

        float left = 562, right = width - 32, top = 182, bottom = height - 90;
        Round(canvas, new SKRect(left, top, right, bottom), 24, "#17202C");
        Text(canvas, "Live canvas", left + 24, top + 40, 20, "#F3F6FA");
        canvas.Save();
        canvas.ClipRect(new SKRect(left + 4, top + 55, right - 4, bottom - 4));
        var cx = (left + right) / 2;
        var cy = (top + bottom) / 2 + 15;
        var radius = Math.Min((right - left) * .27f, (bottom - top - 120) * .3f);
        for (var ring = 0; ring < 3; ring++)
        {
            paint.Shader = null;
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 1;
            paint.Color = SKColor.Parse("#34435A");
            canvas.DrawCircle(cx, cy, radius * (1 + ring * .22f), paint);
        }
        paint.Style = SKPaintStyle.Fill;
        for (var i = 0; i < 7; i++)
        {
            var angle = animationTime * (.28 + Value * .9) + i * Math.PI * 2 / 7;
            var x = cx + MathF.Cos((float)angle) * radius;
            var y = cy + MathF.Sin((float)angle) * radius;
            var size = 16 + Value * 11;
            if (glow)
            {
                using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 16);
                paint.MaskFilter = blur;
                paint.Color = new SKColor(130, 166, 255, 110);
                canvas.DrawCircle(x, y, size + 5, paint);
                paint.MaskFilter = null;
            }
            Circle(canvas, x, y, size, i % 2 == 0 ? "#9EAFFF" : "#7DE2C0");
        }
        using (var gradient = SKShader.CreateLinearGradient(new SKPoint(cx - 70, cy - 70), new SKPoint(cx + 70, cy + 70),
                   [SKColor.Parse("#A5B7FF"), SKColor.Parse("#68D4BC")], SKShaderTileMode.Clamp))
        {
            paint.Shader = gradient;
            canvas.DrawRoundRect(new SKRect(cx - 61, cy - 61, cx + 61, cy + 61), 30, 30, paint);
            paint.Shader = null;
        }
        Text(canvas, "Vk", cx - 30, cy + 17, 46, "#13243A");
        canvas.Restore();
        Text(canvas, $"FRAME {frame:000000}    /    { (Running ? "LIVE" : "PAUSED")}", left + 24, bottom - 24, 12, "#96A9C3");
        Text(canvas, "Every control and shape is rendered by Skia on the Vulkan GPU surface.", 40, height - 47, 14, "#8497B2");
        Text(canvas, "ESC TO CLOSE", width - 137, height - 47, 11, "#8497B2");
    }

    void Text(SKCanvas canvas, string text, float x, float y, float size, string color)
    {
        using var font = new SKFont(face, size);
        paint.Shader = null; paint.Style = SKPaintStyle.Fill; paint.Color = SKColor.Parse(color);
        canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);
    }
    void Round(SKCanvas canvas, SKRect rect, float radius, string color)
    {
        paint.Color = SKColor.Parse(color); paint.Style = SKPaintStyle.Fill;
        canvas.DrawRoundRect(rect, radius, radius, paint);
    }
    void Circle(SKCanvas canvas, float x, float y, float radius, string color)
    {
        paint.Color = SKColor.Parse(color); paint.Style = SKPaintStyle.Fill;
        canvas.DrawCircle(x, y, radius, paint);
    }
    public void Dispose()
    {
        paint.Dispose();
        face.Dispose();
    }
}
