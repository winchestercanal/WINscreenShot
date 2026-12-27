using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Ocr;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Core.Settings;
using WINscreenShot.Core.Translation;
using WINscreenShot.Imaging;
using WINscreenShot.Translation;

namespace WINscreenShot.Tests;

public class TranslationTests
{
    private static readonly Language Portuguese = Language.Find("pt-BR");

    /// <summary>Uma linha com palavras de 10 px por letra e 20 px de altura.</summary>
    private static OcrLine Line(double x, double y, string text)
    {
        var words = new List<OcrWord>();
        foreach (var w in text.Split(' '))
        {
            words.Add(new(w, new(x, y, x + w.Length * 10, y + 20)));
            x += w.Length * 10 + 8;
        }
        return new(words);
    }

    private static string[] Group(params OcrLine[] lines) => [.. TextBlocks.Group(new(lines)).Select(b => b.Text)];

    [Fact]
    public void Linhas_seguidas_viram_um_paragrafo() =>
        Assert.Equal(["The quick brown fox jumps over the lazy dog and runs", "Another paragraph starts here"],
            Group(Line(10, 10, "The quick brown fox jumps"), Line(10, 36, "over the lazy dog and runs"), Line(10, 100, "Another paragraph starts here")));

    [Fact]
    public void Itens_de_menu_e_colunas_ficam_separados()
    {
        Assert.Equal(["File", "Edit", "View options"], Group(Line(10, 10, "File"), Line(10, 36, "Edit"), Line(10, 62, "View options")));
        var row = new OcrLine([.. Line(10, 10, "Name").Words, .. Line(300, 10, "Date modified").Words]);
        Assert.Equal(["Name", "Date modified"], Group(row));
        Assert.Equal(["- first item of this list", "- second item of this list"], Group(Line(10, 10, "- first item of this list"), Line(10, 36, "- second item of this list")));
    }

    [Fact]
    public void Palavra_partida_e_unida_e_numeros_ficam_de_fora()
    {
        Assert.Equal(["This is a long infor-mation".Replace("-", "")], Group(Line(10, 10, "This is a long infor-"), Line(10, 36, "mation")));
        Assert.Empty(Group(Line(10, 10, "12:45 99%")));
    }

    [Fact]
    public void Blocos_nao_passam_por_cima_do_que_esta_oculto()
    {
        var hidden = new RectD(86, 5, 130, 35);
        var blocks = TextBlocks.Group(new([Line(10, 10, "Contact aaaa support today please")]), [hidden]);
        Assert.Equal(["Contact", "support today please"], blocks.Select(b => b.Text));
        Assert.All(blocks, b => Assert.False(b.Bounds.Left < hidden.Right && hidden.Left < b.Bounds.Right));
    }

