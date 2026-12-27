using WINscreenShot.Core.Settings;
using WINscreenShot.Core.Translation;

namespace WINscreenShot.Translation;

/// <summary>Cria o provedor escolhido nas configurações.</summary>
public sealed class TranslatorFactory
{
    // Sem redirecionamento: a chave e o texto só vão para o endereço configurado.
    private readonly HttpClient _online = new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
    private readonly HttpClient _local = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = Timeout.InfiniteTimeSpan };

    /// <returns>Nulo se falta a chave ou o modelo.</returns>
    public ITranslator? Create(AppSettings settings) => settings.TranslationProvider switch
    {
        TranslationProvider.Ollama => ParseServer(settings.OllamaServer) is { } server && settings.OllamaModel.Length > 0
            ? new OllamaTranslator(_local, server, settings.OllamaModel) : null,
        _ => SecretProtector.Unprotect(settings.DeepLKey) is { Length: > 0 } key ? new DeepLTranslator(_online, key) : null,
    };

    public Task<IReadOnlyList<OllamaModel>> ListModelsAsync(Uri server, CancellationToken cancel) => OllamaTranslator.ListModelsAsync(_local, server, cancel);

    public static Uri? ParseServer(string text)
    {
        text = text.Trim();
        if (!text.Contains("://")) text = "http://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Length > 0 ? uri : null;
    }
}
