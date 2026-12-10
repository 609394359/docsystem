using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace DocSystem.Services;

/// <summary>RSA-OAEP 协商会话密钥，AES-GCM 加密 API 请求/响应体。</summary>
public sealed class CryptoService
{
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const string KeyFileName = "crypto.pem";

    private readonly RSA _rsa;
    private readonly IMemoryCache _cache;

    public string KeyId { get; }
    public string PublicKeyPem { get; }

    public CryptoService(AppPaths paths, IMemoryCache cache)
    {
        _cache = cache;
        var keyPath = Path.Combine(paths.DataRoot, KeyFileName);
        _rsa = RSA.Create(2048);
        if (File.Exists(keyPath))
        {
            _rsa.ImportFromPem(File.ReadAllText(keyPath));
        }
        else
        {
            File.WriteAllText(keyPath, _rsa.ExportRSAPrivateKeyPem(), new UTF8Encoding(false));
        }

        PublicKeyPem = _rsa.ExportSubjectPublicKeyInfoPem();
        KeyId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(PublicKeyPem)))[..16].ToLowerInvariant();
    }

    public byte[] DecryptSessionKey(string encryptedKey)
    {
        return _rsa.Decrypt(Convert.FromBase64String(encryptedKey), RSAEncryptionPadding.OaepSHA256);
    }

    public string CreateSession(byte[] key)
    {
        if (key.Length != KeySize) throw new CryptographicException("会话密钥长度无效");
        var sessionId = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        _cache.Set(sessionId, key, new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromHours(12) });
        return sessionId;
    }

    public bool TryGetSession(string sessionId, out byte[] key)
    {
        return _cache.TryGetValue(sessionId, out key!);
    }

    public static string Encrypt(ReadOnlySpan<byte> plaintext, byte[] key)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);
        var result = new byte[NonceSize + ciphertext.Length + TagSize];
        nonce.CopyTo(result, 0);
        ciphertext.CopyTo(result, NonceSize);
        tag.CopyTo(result, NonceSize + ciphertext.Length);
        return Convert.ToBase64String(result);
    }

    public static byte[] Decrypt(string payload, byte[] key)
    {
        var raw = Convert.FromBase64String(payload);
        if (raw.Length < NonceSize + TagSize) throw new CryptographicException("密文长度无效");
        var nonce = raw.AsSpan(0, NonceSize);
        var tag = raw.AsSpan(raw.Length - TagSize, TagSize);
        var ciphertext = raw.AsSpan(NonceSize, raw.Length - NonceSize - TagSize);
        var plaintext = new byte[ciphertext.Length];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);
        return plaintext;
    }

    public static string ToEnvelope(byte[] plaintext, byte[] key)
    {
        return JsonSerializer.Serialize(new { payload = Encrypt(plaintext, key) });
    }
}
