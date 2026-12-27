using System.Text.RegularExpressions;
using WINscreenShot.Core.Annotations;

namespace WINscreenShot.Core.Detection;

/// <summary>
/// Endereços: pelo tipo de logradouro com número, pelo rótulo na mesma linha ou na linha de cima, como em formulários,
/// e a linha seguinte quando o endereço quebra.
/// </summary>
internal static class AddressRules
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.Compiled;
    private const string Name = @"(?:[\p{Lu}\d][\p{L}\d'’.ªº]*|(?:d[aeo]s?|e)(?!\p{L}))";
    private const string Number = @"(?:(?:n[º°o.]?\.? ?)?\d[\d.]*[A-Za-z]?|[Ss] ?/ ?[Nn][º°o]?)(?![\p{L}])";
    private const string State = "(?:AC|AL|AP|AM|BA|CE|DF|ES|GO|MA|MT|MS|MG|PA|PB|PR|PE|PI|RJ|RN|RS|RO|RR|SC|SP|SE|TO)";
    /// <summary>Complemento, bairro, cidade, estado e CEP depois do número.</summary>
    private const string Tail = $@"(?:(?: ?[,;\-–—·•/|] ?| )(?:{Name}|(?:n[º°]|apto?|bloco|casa|sala|andar|km)\.?)(?: {Name})*)*(?:-\d{{3}})?(?:\.{{2,}}|…)?";

    private static readonly Regex Brazilian = new(
        $@"(?<![\p{{L}}\d])(?:(?i:rua|avenida|alameda|travessa|rodovia|estrada|pra[çc]a|largo|ladeira|viela|servid[ãa]o) |(?:R|Av|AV|Al|Tv|Trav|Rod|Estr|P[çc]a?|Lgo)(?:[.,] ?| ))(?:d[aeo]s? )?[\p{{Lu}}\d][\p{{L}}\d'’.ªº]*(?: {Name}){{0,8}} ?[,\-–. ] ?{Number}{Tail}", Options);
    private static readonly Regex English = new(
        @"(?<![\p{L}\d.,/])\d{1,6} (?:[NSEW]\.? )?(?:\p{Lu}[\p{L}'’]+ |\d+(?:st|nd|rd|th) ){1,4}(?:Street|St|Avenue|Ave|Road|Rd|Boulevard|Blvd|Lane|Ln|Drive|Dr|Court|Ct|Place|Pl|Highway|Hwy)\b\.?(?:,? (?:(?:Apt|Suite|Ste|Unit)\.? ?#?|#)\w+)?(?:, ?\p{Lu}[\p{L}.]*(?: [\p{L}.]+)*)*(?:,? [A-Z]{2})?(?: \d{5}(?:-\d{4})?)?", Options);

    private static readonly Regex Label = new(
        @"^\W*(?i:(?:meu |seu )?endere[çc]os?(?: (?:completo|de (?:casa|entrega|cobran[çc]a|correspond[êe]ncia)|residencial|comercial|principal|do (?:trabalho|cliente|titular)))?|logradouro|(?:(?:home|work|street|shipping|billing|mailing) )?address)(?: ?[:：] ?(?<v>.+)| ?[*:]?)$", Options);
    private static readonly Regex Continuation = new(
        $@"\p{{Lu}}[\p{{L}} .'’]+ ?[,\-–/] ?{State}(?![\p{{L}}])|\d{{5}} ?- ?\d{{3}}(?!\d)", Options);

    /// <summary>Trechos da linha que são endereço, com a linha de cima como contexto.</summary>
    /// <param name="above">Texto da linha logo acima, alinhada a esta.</param>
    /// <param name="continues">A linha de cima terminou em um endereço.</param>
    public static IEnumerable<(int Start, int Length)> Find(string text, string? above, bool continues)
    {
        if (Label.Match(text) is { Success: true } own)
        {
            if (own.Groups["v"] is { Success: true } v && LooksLikeAddress(v.Value)) yield return (v.Index, v.Length);
            yield break;
        }
        bool labeled = above is not null && Label.Match(above) is { Success: true } l && !l.Groups["v"].Success && LooksLikeAddress(text);
        if (labeled || continues && Continuation.IsMatch(text))
        {
            yield return (0, text.Length);
            yield break;
        }
        foreach (var m in Brazilian.Matches(text).Concat(English.Matches(text))) yield return (m.Index, m.Length);
    }

    /// <summary>Um rótulo sem valor pode ser seguido por outro campo, que não deve sumir.</summary>
    private static bool LooksLikeAddress(string s) =>
        !s.Contains('@') && !s.Contains("://") && s.Any(char.IsLetter) && (s.Any(char.IsDigit) && s.Contains(' ') || s.Contains(',') || Continuation.IsMatch(s));

    /// <summary>Verdadeiro se a segunda linha vem logo abaixo da primeira, no mesmo bloco.</summary>
    public static bool IsBelow(RectD upper, RectD lower)
    {
        double height = Math.Min(upper.Height, lower.Height);
        return lower.Center.Y > upper.Center.Y + height * 0.5 && lower.Top - upper.Bottom < height * 1.3
            && Math.Abs(lower.Left - upper.Left) < height * 2;
    }
}
