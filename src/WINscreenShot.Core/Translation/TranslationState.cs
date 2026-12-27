namespace WINscreenShot.Core.Translation;

public enum TranslationPhase
{
    Reading,
    /// <summary>Nenhum provedor configurado.</summary>
    Setup,
    /// <summary>Esperando o usuário permitir o envio do texto para fora do PC.</summary>
    Consent,
    Translating,
    Done,
    /// <summary>A área não tem texto.</summary>
    Empty,
    Failed,
}

/// <param name="Texts">Traduções na ordem dos blocos; vazio antes de terminar.</param>
/// <param name="Detail">Destino do texto (Consent) ou mensagem de erro (Failed).</param>
public sealed record TranslationState(TranslationPhase Phase, IReadOnlyList<TextBlock> Blocks, IReadOnlyList<string> Texts, string? Provider = null, string? Detail = null)
{
    public static readonly TranslationState Reading = new(TranslationPhase.Reading, [], []);

    public string Original => string.Join(Environment.NewLine + Environment.NewLine, Blocks.Select(b => b.Text).Where(t => t.Length > 0));
    public string Translated => string.Join(Environment.NewLine + Environment.NewLine, Texts.Where(t => t.Length > 0));
}
