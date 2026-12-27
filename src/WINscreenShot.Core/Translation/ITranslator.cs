namespace WINscreenShot.Core.Translation;

/// <param name="Texts">Um texto para cada um enviado, na mesma ordem.</param>
/// <param name="SourceLanguage">Código do idioma detectado, quando o provedor informa.</param>
public sealed record TranslationResult(IReadOnlyList<string> Texts, string? SourceLanguage);

/// <summary>Provedor de tradução. Recebe só texto; a imagem nunca passa por aqui.</summary>
public interface ITranslator
{
    string Name { get; }

    /// <returns>Para onde o texto vai na internet ou na rede, ou nulo se ele não sai deste PC.</returns>
    /// <exception cref="TranslationException" />
    Task<string?> GetOnlineDestinationAsync(CancellationToken cancel);

    /// <exception cref="TranslationException" />
    Task<TranslationResult> TranslateAsync(IReadOnlyList<string> texts, Language target, CancellationToken cancel);
}

public enum TranslationError { Unreachable, Timeout, InvalidKey, QuotaExceeded, TooManyRequests, TooLong, ModelMissing, BadResponse, Service }

/// <summary>A mensagem é técnica e vai para o log: nunca inclui o texto traduzido nem a chave.</summary>
public sealed class TranslationException(TranslationError error, string detail, Exception? inner = null) : Exception($"{error}: {detail}", inner)
{
    public TranslationError Error => error;
}

/// <param name="Code">BCP-47.</param>
/// <param name="EnglishName">Usado nas instruções dos modelos locais.</param>
public sealed record Language(string Code, string Name, string EnglishName, string DeepL)
{
    /// <summary>Idiomas de destino oferecidos.</summary>
    public static readonly IReadOnlyList<Language> Targets =
    [
        new("pt-BR", "Português (Brasil)", "Brazilian Portuguese", "PT-BR"),
        new("en-US", "Inglês", "English", "EN-US"),
        new("es", "Espanhol", "Spanish", "ES"),
        new("fr", "Francês", "French", "FR"),
        new("de", "Alemão", "German", "DE"),
        new("it", "Italiano", "Italian", "IT"),
        new("ja", "Japonês", "Japanese", "JA"),
        new("ko", "Coreano", "Korean", "KO"),
        new("zh-Hans", "Chinês simplificado", "Simplified Chinese", "ZH-HANS"),
        new("ru", "Russo", "Russian", "RU"),
    ];

    public static Language Find(string? code) => Targets.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase)) ?? Targets[0];
}
