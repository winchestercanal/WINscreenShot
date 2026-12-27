using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.App.Settings;

public sealed partial class SettingsViewModel(IReadOnlyList<ISettingsPage> pages, Action<Func<AppSettings, AppSettings>> save) : ObservableObject
{
    [ObservableProperty] private ISettingsPage _selected = pages[0];

    public IReadOnlyList<ISettingsPage> Pages => pages;

    public event Action? CloseRequested;

    [RelayCommand]
    private void Save()
    {
        if (pages.FirstOrDefault(p => !p.Validate()) is { } invalid)
        {
            Selected = invalid;
            return;
        }
        // Parte do que vale agora: uma captura feita com a janela aberta também salva escolhas.
        save(current => pages.Aggregate(current, (s, page) => page.Apply(s)));
        foreach (var page in pages) page.Commit();
        CloseRequested?.Invoke();
    }
}
