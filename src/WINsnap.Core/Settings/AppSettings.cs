using System.Text.Json;
using System.Text.Json.Serialization;
using WINsnap.Core.Annotations;

namespace WINsnap.Core.Settings;

public enum ImageFormat { Png, Jpeg }

public sealed record AppSettings
{
    public string CaptureHotkey { get; init; } = HotkeyGesture.DefaultCapture.ToString();
    /// <summary>Seleciona uma área e copia o texto dela.</summary>
    public string TextHotkey { get; init; } = HotkeyGesture.DefaultText.ToString();
    /// <summary>Null usa Imagens\{nome do app}.</summary>
    public string? SaveFolder { get; init; }
    public string FileNamePattern { get; init; } = AppInfo.Name + "_{yyyy-MM-dd}_{HH-mm-ss}";
    public ImageFormat Format { get; init; } = ImageFormat.Png;
    /// <summary>Últimas escolhas de cada ferramenta.</summary>
    public Dictionary<ToolKind, ToolStyle> ToolStyles { get; init; } = [];

    [JsonIgnore]
    public string EffectiveSaveFolder => string.IsNullOrWhiteSpace(SaveFolder)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), AppInfo.Name)
        : SaveFolder.Replace('/', '\\'); // as caixas de diálogo do Windows recusam barras normais

    [JsonIgnore]
    public HotkeyGesture EffectiveCaptureHotkey =>
        HotkeyGesture.TryParse(CaptureHotkey, out var g) ? g : HotkeyGesture.DefaultCapture;

    [JsonIgnore]
    public HotkeyGesture EffectiveTextHotkey =>
        HotkeyGesture.TryParse(TextHotkey, out var g) ? g : HotkeyGesture.DefaultText;
}

public static class AppPaths
{
    /// <summary>Permite isolar os dados em testes.</summary>
    public const string DataOverrideVariable = "WINSNAP_DATA";

    public static string Data { get; } =
        Environment.GetEnvironmentVariable(DataOverrideVariable) is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name);
}

public sealed class SettingsStore(string folder)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path = Path.Combine(folder, "settings.json");

    public AppSettings Current { get; private set; } = new();

    /// <summary>Carrega as configurações. Um arquivo corrompido é preservado como .bak e volta ao padrão.</summary>
    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_path))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Json) ?? new();
        }
        catch (JsonException)
        {
            File.Copy(_path, _path + ".bak", true);
            Current = new();
        }
        return Current;
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(folder);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Json));
        File.Move(temp, _path, true);
        Current = settings;
    }
}
