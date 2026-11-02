namespace Domain.Services;

/// <summary>What keeps a person's model key off the stream in the clear; the cipher itself is the Adapter's.</summary>
public interface IEncryptionService
{
    string Encrypt(string text);
}
