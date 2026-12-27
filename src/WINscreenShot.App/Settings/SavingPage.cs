using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Settings;
using WINscreenShot.Imaging;

namespace WINscreenShot.App.Settings;

/// <param name="pickFolder">Abre a escolha de pasta a partir da atual.</param>
public sealed partial class SavingPage(AppSettings settings, Func<string, string?> pickFolder) : ObservableObject, ISettingsPage
{
    private static readonly string DefaultFolder = new AppSettings().EffectiveSaveFolder;

    [ObservableProperty] private string _folder = settings.EffectiveSaveFolder;
    [ObservableProperty] private string? _message;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Example))]
    private string _pattern = settings.FileNamePattern;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Example))]
    private ImageFormat _format = settings.Format;

    [ObservableProperty] private bool _saveOnCopy = settings.SaveOnCopy;
    [ObservableProperty] private bool _copyOnSave = settings.CopyOnSave;
    [ObservableProperty] private bool _notifySaved = settings.NotifySaved;

    public string Title => Texts.PageSaving;
    public string Icon => "\uE74E";
    public IReadOnlyList<Choice<ImageFormat>> Formats { get; } =
        [new(ImageFormat.Png, Texts.FormatPng), new(ImageFormat.Jpeg, Texts.FormatJpeg), new(ImageFormat.Webp, Texts.FormatWebp)];
    public string Example => string.Format(Texts.FileNameExample, FileNaming.Expand(Pattern, DateTime.Now) + ImageExporter.Extension(Format));

    [RelayCommand]
    private void Browse()
    {
        if (pickFolder(Folder) is { } chosen) Folder = chosen;
    }

    public bool Validate()
    {
        bool valid = string.IsNullOrWhiteSpace(Folder) || Path.IsPathFullyQualified(Folder.Trim()) && Folder.IndexOfAny(Path.GetInvalidPathChars()) < 0;
        Message = valid ? null : Texts.FolderInvalid;
        return valid;
    }

    public AppSettings Apply(AppSettings s) => s with
    {
        SaveFolder = Folder.Trim() is { Length: > 0 } f && !string.Equals(f, DefaultFolder, StringComparison.OrdinalIgnoreCase) ? f : null,
        FileNamePattern = Pattern.Trim() is { Length: > 0 } p ? p : new AppSettings().FileNamePattern,
        Format = Format,
        SaveOnCopy = SaveOnCopy,
        CopyOnSave = CopyOnSave,
        NotifySaved = NotifySaved,
    };
}
