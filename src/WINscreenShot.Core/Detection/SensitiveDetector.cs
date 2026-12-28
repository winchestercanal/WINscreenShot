using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Ocr;

namespace WINscreenShot.Core.Detection;

/// <summary>
/// Encontra dados sensíveis no texto do OCR. Tolera trocas comuns (O e 0, l e 1), espaços a mais e dados divididos em
/// várias palavras. Na dúvida prefere ocultar: remover uma marca a mais é um clique, e um dado exposto não volta.
/// </summary>
/// <param name="terms">Termos sempre ocultados.</param>
/// <param name="patterns">Expressões regulares do usuário. As inválidas são ignoradas.</param>
public sealed class SensitiveDetector(IEnumerable<string>? terms = null, IEnumerable<string>? patterns = null)
{
    /// <summary>Dígito, ou letra que o OCR costuma ler no lugar dele.</summary>
    private const string D = @"[\dOoQIl|SBZ]";
    /// <summary>Primeiro dígito de um número: não pode ser o fim de uma palavra nem o artigo "o".</summary>
    private const string First = @"(?:(?<!\d)\d|(?<![A-Za-z\d])(?!o )[OoQIl|SBZ])";
    private const string H = "[0-9A-Fa-fOoQIl|SZ]";
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.Compiled;

    private readonly string[] _terms = [.. (terms ?? []).Select(t => Fold(t, out _)).Where(t => t.Length >= 2)];
    private readonly Regex[] _patterns = [.. (patterns ?? []).Select(TryParsePattern).OfType<Regex>()];

    private readonly record struct Span(int Start, int Length)
    {
        public int End => Start + Length;
        public bool Overlaps(Span o) => Start < o.End && o.Start < End;
    }

