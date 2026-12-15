using System.Security.Cryptography;
using System.Text;

namespace MemoDesk.Core.Security;

public static class E2eeCrypto
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static (string PublicKeyBase64, string PrivateKeyBase64) GenerateIdentityKeyPair()
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var pub = Convert.ToBase64String(ecdh.PublicKey.ExportSubjectPublicKeyInfo());
        var priv = Convert.ToBase64String(ecdh.ExportPkcs8PrivateKey());
        return (pub, priv);
    }

    public static byte[] DeriveSharedAesKey(string myPrivateKeyBase64, string peerPublicKeyBase64)
    {
        using var myEcdh = ECDiffieHellman.Create();
        myEcdh.ImportPkcs8PrivateKey(Convert.FromBase64String(myPrivateKeyBase64), out _);

        using var peerEcdh = ECDiffieHellman.Create();
        peerEcdh.ImportSubjectPublicKeyInfo(Convert.FromBase64String(peerPublicKeyBase64), out _);

        return myEcdh.DeriveKeyFromHash(peerEcdh.PublicKey, HashAlgorithmName.SHA256);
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
}
