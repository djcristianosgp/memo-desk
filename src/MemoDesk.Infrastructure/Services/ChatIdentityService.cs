using System.Text;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Security;

namespace MemoDesk.Infrastructure.Services;

public sealed class ChatIdentityService(ISettingsService settingsService) : IChatIdentityService
{
    public Guid LocalPeerId { get; private set; }
    public string EcdhPublicKeyBase64 { get; private set; } = string.Empty;
    public string EcdhPrivateKeyBase64 { get; private set; } = string.Empty;
    public string EcdsaPublicKeyBase64 { get; private set; } = string.Empty;
    public string EcdsaPrivateKeyBase64 { get; private set; } = string.Empty;
    public string Fingerprint { get; private set; } = string.Empty;

    public async Task EnsureInitializedAsync(CancellationToken ct = default)
    {
        var s = settingsService.Current;
        var changed = false;

        if (s.PeerId == Guid.Empty)
        {
            s.PeerId = Guid.NewGuid();
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(s.IdentityPublicKeyBase64) ||
            string.IsNullOrWhiteSpace(s.IdentityPrivateKeyBase64))
        {
            var (pub, priv) = E2eeCrypto.GenerateIdentityKeyPair();
            s.IdentityPublicKeyBase64 = pub;
            s.IdentityPrivateKeyBase64 = E2eeCrypto.ProtectLocalSecret(priv);
            changed = true;
        }
        else if (!s.IdentityPrivateKeyBase64.StartsWith("DPAPI:", StringComparison.Ordinal))
        {
            // Migrate legacy plaintext key to DPAPI without changing identity
            s.IdentityPrivateKeyBase64 = E2eeCrypto.ProtectLocalSecret(s.IdentityPrivateKeyBase64);
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(s.IdentitySigningPublicKeyBase64) ||
            string.IsNullOrWhiteSpace(s.IdentitySigningPrivateKeyBase64))
        {
            var (sigPub, sigPriv) = E2eeCrypto.GenerateSigningKeyPair();
            s.IdentitySigningPublicKeyBase64 = sigPub;
            s.IdentitySigningPrivateKeyBase64 = E2eeCrypto.ProtectLocalSecret(sigPriv);
            changed = true;
        }
        else if (!s.IdentitySigningPrivateKeyBase64.StartsWith("DPAPI:", StringComparison.Ordinal))
        {
            s.IdentitySigningPrivateKeyBase64 = E2eeCrypto.ProtectLocalSecret(s.IdentitySigningPrivateKeyBase64);
            changed = true;
        }

        if (changed)
            await settingsService.SaveAsync(s, ct);

        LocalPeerId = s.PeerId;
        EcdhPublicKeyBase64 = s.IdentityPublicKeyBase64!;
        EcdhPrivateKeyBase64 = E2eeCrypto.UnprotectLocalSecret(s.IdentityPrivateKeyBase64!);
        EcdsaPublicKeyBase64 = s.IdentitySigningPublicKeyBase64!;
        EcdsaPrivateKeyBase64 = E2eeCrypto.UnprotectLocalSecret(s.IdentitySigningPrivateKeyBase64!);
        Fingerprint = E2eeCrypto.ComputeFingerprint(EcdhPublicKeyBase64, EcdsaPublicKeyBase64);
    }

    public byte[] SignPayload(byte[] data)
    {
        var sigB64 = E2eeCrypto.SignData(EcdsaPrivateKeyBase64, data);
        return Encoding.UTF8.GetBytes(sigB64);
    }

    public bool VerifyPayload(string ecdsaPublicKeyBase64, byte[] data, string signatureBase64) =>
        E2eeCrypto.VerifySignature(ecdsaPublicKeyBase64, data, signatureBase64);
}
