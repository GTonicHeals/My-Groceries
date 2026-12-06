using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyGroceries.Tests.Infrastructure;

/// <summary>
/// An in-process WebAuthn authenticator holding one passkey (ES256, "none" attestation), standing in for the
/// browser's <c>navigator.credentials.create()</c> / <c>get()</c>: it turns the options JSON the server hands out
/// into the credential JSON the browser would post back, so the real Identity passkey ceremony runs end to end.
/// </summary>
public sealed class FakeAuthenticator : IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private byte[]? _userHandle;
    private uint _signCount;

    /// <param name="origin">The page origin the browser would report (the test host is http://localhost).</param>
    public FakeAuthenticator(string origin = "http://localhost") => Origin = origin;

    /// <summary>The origin the next ceremony reports; change it to play a look-alike site relaying the ceremony.</summary>
    public string Origin { get; set; }

    public byte[] CredentialId { get; } = RandomNumberGenerator.GetBytes(16);

    /// <summary>The credential id as it appears in URLs (base64url).</summary>
    public string Id => Base64Url.EncodeToString(CredentialId);

    /// <summary>Creates the passkey: the JSON of the <c>PublicKeyCredential</c> that <c>create()</c> returns.</summary>
    public string Create(string creationOptionsJson)
    {
        var options = JsonNode.Parse(creationOptionsJson)!;
        var rpId = (string?)options["rp"]?["id"] ?? new Uri(Origin).Host;
        _userHandle = Base64Url.DecodeFromChars((string)options["user"]!["id"]!);
        var clientData = ClientData("webauthn.create", (string)options["challenge"]!);

        var p = _key.ExportParameters(includePrivateParameters: false);
        var coseKey = new Cbor().Map(5)
            .Int(1).Int(2)      // kty: EC2
            .Int(3).Int(-7)     // alg: ES256
            .Int(-1).Int(1)     // crv: P-256
            .Int(-2).Bytes(p.Q.X!)
            .Int(-3).Bytes(p.Q.Y!)
            .ToArray();
        var authData = Concat(
            SHA256.HashData(Encoding.UTF8.GetBytes(rpId)),
            [0x45], // flags: user present, user verified, attested credential data
            BigEndian(_signCount),
            new byte[16], // AAGUID
            [(byte)(CredentialId.Length >> 8), (byte)CredentialId.Length],
            CredentialId,
            coseKey);
        var attestationObject = new Cbor().Map(3)
            .Text("fmt").Text("none")
            .Text("attStmt").Map(0)
            .Text("authData").Bytes(authData)
            .ToArray();

        return JsonSerializer.Serialize(new
        {
            id = Id,
            rawId = Id,
            type = "public-key",
            authenticatorAttachment = "platform",
            response = new
            {
                clientDataJSON = Base64Url.EncodeToString(clientData),
                attestationObject = Base64Url.EncodeToString(attestationObject),
                transports = new[] { "internal" },
            },
            clientExtensionResults = new { },
        });
    }

    /// <summary>Signs in with the passkey: the JSON of the <c>PublicKeyCredential</c> that <c>get()</c> returns.</summary>
    public string Get(string requestOptionsJson)
    {
        var options = JsonNode.Parse(requestOptionsJson)!;
        var rpId = (string?)options["rpId"] ?? new Uri(Origin).Host;
        var clientData = ClientData("webauthn.get", (string)options["challenge"]!);

        _signCount++;
        var authData = Concat(
            SHA256.HashData(Encoding.UTF8.GetBytes(rpId)),
            [0x05], // flags: user present, user verified
            BigEndian(_signCount));
        var signature = _key.SignData(
            Concat(authData, SHA256.HashData(clientData)),
            HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence);

        return JsonSerializer.Serialize(new
        {
            id = Id,
            rawId = Id,
            type = "public-key",
            authenticatorAttachment = "platform",
            response = new
            {
                clientDataJSON = Base64Url.EncodeToString(clientData),
                authenticatorData = Base64Url.EncodeToString(authData),
                signature = Base64Url.EncodeToString(signature),
                userHandle = _userHandle is null ? null : Base64Url.EncodeToString(_userHandle),
            },
            clientExtensionResults = new { },
        });
    }

    public void Dispose() => _key.Dispose();

    private byte[] ClientData(string type, string challenge) =>
        JsonSerializer.SerializeToUtf8Bytes(new { type, challenge, origin = Origin, crossOrigin = false });

    private static byte[] BigEndian(uint value) =>
        [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(b => b).ToArray();

    /// <summary>Just enough of a CBOR writer for an attestation object and a COSE key.</summary>
    private sealed class Cbor
    {
        private readonly MemoryStream _out = new();

        public Cbor Map(int count) => Head(5, (ulong)count);

        public Cbor Int(long value) => value >= 0 ? Head(0, (ulong)value) : Head(1, (ulong)(-1 - value));

        public Cbor Bytes(byte[] value)
        {
            Head(2, (ulong)value.Length);
            _out.Write(value);
            return this;
        }

        public Cbor Text(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            Head(3, (ulong)bytes.Length);
            _out.Write(bytes);
            return this;
        }

        public byte[] ToArray() => _out.ToArray();

        private Cbor Head(int major, ulong value)
        {
            var m = (byte)(major << 5);
            if (value < 24) _out.WriteByte((byte)(m | (byte)value));
            else if (value < 256) { _out.WriteByte((byte)(m | 24)); _out.WriteByte((byte)value); }
            else { _out.WriteByte((byte)(m | 25)); _out.WriteByte((byte)(value >> 8)); _out.WriteByte((byte)value); }
            return this;
        }
    }
}
