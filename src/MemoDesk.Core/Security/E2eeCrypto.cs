using System.Security.Cryptography;
using System.Text;

namespace MemoDesk.Core.Security;

public static class E2eeCrypto
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private static readonly byte[] DpapiEntropy = "MemoDesk-Identity-Key-v2"u8.ToArray();

    public static (string PublicKeyBase64, string PrivateKeyBase64) GenerateIdentityKeyPair()
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var pub = Convert.ToBase64String(ecdh.PublicKey.ExportSubjectPublicKeyInfo());
        var priv = Convert.ToBase64String(ecdh.ExportPkcs8PrivateKey());
        return (pub, priv);
    }

    public static (string PublicKeyBase64, string PrivateKeyBase64) GenerateSigningKeyPair()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pub = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());
        var priv = Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey());
        return (pub, priv);
    }

    public static string ComputeFingerprint(string ecdhPublicKeyBase64, string? ecdsaPublicKeyBase64 = null)
    {
        var input = string.IsNullOrWhiteSpace(ecdsaPublicKeyBase64)
            ? ecdhPublicKeyBase64
            : $"{ecdhPublicKeyBase64}|{ecdsaPublicKeyBase64}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        var hex = Convert.ToHexString(hash);
        return string.Join("-", Enumerable.Range(0, 8).Select(i => hex.Substring(i * 4, 4)));
    }

    public static byte[] DeriveSharedAesKey(string myPrivateKeyBase64, string peerPublicKeyBase64) =>
        DeriveSharedAesKeyHkdf(myPrivateKeyBase64, peerPublicKeyBase64, null);

    public static byte[] DeriveSharedAesKeyHkdf(
        string myPrivateKeyBase64,
        string peerPublicKeyBase64,
        byte[]? salt = null,
        string info = "MemoDesk-E2EE-v2")
    {
        using var myEcdh = ECDiffieHellman.Create();
        myEcdh.ImportPkcs8PrivateKey(Convert.FromBase64String(myPrivateKeyBase64), out _);

        using var peerEcdh = ECDiffieHellman.Create();
        peerEcdh.ImportSubjectPublicKeyInfo(Convert.FromBase64String(peerPublicKeyBase64), out _);

        var rawSecret = myEcdh.DeriveRawSecretAgreement(peerEcdh.PublicKey);
        return HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            rawSecret,
            outputLength: 32,
            salt: salt,
            info: Encoding.UTF8.GetBytes(info));
    }

    public static string SignData(string ecdsaPrivateKeyBase64, byte[] data)
    {
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportPkcs8PrivateKey(Convert.FromBase64String(ecdsaPrivateKeyBase64), out _);
        var sig = ecdsa.SignData(data, HashAlgorithmName.SHA256);
        return Convert.ToBase64String(sig);
    }

    public static bool VerifySignature(string ecdsaPublicKeyBase64, byte[] data, string signatureBase64)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(ecdsaPublicKeyBase64), out _);
            var sig = Convert.FromBase64String(signatureBase64);
            return ecdsa.VerifyData(data, sig, HashAlgorithmName.SHA256);
        }
        catch
        {
            return false;
        }
    }

    public static string ProtectLocalSecret(string plaintext)
    {
        var bytes = Encoding.UTF8.GetBytes(plaintext);
        if (OperatingSystem.IsWindows())
        {
            var protectedBytes = ProtectedData.Protect(bytes, DpapiEntropy, DataProtectionScope.CurrentUser);
            return "DPAPI:" + Convert.ToBase64String(protectedBytes);
        }
        return Convert.ToBase64String(bytes);
    }

    public static string UnprotectLocalSecret(string stored)
    {
        if (stored.StartsWith("DPAPI:", StringComparison.Ordinal))
        {
            var raw = Convert.FromBase64String(stored[6..]);
            if (OperatingSystem.IsWindows())
            {
                var unprotected = ProtectedData.Unprotect(raw, DpapiEntropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(unprotected);
            }
        }
        return stored;
    }

    public static string GenerateSymmetricKeyBase64()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(key);
    }

    public static (string CipherBase64, string NonceBase64, string TagBase64) EncryptBytes(byte[] key, byte[] plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plaintext, cipher, tag);

        return (
            Convert.ToBase64String(cipher),
            Convert.ToBase64String(nonce),
            Convert.ToBase64String(tag));
    }

    public static byte[] DecryptBytes(byte[] key, string cipherBase64, string nonceBase64, string tagBase64)
    {
        var cipher = Convert.FromBase64String(cipherBase64);
        var nonce = Convert.FromBase64String(nonceBase64);
        var tag = Convert.FromBase64String(tagBase64);
        var plaintext = new byte[cipher.Length];

        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(nonce, cipher, tag, plaintext);
        return plaintext;
    }

    public static (string CipherBase64, string NonceBase64, string TagBase64) EncryptText(byte[] key, string plaintext) =>
        EncryptBytes(key, Encoding.UTF8.GetBytes(plaintext));

    public static string DecryptText(byte[] key, string cipherBase64, string nonceBase64, string tagBase64) =>
        Encoding.UTF8.GetString(DecryptBytes(key, cipherBase64, nonceBase64, tagBase64));

    public static string ComputeSha256Hex(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static async Task<string> ComputeFileSha256HexAsync(string filePath, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