    private sealed class FakeServer(params Func<string, (int Status, string Body)>[] replies) : HttpMessageHandler
    {
        public List<(string Url, string? Auth, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancel);
            Requests.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
            var (status, reply) = replies[Math.Min(Requests.Count, replies.Length) - 1](body);
            return new((HttpStatusCode)status) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
        }
    }

    private static (int, string) DeepLReply(string body)
    {
        var texts = JsonDocument.Parse(body).RootElement.GetProperty("text").EnumerateArray().Select(t => new { detected_source_language = "EN", text = "pt:" + t.GetString() });
        return (200, JsonSerializer.Serialize(new { translations = texts }));
    }

    [Fact]
    public async Task DeepL_usa_o_endereco_do_plano_e_mantem_a_ordem_em_lotes()
    {
        var server = new FakeServer(DeepLReply);
        string[] texts = [.. Enumerable.Range(0, 120).Select(i => $"texto {i}")];
        var result = await new DeepLTranslator(new(server), "abc:fx").TranslateAsync(texts, Portuguese, TestContext.Current.CancellationToken);
        Assert.Equal(texts.Select(t => "pt:" + t), result.Texts);
        Assert.Equal("EN", result.SourceLanguage);
        Assert.Equal(3, server.Requests.Count);
        Assert.All(server.Requests, r => Assert.Equal(("https://api-free.deepl.com/v2/translate", "DeepL-Auth-Key abc:fx"), (r.Url, r.Auth)));
        Assert.Contains("\"PT-BR\"", server.Requests[0].Body);

        var pro = new FakeServer(DeepLReply);
        await new DeepLTranslator(new(pro), "abc").TranslateAsync(["a"], Portuguese, TestContext.Current.CancellationToken);
        Assert.StartsWith("https://api.deepl.com/", pro.Requests[0].Url);
    }

    [Theory]
    [InlineData(403, TranslationError.InvalidKey, 1)]
    [InlineData(456, TranslationError.QuotaExceeded, 1)]
    [InlineData(413, TranslationError.TooLong, 1)]
    [InlineData(503, TranslationError.Service, 3)]
    [InlineData(429, TranslationError.TooManyRequests, 3)]
    public async Task DeepL_classifica_os_erros_sem_vazar_a_chave(int status, TranslationError expected, int attempts)
    {
        var server = new FakeServer(_ => (status, "{\"message\":\"x\"}"));
        var e = await Assert.ThrowsAsync<TranslationException>(() => new DeepLTranslator(new(server), "segredo").TranslateAsync(["frase privada"], Portuguese, TestContext.Current.CancellationToken));
        Assert.Equal(expected, e.Error);
        Assert.Equal(attempts, server.Requests.Count);
        Assert.DoesNotContain("segredo", e.ToString());
        Assert.DoesNotContain("frase privada", e.ToString());
    }

    [Fact]
    public async Task DeepL_se_recupera_de_uma_falha_passageira_e_recusa_resposta_errada()
    {
        var recovering = new FakeServer(_ => (503, "x"), DeepLReply);
        Assert.Equal(["pt:a"], (await new DeepLTranslator(new(recovering), "k").TranslateAsync(["a"], Portuguese, TestContext.Current.CancellationToken)).Texts);
        foreach (var bad in new[] { "{}", "{\"translations\":[]}", "<html>" })
        {
            var e = await Assert.ThrowsAsync<TranslationException>(() => new DeepLTranslator(new(new FakeServer(_ => (200, bad))), "k").TranslateAsync(["a"], Portuguese, TestContext.Current.CancellationToken));
            Assert.Equal(TranslationError.BadResponse, e.Error);
        }
    }

    [Fact]
    public async Task Sem_servidor_o_erro_e_de_conexao()
    {
        var translator = new OllamaTranslator(new(), new("http://127.0.0.1:9"), "m");
        var e = await Assert.ThrowsAsync<TranslationException>(() => translator.TranslateAsync(["a"], Portuguese, TestContext.Current.CancellationToken));
        Assert.Equal(TranslationError.Unreachable, e.Error);
    }

    private static string Chat(object content) => JsonSerializer.Serialize(new { message = new { role = "assistant", content = content as string ?? JsonSerializer.Serialize(content) } });

    [Fact]
    public async Task Ollama_pede_json_e_refaz_um_a_um_se_o_modelo_errar_a_contagem()
    {
        var server = new FakeServer(_ => (200, Chat(new { translations = new[] { "só um" } })), _ => (200, Chat(new { translations = new[] { "um" } })), _ => (200, Chat(new { translations = new[] { "dois" } })));
        var result = await new OllamaTranslator(new(server), new("http://127.0.0.1:11434"), "modelo").TranslateAsync(["one", "two"], Portuguese, TestContext.Current.CancellationToken);
        Assert.Equal(["um", "dois"], result.Texts);
        Assert.Equal(3, server.Requests.Count);
        Assert.Contains("\"format\"", server.Requests[0].Body);
        Assert.Contains("Brazilian Portuguese", server.Requests[0].Body);
    }

    [Fact]
    public async Task Ollama_aceita_servidor_que_nao_conhece_a_opcao_de_raciocinio()
    {
        var server = new FakeServer(_ => (400, "{\"error\":\"think\"}"), _ => (200, Chat(new { translations = new[] { "um" } })));
        Assert.Equal(["um"], (await new OllamaTranslator(new(server), new("http://localhost"), "m").TranslateAsync(["one"], Portuguese, TestContext.Current.CancellationToken)).Texts);
        Assert.DoesNotContain("think\"", server.Requests[1].Body);
    }

    [Fact]
    public async Task Ollama_so_e_local_com_modelo_local_neste_pc()
    {
        const string tags = """{"models":[{"name":"local:latest"},{"name":"nuvem:cloud","remote_model":"nuvem","remote_host":"https://ollama.com:443"}]}""";
        Task<string?> Destination(string server, string model) =>
            new OllamaTranslator(new(new FakeServer(_ => (200, tags))), new(server), model).GetOnlineDestinationAsync(TestContext.Current.CancellationToken);
        Assert.Null(await Destination("http://127.0.0.1:11434", "local"));
        Assert.Equal("ollama.com", await Destination("http://localhost:11434", "nuvem:cloud"));
        Assert.Equal("192.168.0.9", await Destination("http://192.168.0.9:11434", "local"));
        Assert.Equal(TranslationError.ModelMissing, (await Assert.ThrowsAsync<TranslationException>(() => Destination("http://localhost:11434", "outro"))).Error);
    }

    [Theory]
    [InlineData("The settings of this app are saved", "en")]
    [InlineData("As configurações do app não estão salvas", "pt")]
    [InlineData("Die Einstellungen sind nicht gespeichert und", "de")]
    [InlineData("設定を保存しました", "ja")]
    [InlineData("OK", "en")]
    public void Idioma_de_origem_e_estimado(string text, string code) => Assert.Equal(code, LanguageGuess.Guess(text).Code);

    [Fact]
    public void Chave_e_criptografada_e_nao_aparece_no_arquivo()
    {
        var folder = Directory.CreateTempSubdirectory("winscreenshot").FullName;
        try
        {
            var store = new SettingsStore(folder);
            store.Save(store.Load() with { DeepLKey = SecretProtector.Protect("minha-chave:fx") });
            Assert.DoesNotContain("minha-chave", File.ReadAllText(Path.Combine(folder, "settings.json")));
            Assert.Equal("minha-chave:fx", SecretProtector.Unprotect(new SettingsStore(folder).Load().DeepLKey));
        }
        finally { Directory.Delete(folder, true); }
        Assert.Null(SecretProtector.Unprotect("lixo"));
        Assert.Null(SecretProtector.Unprotect(Convert.ToBase64String(new byte[80])));
    }

    [Fact]
    public void Sem_chave_ou_modelo_nao_ha_tradutor()
    {
        var factory = new TranslatorFactory();
        Assert.Null(factory.Create(new()));
        Assert.Null(factory.Create(new() { TranslationProvider = TranslationProvider.Ollama }));
        Assert.IsType<OllamaTranslator>(factory.Create(new() { TranslationProvider = TranslationProvider.Ollama, OllamaModel = "m" }));
        Assert.Equal("http://pc:11434/", TranslatorFactory.ParseServer("pc:11434")?.ToString());
        Assert.Null(TranslatorFactory.ParseServer("file:///c:/x"));
    }

    [Fact]
    public void Painel_fica_ao_lado_sem_cobrir_a_barra()
    {
        var toolbar = new DipRect(300, 610, 500, 90);
        Assert.Equal((812, 200), PanelPlacement.Place(new(300, 200, 500, 400), toolbar, 1920, 1080, 340, 400));
        var (x, _) = PanelPlacement.Place(new(1300, 200, 600, 400), new(1400, 610, 500, 90), 1920, 1080, 340, 400);
        Assert.Equal(1300 - 12 - 340, x);
        // Tela inteira: não há lado livre, mas a barra continua descoberta.
        var bar = new DipRect(1300, 980, 600, 90);
        var (px, py) = PanelPlacement.Place(new(0, 0, 1920, 1080), bar, 1920, 1080, 340, 600);
        Assert.True(px + 340 <= bar.X || py + 600 <= bar.Y);
    }

    private static readonly PixelRect Area = RedactionTests.Area;

    private static (PixelBuffer Image, TextBlock Block) Sample(string text, double size)
    {
        PixelBuffer image = new(Area.Width, Area.Height);
        for (int i = 0; i < image.Data.Length; i += 4) (image.Data[i], image.Data[i + 1], image.Data[i + 2], image.Data[i + 3]) = (250, 245, 240, 255);
        var note = new TextAnnotation(Guid.NewGuid(), new ToolStyle(0x203040, size), 1, new(Area.X + 20, Area.Y + 60), text, 0, 0).Measure(AnnotationRenderer.MeasureText);
        image = RedactionTests.Compose(image, note);
        // Caixa justa da tinta, como a do OCR.
        double pad = TextAnnotation.PaddingFor(size), top = Area.Y + 60 + pad + size * 0.36;
        return (image, new(text, [new([new(text, new(Area.X + 20 + pad, top, Area.X + 20 + note.Width - pad, top + size * 0.93))])]));
    }

    [Fact]
    public void Traducao_apaga_o_original_e_cabe_no_lugar()
    {
        var (image, block) = Sample("Save changes?", 24);
        var item = Assert.Single(TranslationLayout.Build(image, Area, [block], ["Deseja salvar todas as alterações feitas agora?"], _ => 1));
        Assert.InRange(item.MaxFontSize, 22, 26);
        Assert.True(item.Box.Right > block.Bounds.Right + 50); // cresceu sobre o fundo vazio
        int color = item.Style.Color;
        Assert.InRange(color >> 16 & 255, 0x18, 0x50);

        var blank = RedactionTests.Compose(image, item with { Text = " " });
        Assert.All(Enumerable.Range(0, blank.Data.Length / 4), i => Assert.Equal((250, 245, 240), (blank.Data[i * 4], blank.Data[i * 4 + 1], blank.Data[i * 4 + 2])));

        var drawn = RedactionTests.Compose(image, item);
        var ink = Enumerable.Range(0, drawn.Data.Length / 4).Where(i => drawn.Data[i * 4] < 200).Select(i => (X: i % Area.Width + Area.X, Y: i / Area.Width + Area.Y)).ToList();
        Assert.True(ink.Count > 200);
        Assert.InRange(ink.Min(p => p.Y), block.Bounds.Top - 6, block.Bounds.Bottom);
        Assert.InRange(ink.Max(p => p.Y), block.Bounds.Top, block.Bounds.Bottom + 6);
        Assert.True(ink.Max(p => p.X) <= item.Box.Right + 3);
    }

    [Fact]
    public void Texto_curto_sem_descidas_mantem_o_tamanho()
    {
        var (image, block) = Sample("Cancel", 24);
        var line = block.Lines[0].Words[0];
        block = new("Cancel", [new([line with { Bounds = line.Bounds with { Bottom = line.Bounds.Top + 24 * 0.72 } }])]);
        var item = Assert.Single(TranslationLayout.Build(image, Area, [block], ["Cancele"], _ => 1));
        var drawn = RedactionTests.Compose(image, item);
        int Rows(PixelBuffer b) => Enumerable.Range(0, b.Height).Count(y => Enumerable.Range(0, b.Width).Any(x => b.Data[y * b.Stride + x * 4] < 170));
        Assert.InRange(Rows(drawn), Rows(image) - 1, Rows(image) + 1);
    }

    [Fact]
    public void Texto_igual_ao_original_fica_como_esta()
    {
        var (image, block) = Sample("WINscreenShot", 24);
        Assert.Empty(TranslationLayout.Build(image, Area, [block], ["WINscreenShot"], _ => 1));
    }

    /// <summary>Foto fictícia: degradê com ruído, clara em cima e escura embaixo.</summary>
    /// <param name="waves">Variação entre claro e escuro ao longo da largura.</param>
    private static PixelBuffer Photo(int waves = 0)
    {
        var image = new PixelBuffer(Area.Width, Area.Height);
        var random = new Random(3);
        for (int y = 0; y < Area.Height; y++)
            for (int x = 0; x < Area.Width; x++)
            {
                int i = y * image.Stride + x * 4, noise = random.Next(24) + (int)(waves * (1 + Math.Sin(x / 12.0)));
                (image.Data[i], image.Data[i + 1], image.Data[i + 2], image.Data[i + 3]) = ((byte)(200 - y / 2 + noise), (byte)(90 - y / 4 + x / 8 + noise), (byte)(20 + x / 6 + noise), 255);
            }
        return image;
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(35, true)]
    public void Titulo_sobre_foto_continua_legivel(int waves, bool textured)
    {
        var photo = Photo(waves);
        var note = new TextAnnotation(Guid.NewGuid(), new ToolStyle(0xFFFFFF, 48), 1, new(Area.X + 40, Area.Y + 80), "FIXED", 0, 0).Measure(AnnotationRenderer.MeasureText);
        var image = RedactionTests.Compose(photo, note);
        double pad = TextAnnotation.PaddingFor(48), top = Area.Y + 80 + pad + 48 * 0.36;
        var block = new TextBlock("FIXED", [new([new("FIXED", new(Area.X + 40 + pad, top, Area.X + 40 + note.Width - pad, top + 48 * 0.72))])]);
        var item = Assert.Single(TranslationLayout.Build(image, Area, [block], ["corrigido"], _ => 1));

        Assert.Equal("CORRIGIDO", item.Text);
        Assert.InRange(item.Style.Color >> 8 & 255, 200, 255);
        Assert.Equal(textured ? 0 : null, item.Look.Halo);
        Assert.InRange(item.Look.Weight, 600, 700);
        Assert.Equal(textured, item.Letters is not null); // sobre foto, só as letras são apagadas

        var blank = RedactionTests.Compose(image, item with { Text = " " });
        // Sem as letras, a foto volta a ser parecida com a original.
        double difference = Enumerable.Range(0, blank.Data.Length).Average(i => Math.Abs(blank.Data[i] - photo.Data[i]));
        Assert.InRange(difference, 0, 3);
        Assert.DoesNotContain(Enumerable.Range(0, blank.Data.Length / 4), i => blank.Data[i * 4 + 2] > 200); // a foto nunca tem tanto vermelho; o branco tem
    }

    [Fact]
    public void Titulo_em_maiusculas_centralizado_e_uma_frase_so()
    {
        Assert.Equal(["CAN INTEL FINALLY BEAT THE AMD CHIP"], Group(Line(10, 10, "CAN INTEL FINALLY"), Line(11, 36, "BEAT THE AMD CHIP")));
        Assert.Equal(["OPEN FILE", "SAVE FILE AS COPY"], Group(Line(10, 10, "OPEN FILE"), Line(10, 36, "SAVE FILE AS COPY")));
    }

    [Fact]
    public void Segunda_leitura_so_completa_o_que_faltou()
    {
        var main = new OcrResult([Line(100, 10, "NOVA"), Line(10, 100, "Settings")]);
        var extra = new OcrResult([new([new("N0VA", new(98, 5, 142, 38)), new("LAKE", new(150, 5, 190, 36))]), Line(10, 100, "Sett1ngs"), Line(300, 200, "FIXED"), Line(300, 300, ". -")]);
        Assert.Equal(["NOVA LAKE", "Settings", "FIXED"], OcrMerge.Complete(main, extra).Lines.Select(l => l.Text));
        var speck = new OcrResult([new([new("J", new(0, 14, 5, 20)), new("CAN", new(10, 10, 60, 30))])]);
        Assert.Equal(["CAN"], OcrMerge.Complete(speck, new([]), replace: true).Lines.Select(l => l.Text));
        // Leitura reduzida: o Windows perdeu parte do título e errou outra.
        var title = new OcrResult([Line(100, 10, "NOVA J"), Line(600, 10, "J")]);
        Assert.Equal(["NOVA LAKE LEAKS"], OcrMerge.Complete(title, new([Line(98, 8, "NOVA LAKE LEAKS")]), replace: true).Lines.Select(l => l.Text));
        Assert.Equal((10, 30), (OcrMerge.Complete(main, extra).Lines[0].Bounds.Top, OcrMerge.Complete(main, extra).Lines[0].Bounds.Bottom));
    }

    [Fact]
    public void So_procura_texto_estilizado_onde_ha_foto()
    {
        Assert.True(WINscreenShot.Ocr.StyledTextReader.HasPicture(Photo()));
        Assert.False(WINscreenShot.Ocr.StyledTextReader.HasPicture(Sample("The quick brown fox jumps", 16).Image));
    }

    [Fact]
    public void Correcao_vale_para_traduzir_e_copiar()
    {
        var block = new TextBlock("F1XED", [Line(0, 0, "F1XED")]) with { Text = "FIXED" };
        var cleared = new TextBlock("lixo", [Line(0, 30, "lixo")]) with { Text = "" };
        Assert.Equal("F1XED", block.Read);
        var state = new TranslationState(TranslationPhase.Done, [block, cleared], ["CORRIGIDO", ""]);
        Assert.Equal(("FIXED", "CORRIGIDO"), (state.Original, state.Translated));
    }

    private static OverlaySession Session(bool translate = false)
    {
        var monitor = new MonitorInfo(1, "m", new(0, 0, 1000, 800), 1, true);
        return new(new FrozenScreen([new(monitor, new PixelBuffer(1000, 800))]), [], new(0, 0), AnnotationTests.Editor()) { IsTranslateCapture = translate };
    }

    private static void Select(OverlaySession s, int x, int y, int right, int bottom)
    {
        s.PointerDown(new(x, y));
        s.PointerMove(new(right, bottom));
        s.PointerUp(new(right, bottom));
    }

    private static TranslationAnnotation Item(double y) => new(Guid.NewGuid(), new(0, 1), 1, new(120, y, 200, y + 20), [new RectD(120, y, 200, y + 20)], "olá", 16, TextFlow.Left, 1);

    [Fact]
    public void Atalho_de_traducao_traduz_ao_definir_a_area_uma_vez()
    {
        var s = Session(true);
        int asked = 0;
        s.TranslationNeeded += () => asked++;
        Select(s, 100, 100, 500, 400);
        Assert.Equal(1, asked);
        Assert.True(s.TranslationOpen);
        s.Nudge(5, 0);
        Assert.Equal(1, asked); // ajustar a área não gasta a cota de novo
    }

    [Fact]
    public void Painel_fecha_com_Esc_antes_da_captura_e_reabre_sem_traduzir_de_novo()
    {
        var s = Session();
        int asked = 0, closed = 0;
        s.TranslationNeeded += () => asked++;
        s.TranslationClosed += () => closed++;
        Select(s, 100, 100, 500, 400);
        s.ToggleTranslation();
        s.SetTranslation(new(TranslationPhase.Done, [], []));
        s.PutTranslations([Item(120)], true);
        Assert.True(s.Escape());
        Assert.False(s.TranslationOpen);
        Assert.Single(s.Annotations.Visible);
        s.ToggleTranslation();
        Assert.True(s.TranslationOpen);
        Assert.Equal((1, 1), (asked, closed));
        s.ToggleTranslation();
        Assert.False(s.Escape());
    }

    [Fact]
    public void Traducao_fica_embaixo_das_tarjas_e_e_um_passo_do_desfazer()
    {
        var s = Session();
        Select(s, 100, 100, 500, 400);
        var bar = new BoxAnnotation(Guid.NewGuid(), ToolKind.Bar, new(0, 1), 1, new(150, 150, 180, 170));
        s.Edit(e => e.Apply(a => a.Add(bar)));
        s.PutTranslations([Item(120), Item(160)], true);
        Assert.Same(bar, s.Annotations.Visible[^1]);
        s.PutTranslations([Item(125)], false); // trecho: só troca o que ele cobre
        Assert.Equal(3, s.Annotations.Visible.Count);
        s.Edit(e => e.Undo());
        s.Edit(e => e.Undo());
        Assert.Equal([bar], s.Annotations.Visible);
    }

    [Fact]
    public void Trecho_selecionado_mantem_as_linhas()
    {
        var t = new TextSelection(new([Line(0, 0, "um dois"), Line(0, 30, "tres quatro")]));
        t.Begin(new(35, 10));
        t.Extend(new(10, 40));
        Assert.Equal(["dois", "tres"], t.SelectedResult.Lines.Select(l => l.Text));
    }
}
