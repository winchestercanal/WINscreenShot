using System.Text.Json;
using System.Text.Json.Serialization;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Colors;
using WINscreenShot.Core.Detection;
using WINscreenShot.Core.Overlay;

namespace WINscreenShot.Core.Settings;

public enum ImageFormat { Png, Jpeg, Webp }

public enum AppTheme { System, Light, Dark }

public enum TranslationProvider { DeepL, Ollama }

public sealed record AppSettings
{
    public string CaptureHotkey { get; init; } = HotkeyGesture.DefaultCapture.ToString();
    /// <summary>Seleciona uma área e copia o texto dela.</summary>
    public string TextHotkey { get; init; } = HotkeyGesture.DefaultText.ToString();
    /// <summary>Seleciona uma área e traduz o texto dela.</summary>
    public string TranslateHotkey { get; init; } = HotkeyGesture.DefaultTranslate.ToString();
    /// <summary>Null usa Imagens\{nome do app}.</summary>
    public string? SaveFolder { get; init; }
    public string FileNamePattern { get; init; } = AppInfo.Name + "_{yyyy-MM-dd}_{HH-mm-ss}";
    public ImageFormat Format { get; init; } = ImageFormat.Png;
    /// <summary>Copiar também salva na pasta de capturas.</summary>
    public bool SaveOnCopy { get; init; }
    /// <summary>Salvar também copia a imagem.</summary>
    public bool CopyOnSave { get; init; }
    public bool NotifySaved { get; init; } = true;
    public AppTheme Theme { get; init; }
    /// <summary>O que o clique esquerdo faz antes de haver seleção; o direito faz a outra ação.</summary>
    public ClickAction LeftClick { get; init; }
    public ColorFormat ColorFormat { get; init; }
    /// <summary>Últimas escolhas de cada ferramenta.</summary>
    public Dictionary<ToolKind, ToolStyle> ToolStyles { get; init; } = [];
    /// <summary>Como os dados sensíveis são ocultados. A tarja é a opção que não pode ser revertida.</summary>
    public ToolKind SensitiveEffect { get; init; } = ToolKind.Bar;
    /// <summary>Categorias que não são ocultadas automaticamente.</summary>
    public HashSet<SensitiveKind> SensitiveOff { get; init; } = [];
    /// <summary>Termos sempre ocultados.</summary>
    public List<string> SensitiveTerms { get; init; } = [];
    /// <summary>Expressões regulares do usuário.</summary>
    public List<string> SensitivePatterns { get; init; } = [];

    public TranslationProvider TranslationProvider { get; init; }
    /// <summary>Código do idioma de destino.</summary>
    public string TranslationTarget { get; init; } = "pt-BR";
    /// <summary>Chave do DeepL criptografada com DPAPI, em Base64.</summary>
    public string? DeepLKey { get; init; }
    public string OllamaServer { get; init; } = "http://127.0.0.1:11434";
    public string OllamaModel { get; init; } = "";
    /// <summary>Destinos para os quais o usuário já permitiu enviar texto.</summary>
    public List<string> OnlineConsent { get; init; } = [];

    [JsonIgnore]
    public string EffectiveSaveFolder => string.IsNullOrWhiteSpace(SaveFolder)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), AppInfo.Name)
        : SaveFolder.Replace('/', '\\'); // as caixas de diálogo do Windows recusam barras normais

    [JsonIgnore]
    public HotkeyGesture EffectiveCaptureHotkey =>
        HotkeyGesture.TryParse(CaptureHotkey, out var g) ? g : HotkeyGesture.DefaultCapture;

    [JsonIgnore]
    public ToolKind EffectiveSensitiveEffect => SensitiveEffect.IsRedaction() ? SensitiveEffect : ToolKind.Bar;

    [JsonIgnore]
    public HotkeyGesture EffectiveTranslateHotkey =>
        HotkeyGesture.TryParse(TranslateHotkey, out var g) ? g : HotkeyGesture.DefaultTranslate;

    [JsonIgnore]
    public HotkeyGesture EffectiveTextHotkey =>
        HotkeyGesture.TryParse(TextHotkey, out var g) ? g : HotkeyGesture.DefaultText;
}

public static class AppPaths
{
    /// <summary>Permite isolar os dados em testes.</summary>
    public const string DataOverrideVariable = "WINSCREENSHOT_DATA";

    /// <summary>Com esta pasta ao lado do programa, ele é portátil: os dados ficam nela.</summary>
    public const string PortableFolder = "Dados";

    public static string Data { get; } = Resolve(Environment.GetEnvironmentVariable(DataOverrideVariable), AppContext.BaseDirectory);

    public static string Resolve(string? custom, string programFolder)
    {
        if (!string.IsNullOrEmpty(custom)) return custom;
        string portable = Path.Combine(programFolder, PortableFolder);
        return Directory.Exists(portable) ? portable : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name);
    }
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
