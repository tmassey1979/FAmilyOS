using System.Security.Cryptography;
using System.Text;

namespace FamilyOS.Maui.Services.Offline;

/// <summary>Authenticated encryption for persisted offline data.</summary>
public sealed class OfflineDataProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    public OfflineDataProtector(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != 32)
            throw new ArgumentException("Offline encryption keys must be 256 bits.", nameof(key));
        _key = key.ToArray();
    }

    public string Protect(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        var ciphertext = new byte[plaintextBytes.Length];
        var tag = new byte[TagSize];

        try
        {
            using (var aes = new AesGcm(_key, TagSize))
                aes.Encrypt(nonce, plaintextBytes, ciphertext, tag);

            var envelope = new byte[NonceSize + TagSize + ciphertext.Length];
            Buffer.BlockCopy(nonce, 0, envelope, 0, NonceSize);
            Buffer.BlockCopy(tag, 0, envelope, NonceSize, TagSize);
            Buffer.BlockCopy(ciphertext, 0, envelope, NonceSize + TagSize, ciphertext.Length);
            return Convert.ToBase64String(envelope);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintextBytes);
        }
    }

    public string Unprotect(string protectedValue)
    {
        ArgumentNullException.ThrowIfNull(protectedValue);
        var envelope = Convert.FromBase64String(protectedValue);
        if (envelope.Length < NonceSize + TagSize)
            throw new CryptographicException("Invalid offline data envelope.");

        var nonce = envelope.AsSpan(0, NonceSize);
        var tag = envelope.AsSpan(NonceSize, TagSize);
        var ciphertext = envelope.AsSpan(NonceSize + TagSize);
        var plaintext = new byte[ciphertext.Length];

        try
        {
            using (var aes = new AesGcm(_key, TagSize))
                aes.Decrypt(nonce, ciphertext, tag, plaintext);

            return Encoding.UTF8.GetString(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
