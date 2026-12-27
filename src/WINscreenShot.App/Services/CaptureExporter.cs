using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Settings;
using WINscreenShot.Imaging;

namespace WINscreenShot.App.Services;

public sealed class CaptureExporter(ClipboardService clipboard, Func<AppSettings> settings)
{
    public async Task CopyAsync(PixelBuffer image)
    {
        var (dib, png) = await Task.Run(() => (ImageExporter.ToDib(image), ImageExporter.Encode(image, ImageFormat.Png)));
        await clipboard.SetImageAsync(dib, png);
    }

    public Task CopyTextAsync(string text) => clipboard.SetTextAsync(text);

    public Task<string> SaveAsync(PixelBuffer image) => Task.Run(() =>
    {
        var s = settings();
        Directory.CreateDirectory(s.EffectiveSaveFolder);
        var path = FileNaming.UniquePath(s.EffectiveSaveFolder, SuggestedName, ImageExporter.Extension(s.Format), File.Exists);
        File.WriteAllBytes(path, ImageExporter.Encode(image, s.Format));
        return path;
    });

    public Task SaveToAsync(PixelBuffer image, string path) =>
        Task.Run(() => File.WriteAllBytes(path, ImageExporter.Encode(image, ImageExporter.FormatFromPath(path))));

    public string SuggestedName => FileNaming.Expand(settings().FileNamePattern, DateTime.Now);
    public string SuggestedFolder => settings().EffectiveSaveFolder;
    public ImageFormat PreferredFormat => settings().Format;
}
