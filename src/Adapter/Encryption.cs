using System.Security.Cryptography;
using System.Text;
using Domain.Services;

namespace Adapter;

/// <summary>
/// AES-256-GCM, base64 of nonce|tag|ciphertext: byte for byte what Windlet.Api's decrypt-only ProviderKeyCipher reads, with the same
/// ENCRYPTION_KEY (32 bytes, base64).
/// </summary>
public sealed class AesGcmEncryption : IEncryptionService
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    public AesGcmEncryption(string base64Key)
    {
        if (string.IsNullOrWhiteSpace(base64Key)) throw new ArgumentException("ENCRYPTION_KEY is not configured.", nameof(base64Key));
        _key = Convert.FromBase64String(base64Key);
        if (_key.Length != 32) throw new ArgumentException("ENCRYPTION_KEY must be 256 bits (32 bytes, base64).", nameof(base64Key));
    }

    public string Encrypt(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var plaintext = Encoding.UTF8.GetBytes(text);
        var nonce = new byte[NonceSize];
        RandomNumberGenerator.Fill(nonce);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);
        var result = new byte[NonceSize + TagSize + ciphertext.Length];
        nonce.CopyTo(result, 0);
        tag.CopyTo(result, NonceSize);
        ciphertext.CopyTo(result, NonceSize + TagSize);
        return Convert.ToBase64String(result);
    }
}
