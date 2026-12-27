namespace WINscreenShot.Core.Detection;

/// <summary>Dígitos verificadores. As entradas já vêm sem pontuação.</summary>
public static class Validators
{
    private static readonly HashSet<int> AreaCodes =
    [
        11, 12, 13, 14, 15, 16, 17, 18, 19, 21, 22, 24, 27, 28, 31, 32, 33, 34, 35, 37, 38, 41, 42, 43, 44, 45, 46, 47, 48, 49, 51, 53, 54, 55,
        61, 62, 63, 64, 65, 66, 67, 68, 69, 71, 73, 74, 75, 77, 79, 81, 82, 83, 84, 85, 86, 87, 88, 89, 91, 92, 93, 94, 95, 96, 97, 98, 99,
    ];

    public static bool IsAreaCode(string ddd) => int.TryParse(ddd, out int n) && AreaCodes.Contains(n);

    public static bool IsCpf(string s) =>
        s.Length == 11 && s.All(char.IsAsciiDigit) && s.Distinct().Count() > 1
        && Mod11(s[..9], 11) == s[9] - '0' && Mod11(s[..10], 11) == s[10] - '0';

    /// <summary>Aceita também o CNPJ alfanumérico, em que cada caractere vale o código ASCII menos 48.</summary>
    public static bool IsCnpj(string s) =>
        s.Length == 14 && s[..12].All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c)) && s[12..].All(char.IsAsciiDigit) && s.Distinct().Count() > 1
        && Mod11(s[..12], 9) == s[12] - '0' && Mod11(s[..13], 9) == s[13] - '0';

    /// <summary>Pesos a partir de 2, da direita para a esquerda, voltando a 2 depois do maior.</summary>
    private static int Mod11(string s, int maxWeight)
    {
        int sum = 0, weight = 2;
        for (int i = s.Length - 1; i >= 0; i--)
        {
            sum += (s[i] - '0') * weight;
            weight = weight == maxWeight ? 2 : weight + 1;
        }
        int rest = sum % 11;
        return rest < 2 ? 0 : 11 - rest;
    }

    public static bool IsLuhn(string s)
    {
        int sum = 0;
        for (int i = 0; i < s.Length; i++)
        {
            int d = s[^(i + 1)] - '0';
            if (i % 2 == 1 && (d *= 2) > 9) d -= 9;
            sum += d;
        }
        return s.Length is >= 13 and <= 19 && sum % 10 == 0;
    }
}
