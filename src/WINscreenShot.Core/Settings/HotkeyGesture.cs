namespace WINscreenShot.Core.Settings;

[Flags]
public enum HotkeyModifiers { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

/// <summary>Atalho global. VirtualKey é o código de tecla do Windows.</summary>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)
{
    public const int PrintScreenKey = 0x2C;

    public static readonly HotkeyGesture DefaultCapture = new(HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 'S');
    public static readonly HotkeyGesture DefaultText = new(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 'T');
    public static readonly HotkeyGesture DefaultTranslate = new(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 'G');

    public bool IsPrintScreen => VirtualKey == PrintScreenKey;

    /// <summary>Teclas comuns exigem Ctrl, Alt ou Win para não atrapalhar a digitação.</summary>
    public bool IsValid => KeyName(VirtualKey) is not null &&
        (IsPrintScreen || VirtualKey is >= 0x70 and <= 0x87 || (Modifiers & ~HotkeyModifiers.Shift) != 0);

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(KeyName(VirtualKey) ?? "?");
        return string.Join("+", parts);
    }

    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var mods = HotkeyModifiers.None;
        int key = 0;
        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries))
        {
            if (Enum.TryParse<HotkeyModifiers>(raw, true, out var m) && m != 0 && !char.IsDigit(raw[0])) { mods |= m; continue; }
            if (key != 0) return false;
            key = Enumerable.Range(1, 254).FirstOrDefault(k => string.Equals(KeyName(k), raw, StringComparison.OrdinalIgnoreCase));
            if (key == 0) return false;
        }
        var g = new HotkeyGesture(mods, key);
        if (!g.IsValid) return false;
        gesture = g;
        return true;
    }

    private static string? KeyName(int vk) => vk switch
    {
        PrintScreenKey => "PrintScreen",
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => $"F{vk - 0x6F}",
        >= 0x60 and <= 0x69 => $"Num{vk - 0x60}",
        0x20 => "Space",
        0x2D => "Insert",
        0x24 => "Home",
        0x23 => "End",
        0x21 => "PageUp",
        0x22 => "PageDown",
        _ => null,
    };
}
