using System.Globalization;
using Avalonia.Controls;
using Bzb.Domain.Models;
using SkiaSharp;

namespace Bzb.App.Tray;

internal sealed class TrayIconRenderer
{
    // 32x32 é múltiplo inteiro exato (2:1) do 16x16 da barra de tarefas do Windows, evitando borrado no downscale.
    private const int IconSize = 32;

    private readonly Dictionary<IconCacheKey, WindowIcon> _cache = [];
    private WindowIcon? _standbyIcon;

    public WindowIcon GetDeviceIcon(PeripheralSlotType slot, BatteryPercentage percentage)
    {
        IconCacheKey key = new(slot, percentage.Value);
        if (_cache.TryGetValue(key, out WindowIcon? cached))
        {
            return cached;
        }

        if (_cache.Count > 32)
        {
            _cache.Clear();
        }

        WindowIcon created = RenderDeviceIcon(slot, percentage.Value);
        _cache[key] = created;
        return created;
    }

    public WindowIcon GetStandbyIcon()
    {
        _standbyIcon ??= RenderStandbyIcon();
        return _standbyIcon;
    }

    private static WindowIcon RenderDeviceIcon(PeripheralSlotType slot, int percentage)
    {
        using SKBitmap bitmap = new(IconSize, IconSize, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKCanvas canvas = new(bitmap);
        canvas.Clear(SKColors.Transparent);

        using SKPaint strokePaint = new()
        {
            Color = SKColors.White,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.8f,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round
        };

        using SKPaint fillPaint = new()
        {
            Color = SKColors.White,
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        switch (slot)
        {
            case PeripheralSlotType.Mouse:
                DrawMouseGlyph(canvas, strokePaint, fillPaint);
                break;
            case PeripheralSlotType.Keyboard:
                DrawKeyboardGlyph(canvas, strokePaint, fillPaint);
                break;
            case PeripheralSlotType.Headset:
                DrawHeadsetGlyph(canvas, strokePaint, fillPaint);
                break;
        }

        string text = percentage.ToString(CultureInfo.InvariantCulture);

        using SKTypeface? typeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Condensed, SKFontStyleSlant.Upright);
        float fontSize = percentage >= 100 ? 13f : 18f;
        using SKFont font = new(typeface ?? SKTypeface.Default, size: fontSize)
        {
            Subpixel = false,
            Hinting = SKFontHinting.Full
        };
        using SKPaint textPaint = new()
        {
            Color = SKColors.White,
            IsAntialias = true
        };

        float textY = percentage >= 100 ? 20.5f : 22.5f;
        canvas.DrawText(text, 22f, textY, SKTextAlign.Center, font, textPaint);
        canvas.Flush();

        return EncodeToWindowIcon(bitmap);
    }

    private static WindowIcon RenderStandbyIcon()
    {
        using SKBitmap bitmap = new(IconSize, IconSize, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKCanvas canvas = new(bitmap);
        canvas.Clear(SKColors.Transparent);

        using SKPaint strokePaint = new()
        {
            Color = SKColors.White,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2f
        };

        using SKPaint fillPaint = new()
        {
            Color = SKColors.White,
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        canvas.DrawRoundRect(new SKRect(3, 8, 26, 24), 3, 3, strokePaint);
        canvas.DrawRoundRect(new SKRect(27, 12, 30, 20), 1, 1, fillPaint);
        canvas.Flush();

        return EncodeToWindowIcon(bitmap);
    }

    private static void DrawMouseGlyph(SKCanvas canvas, SKPaint stroke, SKPaint fill)
    {
        canvas.DrawRoundRect(new SKRect(1.5f, 7f, 11.5f, 25f), 5f, 5f, stroke);
        canvas.DrawLine(6.5f, 10.5f, 6.5f, 14.5f, stroke);
        canvas.DrawCircle(6.5f, 12.5f, 0.7f, fill);
    }

    private static void DrawKeyboardGlyph(SKCanvas canvas, SKPaint stroke, SKPaint fill)
    {
        canvas.DrawRoundRect(new SKRect(1f, 9f, 12f, 23f), 1.5f, 1.5f, stroke);
        canvas.DrawRect(new SKRect(3f, 12f, 5f, 14f), fill);
        canvas.DrawRect(new SKRect(6f, 12f, 8f, 14f), fill);
        canvas.DrawRect(new SKRect(9f, 12f, 10.5f, 14f), fill);
        canvas.DrawRect(new SKRect(3.5f, 17f, 9.5f, 19.5f), fill);
    }

    private static void DrawHeadsetGlyph(SKCanvas canvas, SKPaint stroke, SKPaint fill)
    {
        using SKPath arc = new();
        arc.AddArc(new SKRect(2f, 7f, 11f, 19f), 180, 180);
        canvas.DrawPath(arc, stroke);

        canvas.DrawRoundRect(new SKRect(1f, 15f, 3.8f, 24f), 1f, 1f, fill);
        canvas.DrawRoundRect(new SKRect(9.2f, 15f, 12f, 24f), 1f, 1f, fill);
    }

    private static WindowIcon EncodeToWindowIcon(SKBitmap bitmap)
    {
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        using MemoryStream stream = new();
        data.SaveTo(stream);
        stream.Position = 0;
        return new WindowIcon(stream);
    }

    private readonly record struct IconCacheKey(PeripheralSlotType Slot, int Percentage);
}