    /// <summary>Compila uma expressão do usuário com limite de tempo, ou devolve nulo se ela for inválida.</summary>
    public static Regex? TryParsePattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return null;
        try { return new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)); }
        catch (ArgumentException) { return null; }
    }

    public IReadOnlyList<Detection> Detect(OcrResult result)
    {
        var found = new List<Detection>();
        for (int i = 0; i < result.Lines.Count; i++)
        {
            var line = new LineText(result.Lines[i]);
            var taken = new List<Span>();
            // A ordem importa: o primeiro que reconhece um trecho fica com ele.
            foreach (var (kind, spans) in Rules(line.Text))
                foreach (var s in spans)
                {
                    if (s.Length <= 0 || taken.Exists(t => t.Overlaps(s))) continue;
                    taken.Add(s);
                    found.Add(new(kind, line.BoundsOf(s.Start, s.Length), i, s.Start, s.Length));
                }
        }
        AddSeparatedSecrets(result, found);
        AddAddresses(result, found);
        return found;
    }

    /// <summary>Em formulários e tabelas o OCR entrega o rótulo e a senha como linhas separadas: ela está à direita ou logo abaixo.</summary>
    private static void AddSeparatedSecrets(OcrResult result, List<Detection> found)
    {
        var lines = result.Lines.Select((l, i) => (Text: new LineText(l), l.Bounds, Index: i)).Where(l => l.Text.Text.Length > 0).ToList();
        foreach (var label in lines)
        {
            if (SecretLabel.Match(label.Text.Text) is not { Success: true } m) continue;
            var right = lines.Where(l => IsRightOf(label.Bounds, l.Bounds)).OrderBy(l => l.Bounds.Left).Take(1);
            var below = lines.Where(l => AddressRules.IsBelow(label.Bounds, l.Bounds)).OrderBy(l => l.Bounds.Top).Take(1);
            // Só dois-pontos com o valor ao lado dispensam a mistura de letras e números: "Senha" sozinho costuma vir antes de um botão.
            _ = right.Any(l => Add(l, m.Groups["sep"].Success && m.Groups["w"].Success)) || below.Any(l => Add(l, false));
        }

        bool Add((LineText Text, RectD Bounds, int Index) line, bool anyWord)
        {
            if (FirstWord.Match(line.Text.Text) is not { Success: true } m) return false;
            var v = m.Groups["v"];
            bool mixed = v.Length >= 6 && v.Value.Any(char.IsDigit) && v.Value.Any(char.IsLetter);
            if (NotSecrets.Contains(v.Value.TrimEnd('.', '!')) || !v.Value.Any(char.IsLetterOrDigit) || !mixed && !anyWord) return false;
            if (!found.Exists(d => d.Line == line.Index && d.Start < v.Index + v.Length && v.Index < d.Start + d.Length))
                found.Add(new(SensitiveKind.Secret, line.Text.BoundsOf(v.Index, v.Length), line.Index, v.Index, v.Length));
            return true;
        }
    }

    /// <summary>Na mesma altura, à direita e sem um vão maior que o de uma coluna.</summary>
    private static bool IsRightOf(RectD label, RectD value)
    {
        double height = label.Bottom - label.Top;
        return value.Left >= label.Right && value.Left - label.Right <= height * 20
            && Math.Abs(value.Center.Y - label.Center.Y) <= Math.Max(height, value.Bottom - value.Top) / 2;
    }

    /// <summary>Vem por último e cobre só o que sobrou: um CEP ou termo no meio não pode deixar o resto do endereço à vista.</summary>
    private static void AddAddresses(OcrResult result, List<Detection> found)
    {
        var lines = result.Lines.Select((l, i) => (Text: new LineText(l), l.Bounds, Index: i)).Where(l => l.Text.Text.Length > 0).OrderBy(l => l.Bounds.Center.Y).ToList();
        var addresses = new HashSet<int>();
        foreach (var line in lines)
        {
            var above = lines.LastOrDefault(l => AddressRules.IsBelow(l.Bounds, line.Bounds));
            foreach (var (start, length) in AddressRules.Find(line.Text.Text, above.Text?.Text, above.Text is not null && addresses.Contains(above.Index)))
            {
                addresses.Add(line.Index);
                int at = start, end = start + length;
                foreach (var t in found.Where(d => d.Line == line.Index && d.Start < end && d.Start + d.Length > start).OrderBy(d => d.Start).ToList())
                {
                    Add(at, t.Start);
                    at = Math.Max(at, t.Start + t.Length);
                }
                Add(at, end);

                void Add(int from, int to)
                {
                    if (to <= from || !line.Text.Text.AsSpan(from, to - from).ContainsAnyExcept(" ,.;:-–—/")) return;
                    found.Add(new(SensitiveKind.Address, line.Text.BoundsOf(from, to - from), line.Index, from, to - from));
                }
            }
        }
    }

    private IEnumerable<(SensitiveKind, IEnumerable<Span>)> Rules(string text)
    {
        yield return (SensitiveKind.Custom, Custom(text));
        yield return (SensitiveKind.Email, Scan(Email, text, _ => true));
        yield return (SensitiveKind.Secret, Tokens(text));
        yield return (SensitiveKind.PixKey, Scan(Uuid, text, _ => true));
        yield return (SensitiveKind.ProductKey, Scan(ProductKey, text, m => m.Value.Any(char.IsAsciiDigit)));
        yield return (SensitiveKind.MacAddress, Scan(Mac, text, m => m.Value.Any(char.IsAsciiDigit)));
        yield return (SensitiveKind.Document, Documents(text));
        yield return (SensitiveKind.Card, Scan(Card, text, IsCard));
        yield return (SensitiveKind.IpAddress, Scan(IPv4, text, IsIPv4).Concat(Scan(IPv6, text, IsIPv6)));
        yield return (SensitiveKind.Phone, Phones(text));
        yield return (SensitiveKind.PostalCode, Scan(Cep, text, MostlyDigits).Concat(Scan(LabeledCep, text, MostlyDigits)));
        yield return (SensitiveKind.UserName, Scan(UserPath, text, m => !SharedProfiles.Contains(m.Groups["v"].Value)));
        yield return (SensitiveKind.Secret, Scan(LabeledSecret, text, IsSecretValue));
    }

    /// <summary>Percorre todos os inícios possíveis: um trecho recusado não esconde outro que comece dentro dele.</summary>
    private static IEnumerable<Span> Scan(Regex regex, string text, Func<Match, bool> accept)
    {
        for (int at = 0; at < text.Length;)
        {
            var m = regex.Match(text, at);
            if (!m.Success) yield break;
            if (!accept(m)) { at = m.Index + 1; continue; }
            var v = m.Groups["v"] is { Success: true } g ? g : (Group)m;
            yield return new(v.Index, v.Length);
            at = Math.Max(m.Index + 1, v.Index + v.Length);
        }
    }

    // ---- Dígitos ----

    private static string Digits(string s)
    {
        var digits = new StringBuilder();
        foreach (char c in s)
            if (ToDigit(c) is var d and not '\0') digits.Append(d);
        return digits.ToString();
    }

    private static char ToDigit(char c) => c switch
    {
        >= '0' and <= '9' => c,
        'O' or 'o' or 'Q' => '0',
        'I' or 'l' or '|' => '1',
        'S' => '5',
        'B' => '8',
        'Z' => '2',
        _ => '\0',
    };

    /// <summary>Evita que palavras formadas por letras parecidas com números virem dados.</summary>
    private static bool MostlyDigits(Match m) => MostlyDigits(m.Groups["v"] is { Success: true } g ? g.Value : m.Value);

    private static bool MostlyDigits(string s) => s.Count(char.IsAsciiDigit) * 10 >= Digits(s).Length * 6;

    // ---- Documentos ----

    private static readonly Regex Cpf = new($@"{First}(?:[ .,\-]{{0,3}}{D}){{10}}(?!\d)", Options);
    private static readonly Regex FormattedCpf = new($@"{First}{D}{{2}} ?[.,] ?{D}{{3}} ?[.,] ?{D}{{3}} ?[\-.] ?{D}{{2}}(?!\d)", Options);
    private static readonly Regex Cnpj = new($@"{First}(?:[ .,\-/]{{0,3}}{D}){{13}}(?!\d)", Options);
    private static readonly Regex CnpjLetters = new($@"(?<![A-Za-z0-9])[A-Z\d]{{2}}[.,] ?[A-Z\d]{{3}}[.,] ?[A-Z\d]{{3}} ?/ ?[A-Z\d]{{4}} ?- ?{D}{{2}}(?!\d)", Options);
    /// <summary>Com o rótulo ao lado vale mesmo sem o dígito conferir: o OCR pode ter trocado um número.</summary>
    private static readonly Regex LabeledDocument = new($@"(?i:C ?P ?F|CNP[J)])(?:/MF)? ?(?:n[º°o]\.?)? ?[:\-]? ?(?<v>{D}(?:[ .,\-/]{{0,2}}{D}){{10,14}})(?!\d)", Options);

    private static IEnumerable<Span> Documents(string text) =>
        Scan(Cnpj, text, m => MostlyDigits(m) && Validators.IsCnpj(Digits(m.Value)))
            .Concat(Scan(CnpjLetters, text, m => Validators.IsCnpj(Compact(m.Value)[..12] + Digits(Compact(m.Value)[12..]))))
            .Concat(Scan(FormattedCpf, text, m => MostlyDigits(m) && Validators.IsCpf(Digits(m.Value))))
            .Concat(Scan(Cpf, text, m => MostlyDigits(m) && Validators.IsCpf(Digits(m.Value))))
            .Concat(Scan(LabeledDocument, text, MostlyDigits));

    private static string Compact(string s) => string.Concat(s.Where(char.IsAsciiLetterOrDigit));

    // ---- Cartão ----

    private static readonly Regex Card = new($@"(?<![.,]){First}(?:[ \-]{{0,2}}{D}){{12,18}}(?!\d)", Options);

    private static bool IsCard(Match m)
    {
        var digits = Digits(m.Value);
        return MostlyDigits(m) && digits[0] is >= '2' and <= '6' && digits.Distinct().Count() > 1 && Validators.IsLuhn(digits);
    }

    // ---- Telefones e CEP ----

    private static readonly Regex Brazilian = new(
        $@"(?<![\d.,/\-])(?:\+? ?5 ?5[ .\-]{{0,2}})?(?:[(\[{{] ?)?0?(?<ddd>{D} ?{D}) ?[)\]}}]?[ .\-]{{0,3}}(?<n>(?:9[ .\-]?)?{D}{{4}}[ .\-]{{0,3}}{D}{{4}})(?!\d|[.,/\-]\d)", Options);
    private static readonly Regex LocalMobile = new($@"(?<![\d.,/\-])9 ?{D}{{4}} ?- ?{D}{{4}}(?![\d\-])", Options);
    private static readonly Regex LabeledPhone = new($@"(?i:tel(?:efone)?|fone|cel(?:ular)?|whats(?:app)?|phone|mobile)\.? ?[:\-]? ?(?<v>[+(]?{D}(?:[ .()\-]{{0,2}}{D}){{7,14}})(?!\d)", Options);
    private static readonly Regex International = new($@"\+ ?[1-9](?:[ .()\-]{{0,2}}{D}){{7,14}}(?!\d)", Options);
    private static readonly Regex NorthAmerican = new($@"(?<![\d\-])(?:\({D}{{3}}\) ?|{D}{{3}}-){D}{{3}} ?[-.] ?{D}{{4}}(?![\d\-])", Options);
    private static readonly Regex Cep = new($@"(?<![\d.,/\-]){D}{{2}}[.,]? ?{D}{{3}} ?- ?{D}{{3}}(?![\d\-/])", Options);
    private static readonly Regex LabeledCep = new($@"(?i:CEP) ?:? ?(?<v>{D}{{2}}[.,]?{D}{{3}}[ \-]{{0,2}}{D}{{3}})(?!\d)", Options);

    private static IEnumerable<Span> Phones(string text) =>
        Scan(International, text, MostlyDigits)
            .Concat(Scan(Brazilian, text, IsBrazilian))
            .Concat(Scan(LabeledPhone, text, MostlyDigits))
            .Concat(Scan(NorthAmerican, text, MostlyDigits))
            .Concat(Scan(LocalMobile, text, MostlyDigits));

    private static bool IsBrazilian(Match m)
    {
        string number = Digits(m.Groups["n"].Value);
        if (!MostlyDigits(m) || !Validators.IsAreaCode(Digits(m.Groups["ddd"].Value))) return false;
        if (number.Length == 9) return number[0] == '9';
        // Dez dígitos corridos costumam ser um código qualquer; o fixo precisa ter cara de telefone.
        return number[0] is >= '2' and <= '5' && m.Value.IndexOfAny(['(', '-', '+']) >= 0;
    }

    // ---- Rede ----

    private static readonly Regex IPv4 = new($@"(?<![\d.,]){D}{{1,3}}(?: ?[.,] ?{D}{{1,3}}){{3}}(?!\d|[.,]\d)", Options);
    private static readonly Regex IPv6 = new(@"(?<![\w:.])[0-9A-Fa-fOlI]{0,4}(?:: ?[0-9A-Fa-fOlI]{0,4}){2,7}(?![\w:])", Options);
    private static readonly Regex Mac = new($@"(?<!{H}[:\-])(?:{H}{{2}}(?: ?[:;.\-] ?{H}{{2}}){{5}}(?![:\-])|(?<!\w){H}{{4}}\.{H}{{4}}\.{H}{{4}}(?!\w))", Options);
    private static readonly Regex VersionBefore = new(@"(?i:vers[ãa]o|version|\bv)\.? ?$", Options);

    private static bool IsIPv4(Match m)
    {
        if (!m.Value.Contains('.') || !MostlyDigits(m)) return false;
        int[] parts = [.. m.Value.Split('.', ',').Select(p => int.Parse(Digits(p), CultureInfo.InvariantCulture))];
        bool harmless = parts[0] == 127 || parts.All(p => p == 0);
        return parts.All(p => p <= 255) && !harmless && !VersionBefore.IsMatch(m.Result("$`"));
    }

    private static bool IsIPv6(Match m)
    {
        var s = m.Value.Replace(" ", "").Replace('O', '0').Replace('l', '1').Replace('I', '1');
        // O OCR pode comer um dos dois-pontos de "::"; cinco grupos ou mais, com algum longo, já não são hora nem MAC.
        var groups = s.Split(':');
        if (groups.Length is >= 5 and < 8 && !s.Contains("::") && groups.Any(g => g.Length >= 3)) return true;
        return (s.Contains("::") || groups.Length == 8) && s.Count(char.IsAsciiHexDigit) >= 3
            && IPAddress.TryParse(s, out var ip) && !IPAddress.IsLoopback(ip);
    }

    // ---- E-mail, chaves e usuário ----

    /// <summary>Espaço em torno do ponto só é aceito antes de terminações conhecidas, para não engolir a frase seguinte.</summary>
    private static readonly Regex Email = new(
        @"[\w.+\-]+ ?[@©] ?[A-Za-z0-9](?:[\w\-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9\-]{2,}| ?[.,] ?(?:com|net|org|gov|edu|br|io|app|dev|co|me|pt|us|uk)\b)+", Options);

    private const string HexLoose = "[0-9A-Fa-fOoIlSQ]";
    private static readonly Regex Uuid = new(
        $@"(?<![A-Za-z0-9]){HexLoose}{{7,9}}(?: ?[-–—] ?{HexLoose}{{3,5}}){{3}} ?[-–—] ?{HexLoose}{{10,13}}", Options);
    private static readonly Regex ProductKey = new(@"(?<![A-Za-z0-9])[A-Z0-9lo]{5}(?: ?[-–—] ?[A-Z0-9lo]{5}){4}(?![A-Za-z0-9])", Options);

    private static readonly Regex KnownToken = new(
        @"(?<![A-Za-z0-9])(?:[sr]k[-_ ](?:live|test|ant|proj)[-_ ]|[sr]k-|gh[pousr][_ ]|github[_ ]pat[_ ]|glpat[-_ ]|xox[abeprs]-|hf[_ ]|npm[_ ]|pypi-|whsec[_ ]|shpat[_ ]|SG\.|ya29\.|A[KS][Il1]A(?=[A-Z0-9]{16})|A[Il1]za|eyJ)[A-Za-z0-9_.\-/+=]{12,}", Options);
    private static readonly Regex LongToken = new(@"(?<![\w/+=\-])[A-Za-z0-9_\-+/=]{32,}(?![\w/+=\-])", Options);
    private static readonly Regex Continuation = new(@"\G ?[A-Za-z0-9_.\-/+=]+", Options);

    private static IEnumerable<Span> Tokens(string text)
    {
        var known = Scan(KnownToken, text, m => m.Value.Any(char.IsAsciiDigit) || m.Value.StartsWith('A')).ToList();
        var random = Scan(LongToken, text, m => m.Value.Any(char.IsAsciiDigit) && m.Value.Any(char.IsAsciiLetterLower) && m.Value.Any(char.IsAsciiLetterUpper) && !m.Value.Contains('/'));
        foreach (var s in known.Concat(random)) yield return Extend(text, s);
    }

    /// <summary>O OCR pode partir um código longo; os pedaços seguintes que também parecem aleatórios fazem parte dele.</summary>
    private static Span Extend(string text, Span s)
    {
        int end = s.End;
        while (Continuation.Match(text, end) is { Success: true } m && IsRandom(m.Value)) end = m.Index + m.Length;
        return new(s.Start, end - s.Start);
    }

    private static bool IsRandom(string s) =>
        s.Trim().Length >= 5 && s.Any(char.IsAsciiDigit) && s.Any(char.IsAsciiLetter) && !s.Contains('@');

    private const string SecretName =
        @"(?<![A-Za-z])(?i:(?<w>senha|password|passwd|pwd)|api[ _\-]?key|chave (?:de api|secreta|privada)|secret(?:[ _\-]?key)?|(?:client|app)[ _\-]?secret|(?:access|auth|refresh)[ _\-]?token|token|bearer)";
    /// <summary>Linha que termina no rótulo, sem o valor.</summary>
    private static readonly Regex SecretLabel = new(SecretName + @" ?(?<sep>[:=])? ?$", Options);
    private static readonly Regex FirstWord = new(@"^[""']?(?<v>[^\s""',;]{4,})", Options);
    private static readonly Regex LabeledSecret = new(SecretName + @"(?<sep>[""']? ?[:=] ?| )[""']?(?<v>[^\s""',;]{4,})", Options);
    private static readonly HashSet<string> NotSecrets = new(StringComparer.OrdinalIgnoreCase)
        { "obrigatória", "obrigatório", "obrigatoria", "required", "inválida", "inválido", "invalid", "incorreta", "incorrect", "null", "none", "true", "false", "string" };

    private static bool IsSecretValue(Match m)
    {
        string v = m.Groups["v"].Value;
        if (NotSecrets.Contains(v.TrimEnd('.', '!')) || !v.Any(char.IsLetterOrDigit)) return false;
        bool mixed = v.Any(char.IsDigit) && v.Any(char.IsLetter);
        bool assigned = m.Groups["sep"].Value.IndexOfAny([':', '=']) >= 0; // o OCR às vezes perde os dois-pontos
        return assigned && m.Groups["w"].Success || mixed && (assigned || v.Length >= 6);
    }

    private static readonly Regex UserPath = new(
        @"(?:(?i:(?:[A-Z] ?[:;] ?[\\/|(l1]?|[\\/|]) ?(?:(?:U|lJ|IJ|LJ|1J|W)[s5]er[s5]|Usu[aá]rios) ?[\\/|(l1])|(?<![\w/])/home/) ?(?<v>[^\\/:*?""<>|\s]+(?:(?: [^\\/:*?""<>|\s]+){0,3}(?=[\\/]))?)", Options);
    private static readonly HashSet<string> SharedProfiles = new(StringComparer.OrdinalIgnoreCase)
        { "Public", "Público", "Default", "Shared", "All Users", "Todos os Usuários", "%USERNAME%" };

    // ---- Termos e expressões do usuário ----

    private IEnumerable<Span> Custom(string text)
    {
        var spans = new List<Span>();
        if (_terms.Length > 0)
        {
            string folded = Fold(text, out var map);
            foreach (var term in _terms)
                for (int i = folded.IndexOf(term, StringComparison.Ordinal); i >= 0; i = folded.IndexOf(term, i + 1, StringComparison.Ordinal))
                {
                    int start = map[i], end = map[i + term.Length - 1] + 1;
                    // Termos curtos só valem como palavra inteira: "Ana" não pode ocultar "semana".
                    if (term.Length >= 5 || IsEdge(text, start - 1) && IsEdge(text, end)) spans.Add(new(start, end - start));
                }
        }
        foreach (var pattern in _patterns)
            try { spans.AddRange(pattern.Matches(text).Where(m => m.Length > 0).Select(m => new Span(m.Index, m.Length))); }
            catch (RegexMatchTimeoutException) { } // expressão pesada demais para esta linha
        return spans;
    }

    private static bool IsEdge(string text, int i) => i < 0 || i >= text.Length || !char.IsLetterOrDigit(text[i]);

    /// <summary>Forma de comparação sem maiúsculas, acentos, espaços e trocas comuns do OCR.</summary>
    /// <param name="map">Posição original de cada caractere mantido.</param>
    private static string Fold(string text, out List<int> map)
    {
        var folded = new StringBuilder();
        map = [];
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i])) continue;
            char c = char.ToLowerInvariant(text[i].ToString().Normalize(NormalizationForm.FormD)[0]);
            folded.Append(c switch { 'o' => '0', 'l' or 'i' or '|' => '1', _ => c });
            map.Add(i);
        }
        return folded.ToString();
    }
}
