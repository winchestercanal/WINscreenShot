using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.App.Settings;

public sealed partial class ShortcutRow(string title, HotkeyGesture gesture, Func<AppSettings, string, AppSettings> set) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text))]
    private HotkeyGesture _gesture = gesture;

    public string Title => title;
    public string Text => Gesture.ToString();
    public AppSettings Apply(AppSettings s) => set(s, Text);
}

/// <param name="pick">Pede uma combinação nova: título, atual e as que os outros atalhos já usam.</param>
public sealed partial class ShortcutsPage(IReadOnlyList<ShortcutRow> rows, Func<string, HotkeyGesture, IReadOnlyList<HotkeyGesture>, HotkeyGesture?> pick) : ObservableObject, ISettingsPage
{
    public string Title => Texts.MenuShortcuts;
    public string Icon => "\uE765";
    public IReadOnlyList<ShortcutRow> Rows => rows;

    [RelayCommand]
    private void Change(ShortcutRow row)
    {
        if (pick(row.Title, row.Gesture, [.. rows.Where(r => r != row).Select(r => r.Gesture)]) is { } gesture) row.Gesture = gesture;
    }

    public AppSettings Apply(AppSettings s) => rows.Aggregate(s, (current, row) => row.Apply(current));
}
