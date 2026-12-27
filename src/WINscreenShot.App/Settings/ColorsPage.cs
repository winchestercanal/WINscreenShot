using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINscreenShot.App.Palette;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Colors;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.App.Settings;

/// <param name="clearHistory">Apaga as cores guardadas; só é chamado ao salvar.</param>
public sealed partial class ColorsPage(AppSettings settings, bool hasHistory, Action clearHistory) : ObservableObject, ISettingsPage
{
    private static readonly PixelColor Sample = new(0x1E, 0x90, 0xFF);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RightClick))]
    private ClickAction _leftClick = settings.LeftClick;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Example))]
    private ColorFormat _format = settings.ColorFormat;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClearNote))]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    private bool _clearing;

    public string Title => Texts.PageColors;
    public string Icon => "\uE790";
    public IReadOnlyList<Choice<ClickAction>> Clicks { get; } =
        [new(ClickAction.CopyColor, Texts.ClickCopyColor), new(ClickAction.CaptureWindow, Texts.ClickCaptureWindow)];
    public IReadOnlyList<Choice<ColorFormat>> Formats => ColorFormats.All;
    public string RightClick => string.Format(Texts.RightClickDoes, LeftClick == ClickAction.CopyColor ? Texts.ClickCaptureWindow : Texts.ClickCopyColor);
    public string Example => string.Format(Texts.FileNameExample, ColorText.Format(Sample, Format));
    public string ClearNote => Clearing ? Texts.ColorHistoryClearing : hasHistory ? Texts.ColorHistoryNote : Texts.ColorHistoryEmpty;

    private bool CanClear => hasHistory && !Clearing;

    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear() => Clearing = true;

    public AppSettings Apply(AppSettings s) => s with { LeftClick = LeftClick, ColorFormat = Format };

    public void Commit()
    {
        if (Clearing) clearHistory();
    }
}
