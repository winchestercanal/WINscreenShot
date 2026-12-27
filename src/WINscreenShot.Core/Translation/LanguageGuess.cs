namespace WINscreenShot.Core.Translation;

/// <summary>Palpite do idioma de origem, para modelos locais que exigem essa informação. Os provedores online detectam sozinhos.</summary>
public static class LanguageGuess
{
    private static readonly (string Code, string Name, HashSet<string> Words)[] Latin =
    [
        ("en", "English", Set("the and of to in is you that it for on are with as this be at have or not your from by can will")),
        ("pt", "Portuguese", Set("o a de que e do da em um para com não uma os no se na por mais as dos como mas ao você sua ou é são está")),
        ("es", "Spanish", Set("el la de que y en un los se del las por con no una su para es al lo como más pero sus usted está son")),
        ("fr", "French", Set("le la les de des et en un une du est que pour dans qui sur pas au avec ce il vous plus par sont votre")),
        ("de", "German", Set("der die und in den von zu das mit sich des auf für ist im dem nicht ein eine als auch es an sie wird")),
        ("it", "Italian", Set("il di che e la in un per è una sono con non si da come del della le dei nel al alla più questo gli")),
    ];

    /// <returns>Inglês quando não há sinal suficiente.</returns>
    public static (string Code, string Name) Guess(string text)
    {
        if (text.Any(c => c is >= '\u3040' and <= '\u30FF')) return ("ja", "Japanese");
        if (text.Any(c => c is >= '\uAC00' and <= '\uD7AF')) return ("ko", "Korean");
        if (text.Any(c => c is >= '\u4E00' and <= '\u9FFF')) return ("zh-Hans", "Chinese");
        if (text.Any(c => c is >= '\u0400' and <= '\u04FF')) return ("ru", "Russian");
        var words = text.ToLowerInvariant().Split([' ', '\n', '\r', '\t', '.', ',', ';', ':', '!', '?', '(', ')', '"'], StringSplitOptions.RemoveEmptyEntries);
        var best = Latin.Select(l => (l.Code, l.Name, Score: words.Count(l.Words.Contains))).MaxBy(l => l.Score);
        return best.Score == 0 ? ("en", "English") : (best.Code, best.Name);
    }

    private static HashSet<string> Set(string words) => [.. words.Split(' ')];
}
