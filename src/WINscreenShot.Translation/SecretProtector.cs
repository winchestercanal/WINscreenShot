using System.Security.Cryptography;
using System.Text;

namespace WINscreenShot.Translation;

/// <summary>Criptografa chaves com DPAPI: só esta conta do Windows, neste PC, consegue ler.</summary>
public static class SecretProtector
{
    private static readonly byte[] Entropy = "chave de tradução"u8.ToArray();

    public static string Protect(string secret) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Entropy, DataProtectionScope.CurrentUser));

    /// <returns>Nulo se não há chave ou se ela foi gravada por outra conta ou outro PC.</returns>
    public static string? Unprotect(string? secret)
    {
        if (string.IsNullOrEmpty(secret)) return null;
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(secret), Entropy, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return null; }
    }
}
