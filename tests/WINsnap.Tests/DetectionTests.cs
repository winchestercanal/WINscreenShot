using WINsnap.Core.Annotations;
using WINsnap.Core.Detection;
using WINsnap.Core.Ocr;
using static WINsnap.Core.Detection.SensitiveKind;

namespace WINsnap.Tests;

public class DetectionTests
{
    private static OcrResult Page(params string[] lines) => new([.. lines.Select((l, y) =>
    {
        var words = new List<OcrWord>();
        int x = 0;
        foreach (var w in l.Split(' ')) { words.Add(new(w, new(x * 10, y * 30, (x + w.Length) * 10, y * 30 + 20))); x += w.Length + 1; }
        return new OcrLine(words);
    })]);

    private static string[] Find(string line, SensitiveDetector? detector = null) =>
        [.. (detector ?? new()).Detect(Page(line)).OrderBy(d => d.Start).Select(d => $"{d.Kind}={line.Substring(d.Start, d.Length)}")];

    [Theory]
    [InlineData("fale com maria.silva+x@exemplo.com.br hoje", Email, "maria.silva+x@exemplo.com.br")]
    [InlineData("joao @ exemplo .com. Obrigado", Email, "joao @ exemplo .com")]
    [InlineData("Tel (11) 98765-4321.", Phone, "(11) 98765-4321")]
    [InlineData("ou (I I) 98765-4321", Phone, "(I I) 98765-4321")]
    [InlineData("+55 21 3456-7890", Phone, "+55 21 3456-7890")]
    [InlineData("ligue 11987654321 já", Phone, "11987654321")]
    [InlineData("call +1 415 555 2671 now", Phone, "+1 415 555 2671")]
    [InlineData("call (415) 555-2671", Phone, "(415) 555-2671")]
    [InlineData("+44 20 7946 0958", Phone, "+44 20 7946 0958")]
    [InlineData("CPF 529.982.247-25 ok", Document, "529.982.247-25")]
    [InlineData("doc 52998224725", Document, "52998224725")]
    [InlineData("doc S29.982.247-2S", Document, "S29.982.247-2S")]
    [InlineData("doc 529 .982. 247 - 25", Document, "529 .982. 247 - 25")]
    [InlineData("item 25 529.982.247-25", Document, "529.982.247-25")]
    [InlineData("CPF: 529.982.247-26", Document, "529.982.247-26")]
    [InlineData("eCNPJ 1 1.222.333/0001-81, fim", Document, "1 1.222.333/0001-81")]
    [InlineData("ECNPJII 1222,333/0001-81", Document, "II 1222,333/0001-81")]
    [InlineData("novo 12.ABC.345/01DE-35", Document, "12.ABC.345/01DE-35")]
    [InlineData("CEP01310-100", PostalCode, "01310-100")]
    [InlineData("CEP 01310100", PostalCode, "01310100")]
    [InlineData("SP O1310-1OO 2", PostalCode, "O1310-1OO")]
    [InlineData("Visa 4111 1111 1111 1111 val 12/30", Card, "4111 1111 1111 1111")]
    [InlineData("Amex 3782 822463 10005", Card, "3782 822463 10005")]
    [InlineData("card 5555-5555-5555-4444", Card, "5555-5555-5555-4444")]
    [InlineData("card 4lll 1111 1111 1111", Card, "4lll 1111 1111 1111")]
    [InlineData("pix 123e4567-e89b-42d3-a456-426614174000", PixKey, "123e4567-e89b-42d3-a456-426614174000")]
    [InlineData("pix 123e4567- e89b-42d3-a456 -4266l4l74OOO", PixKey, "123e4567- e89b-42d3-a456 -4266l4l74OOO")]
    [InlineData("IP 192.168.0.15 porta", IpAddress, "192.168.0.15")]
    [InlineData("IP l92.168.O.15", IpAddress, "l92.168.O.15")]
    [InlineData("addr 2001:db8::8a2e:370:7334 up", IpAddress, "2001:db8::8a2e:370:7334")]
    [InlineData("fe80::1", IpAddress, "fe80::1")]
    [InlineData("MAC 00:1A:2B:3C:4D:5E", MacAddress, "00:1A:2B:3C:4D:5E")]
    [InlineData("MAC O0-1a-2b-3c-4d-5e", MacAddress, "O0-1a-2b-3c-4d-5e")]
    [InlineData("key VK7JG-NPHTM-C97JM-9MPGT-3V66T", ProductKey, "VK7JG-NPHTM-C97JM-9MPGT-3V66T")]
    [InlineData("ghp_16C7e42F292c6912E7710c838347Ae178B4a", Secret, "ghp_16C7e42F292c6912E7710c838347Ae178B4a")]
    [InlineData("sk-ant-api03-AbCd1234EfGh 5678IjKl9012 uso", Secret, "sk-ant-api03-AbCd1234EfGh 5678IjKl9012")]
    [InlineData("AKIAIOSFODNN7EXAMPLE", Secret, "AKIAIOSFODNN7EXAMPLE")]
    [InlineData("senha: abc123", Secret, "abc123")]
    [InlineData("senha abc123", Secret, "abc123")]
    [InlineData("PASSWORD=\"tulipa\"", Secret, "tulipa")]
    [InlineData(@"C:\Users\rafael\Documents\a.json", UserName, "rafael")]
    [InlineData(@"C:\lJsers\rafael\Documents", UserName, "rafael")]
    [InlineData(@"C: \Users\Ana Maria\Desktop", UserName, "Ana Maria")]
    [InlineData("cd /home/deploy/app", UserName, "deploy")]
    [InlineData("C:/Usuários/joana", UserName, "joana")]
    public void Encontra(string line, SensitiveKind kind, string expected) => Assert.Equal([$"{kind}={expected}"], Find(line));

