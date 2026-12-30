using Avalonia.Media;
using Bzb.Domain.Models;
using SkiaSharp;

namespace Bzb.App.Tray;

internal static class DeviceColorPalette
{
    public static IReadOnlyList<DeviceColorPreset> AllPresets { get; } =
    [
        DeviceColorPreset.White,
        DeviceColorPreset.Blue,
        DeviceColorPreset.Emerald,
        DeviceColorPreset.Amber,
        DeviceColorPreset.Rose,
        DeviceColorPreset.Violet,
        DeviceColorPreset.Cyan,
        DeviceColorPreset.Slate
    ];

    public static Color ToAvaloniaColor(DeviceColorPreset preset) =>
        preset switch
        {
            DeviceColorPreset.White => Color.Parse("#F4F4F5"),
            DeviceColorPreset.Blue => Color.Parse("#3B82F6"),
            DeviceColorPreset.Emerald => Color.Parse("#10B981"),
            DeviceColorPreset.Amber => Color.Parse("#F59E0B"),
            DeviceColorPreset.Rose => Color.Parse("#F43F5E"),
            DeviceColorPreset.Violet => Color.Parse("#8B5CF6"),
            DeviceColorPreset.Cyan => Color.Parse("#06B6D4"),
            DeviceColorPreset.Slate => Color.Parse("#94A3B8"),
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Cor padrão não suportada.")
        };

    public static SKColor ToSkiaColor(DeviceColorPreset preset)
    {
        Color color = ToAvaloniaColor(preset);
        return new SKColor(color.R, color.G, color.B, color.A);
    }

    public static string GetSlotLabel(PeripheralSlotType slot) =>
        slot switch
        {
            PeripheralSlotType.Mouse => "Mouse",
            PeripheralSlotType.Keyboard => "Teclado",
            PeripheralSlotType.Headset => "Headset",
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "Categoria inválida.")
        };

    public static void ApplyGlobalAccentColor(DeviceColorPreset preset)
    {
        if (Avalonia.Application.Current is not { } app)
        {
            return;
        }

        Color accent = ToAvaloniaColor(preset);
        app.Resources["SystemAccentColor"] = accent;
        app.Resources["SystemAccentColorDark1"] = accent;
        app.Resources["SystemAccentColorDark2"] = accent;
        app.Resources["SystemAccentColorDark3"] = accent;
        app.Resources["SystemAccentColorLight1"] = accent;
        app.Resources["SystemAccentColorLight2"] = accent;
        app.Resources["SystemAccentColorLight3"] = accent;
    }
}
