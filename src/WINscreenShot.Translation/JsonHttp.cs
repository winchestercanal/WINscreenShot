using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WINscreenShot.Core.Translation;

namespace WINscreenShot.Translation;

/// <summary>Envio de JSON com prazo e erros já classificados.</summary>
internal static class JsonHttp
{
    public static async Task<(HttpStatusCode Status, JsonDocument? Body)> SendAsync(HttpClient http, HttpRequestMessage request, TimeSpan limit, CancellationToken cancel)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(limit);
        try
        {
            // Com o tamanho no cabeçalho; servidores simples não aceitam envio em partes.
            if (request.Content is { } content) await content.LoadIntoBufferAsync(deadline.Token).ConfigureAwait(false);
            using var response = await http.SendAsync(request, deadline.Token).ConfigureAwait(false);
            JsonDocument? body = null;
            try { body = await response.Content.ReadFromJsonAsync<JsonDocument>(deadline.Token).ConfigureAwait(false); }
            catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
            {
                if (response.IsSuccessStatusCode) throw new TranslationException(TranslationError.BadResponse, "resposta não é JSON");
            }
            return (response.StatusCode, body);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new TranslationException(TranslationError.Timeout, $"{limit.TotalSeconds:0} s"); }
        catch (HttpRequestException e) { throw new TranslationException(TranslationError.Unreachable, e.HttpRequestError.ToString()); }
        catch (IOException e) { throw new TranslationException(TranslationError.Unreachable, e.GetType().Name); }
    }
}