    [Theory]
    [InlineData("doc 529.982.247-26")] // dígito errado e sem rótulo
    [InlineData("doc 111.111.111-11")]
    [InlineData("num 11.222.333/0001-82")]
    [InlineData("card 4111 1111 1111 1112")]
    [InlineData("IP 300.1.2.3 e 127.0.0.1")]
    [InlineData("versão 10.0.26100.1 e v1.2.3.4")]
    [InlineData("às 12:30:45 de 26/12/2026")]
    [InlineData("de 2019-2020 até 2026-12-26")]
    [InlineData("total R$ 1.234.567,89 em 10 parcelas")]
    [InlineData("pedido 1234567890")]
    [InlineData(@"C:\Users\Public\Documents")]
    [InlineData("Senha: obrigatória")]
    [InlineData("esqueci minha senha ontem")]
    [InlineData("std::vector e @usuario")]
    [InlineData("SOS OBS BOLO SOLO LISBOA Zoo Oslo")]
    [InlineData("tamanho 1920x1080 a 144 Hz, 32 GB")]
    [InlineData("commit 2f1dd9b em D:/Claude/WINsnap/src")]
    public void Nao_confunde(string line) => Assert.Empty(Find(line));

    [Fact]
    public void Varios_dados_na_mesma_linha()
    {
        Assert.Equal(["Email=a@b.com", "Phone=(11) 98765-4321", "Document=529.982.247-25"], Find("a@b.com ou (11) 98765-4321 CPF 529.982.247-25"));
    }

    [Fact]
    public void Retangulo_cobre_palavras_divididas_e_so_parte_do_caminho()
    {
        var split = Assert.Single(new SensitiveDetector().Detect(Page("x", "doc 529 .982. 247 - 25 fim")));
        Assert.Equal(new RectD(40, 30, 220, 50), split.Bounds);

        var path = Assert.Single(new SensitiveDetector().Detect(Page(@"C:\Users\rafael\Documents"))).Bounds;
        Assert.InRange(path.Left, 60, 92);
        Assert.InRange(path.Right, 150, 175);
    }

    [Fact]
    public void Termos_e_expressoes_do_usuario()
    {
        var d = new SensitiveDetector(["Projeto Órion", "Ana", " "], [@"PED-\d+", "(", "(x+)+$"]);
        Assert.Equal(["Custom=PROJET0 ORI0N"], Find("sobre PROJET0 ORI0N hoje", d));
        Assert.Equal(["Custom=Ana"], Find("a Ana saiu na semana", d));
        Assert.Equal(["Custom=ped-42"], Find("veja ped-42", d));
        Assert.NotNull(Find(new string('x', 60) + "!", d)); // expressão lenta não trava
        Assert.Null(SensitiveDetector.TryParsePattern("("));
    }
}
