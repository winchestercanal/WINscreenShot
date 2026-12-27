using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using WINscreenShot.Core.Translation;

namespace WINscreenShot.Translation;

/// <summary>API de texto do DeepL com a chave do usuário.</summary>
/// <param name="endpoint">Só para testes; o padrão depende do plano da chave.</param>
public sealed class DeepLTranslator(HttpClient http, string key, Uri? endpoint = null) : ITranslator
{
    /// <summary>Limites por requisição; o corpo inteiro não pode passar de 128 KiB.</summary>
    private const int MaxTexts = 50, MaxBytes = 100 * 1024;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan[] Retries = [TimeSpan.FromMilliseconds(600), TimeSpan.FromSeconds(2)];

    private readonly Uri _endpoint = endpoint ?? new(key.EndsWith(":fx", StringComparison.Ordinal) ? "https://api-free.deepl.com" : "https://api.deepl.com");

    public string Name => "DeepL";

    public Task<string?> GetOnlineDestinationAsync(CancellationToken cancel) => Task.FromResult<string?>("DeepL");

    public async Task<TranslationResult> TranslateAsync(IReadOnlyList<string> texts, Language target, CancellationToken cancel)
    {
        var translated = new List<string>(texts.Count);
        string? source = null;
        foreach (var batch in Batches(texts))
        {
            using var body = await SendAsync(batch, target, cancel).ConfigureAwait(false);
            try
            {
                var items = body.RootElement.GetProperty("translations").EnumerateArray().ToList();
                if (items.Count != batch.Count) throw new TranslationException(TranslationError.BadResponse, $"{items.Count} de {batch.Count} textos");
                translated.AddRange(items.Select(i => i.GetProperty("text").GetString() ?? ""));
                source ??= items[0].TryGetProperty("detected_source_language", out var s) ? s.GetString() : null;
            }
            catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException) { throw new TranslationException(TranslationError.BadResponse, "formato inesperado"); }
        }
        return new(translated, source);
    }

    private async Task<JsonDocument> SendAsync(List<string> texts, Language target, CancellationToken cancel)
    {
        for (int attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_endpoint, "/v2/translate"))
            {
                Content = JsonContent.Create(new { text = texts, target_lang = target.DeepL }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("DeepL-Auth-Key", key);
            var (status, body) = await JsonHttp.SendAsync(http, request, Limit, cancel).ConfigureAwait(false);
            if (status == HttpStatusCode.OK && body is not null) return body;
            body?.Dispose();
            bool temporary = (int)status is 429 or 529 or 500 or 503 or 504;
            if (temporary && attempt < Retries.Length)
            {
                await Task.Delay(Retries[attempt], cancel).ConfigureAwait(false);
                continue;
            }
            throw new TranslationException((int)status switch
            {
                401 or 403 => TranslationError.InvalidKey,
                413 => TranslationError.TooLong,
                429 or 529 => TranslationError.TooManyRequests,
                456 => TranslationError.QuotaExceeded,
                _ => TranslationError.Service,
            }, $"HTTP {(int)status}");
        }
    }

    private static IEnumerable<List<string>> Batches(IReadOnlyList<string> texts)
    {
        var batch = new List<string>();
        int bytes = 0;
        foreach (var text in texts)
        {
            int size = Encoding.UTF8.GetByteCount(text) + 8;
            if (batch.Count > 0 && (batch.Count == MaxTexts || bytes + size > MaxBytes))
            {
                yield return batch;
                (batch, bytes) = ([], 0);
            }
            batch.Add(text);
            bytes += size;
        }
        if (batch.Count > 0) yield return batch;
    }
}
