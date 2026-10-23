namespace Domain.Services;

/// <summary>
/// The platform pattern for a third party's credential (DotQuant.Trading's EncryptionService, the brokers' decryptors,
/// the Api's BrokerApiKeyDecryptor): the aggregate encrypts (AES-256-GCM, base64 of nonce|tag|ciphertext) with the shared
/// ENCRYPTION_KEY and the EVENT carries the ciphertext; whoever uses the credential decrypts with the same key. Rotate the
/// key away and every stored credential is shredded. Here: a model provider's key the person brings (2026-09-28).
/// </summary>
public interface IEncryptionService
{
    string Encrypt(string text);
    string Decrypt(string text);
}
