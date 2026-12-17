using System.Security.Cryptography;
using GasStation.Application.Zatca;
using GasStation.Application.Zatca.Phase2;
using Microsoft.Extensions.Options;

namespace GasStation.Infrastructure.Zatca;

/// <summary>
/// AES-256-GCM with the key in Zatca:KeyEncryptionKey (Base64, 32 bytes). Stored form: "v1:" + Base64(nonce | tag | ciphertext).
/// The key lives in User Secrets or an environment variable, never in the database or git, so a database backup alone
/// does not expose the unit keys.
/// </summary>
public sealed class SecretProtector(IOptions<ZatcaOptions> options) : ISecretProtector
{
    private const string Prefix = "v1:";

    public bool IsConfigured => TryKey(out _);

    public string Protect(byte[] plaintext)
    {
        var key = Key();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cipher = new byte[plaintext.Length];
        using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plaintext, cipher, tag);
        return Prefix + Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    public byte[] Unprotect(string protectedValue)
    {
        if (!protectedValue.StartsWith(Prefix, StringComparison.Ordinal)) throw new CryptographicException("Unknown protected value format.");
        var raw = Convert.FromBase64String(protectedValue[Prefix.Length..]);
        var plain = new byte[raw.Length - 28];
        using (var aes = new AesGcm(Key(), 16)) aes.Decrypt(raw.AsSpan(0, 12), raw.AsSpan(28), raw.AsSpan(12, 16), plain);
        return plain;
    }

    private byte[] Key() => TryKey(out var key) ? key
        : throw new InvalidOperationException("Zatca:KeyEncryptionKey is not set (Base64 of 32 random bytes). See docs/ZATCA-PHASE-2.md.");

    private bool TryKey(out byte[] key)
    {
        key = [];
        var value = options.Value.KeyEncryptionKey;
        if (string.IsNullOrWhiteSpace(value)) return false;
        try { key = Convert.FromBase64String(value.Trim()); }
        catch (FormatException) { return false; }
        return key.Length == 32;
    }
}
