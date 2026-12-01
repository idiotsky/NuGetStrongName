using System.Buffers.Binary;
using System.Security.Cryptography;

namespace JIT.NuGetStrongName.Tool.Tests.Fixtures;

/// <summary>Generates throw-away strong-name key pairs (CAPI PRIVATEKEYBLOB, the .snk format) for tests.</summary>
public static class TestKeys
{
    private static readonly Lazy<byte[]> m_signing = new(() => Create(2048));
    private static readonly Lazy<byte[]> m_vendor = new(() => Create(1024));
    private static readonly Lazy<byte[]> m_enhancedSignature = new(() => Create(1024));

    public static byte[] SigningKey => m_signing.Value;

    public static byte[] VendorKey => m_vendor.Value;

    /// <summary>
    ///     Signature key of an enhanced strong name whose identity key is <see cref="VendorKey" />. Same size as the
    ///     identity key, because the signature slot is reserved for the identity key's modulus length.
    /// </summary>
    public static byte[] EnhancedSignatureKey => m_enhancedSignature.Value;

    /// <summary>
    ///     Signs a hash with an .snk key pair, returning the signature in CAPI (little-endian) byte order.
    /// </summary>
    public static byte[] SignHash(byte[] snk, byte[] hash, HashAlgorithmName algorithm)
    {
        int bitLength = BinaryPrimitives.ReadInt32LittleEndian(snk.AsSpan(12));
        int modulusLength = bitLength / 8;
        int primeLength = bitLength / 16;
        int offset = 20;

        byte[] Take(int length)
        {
            byte[] value = snk.AsSpan(offset, length).ToArray();
            Array.Reverse(value);
            offset += length;
            return value;
        }

        byte[] exponent = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(exponent, BinaryPrimitives.ReadUInt32LittleEndian(snk.AsSpan(16)));
        RSAParameters parameters = new()
                                   {
                                       Exponent = exponent.SkipWhile(b => b == 0).ToArray(),
                                       Modulus = Take(modulusLength),
                                       P = Take(primeLength),
                                       Q = Take(primeLength),
                                       DP = Take(primeLength),
                                       DQ = Take(primeLength),
                                       InverseQ = Take(primeLength),
                                       D = Take(modulusLength),
                                   };
        using RSA rsa = RSA.Create();
        rsa.ImportParameters(parameters);
        byte[] signature = rsa.SignHash(hash, algorithm, RSASignaturePadding.Pkcs1);
        Array.Reverse(signature);
        return signature;
    }

    private static byte[] Create(int bitLength)
    {
        using RSA rsa = RSA.Create(bitLength);
        RSAParameters p = rsa.ExportParameters(true);
        int modulusLength = bitLength / 8;
        int primeLength = bitLength / 16;
        byte[] blob = new byte[20 + modulusLength + primeLength * 5 + modulusLength];
        Span<byte> span = blob.AsSpan();
        span[0] = 0x07; // PRIVATEKEYBLOB
        span[1] = 0x02;
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], 0x00002400); // CALG_RSA_SIGN
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], 0x32415352); // RSA2
        BinaryPrimitives.WriteInt32LittleEndian(span[12..], bitLength);
        byte[] exponent = new byte[4];
        p.Exponent!.CopyTo(exponent, 4 - p.Exponent.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], BinaryPrimitives.ReadUInt32BigEndian(exponent));
        int offset = 20;

        void Put(byte[] value, int length)
        {
            byte[] little = value.Reverse().ToArray();
            little.CopyTo(blob, offset);
            offset += length;
        }

        Put(p.Modulus!, modulusLength);
        Put(p.P!, primeLength);
        Put(p.Q!, primeLength);
        Put(p.DP!, primeLength);
        Put(p.DQ!, primeLength);
        Put(p.InverseQ!, primeLength);
        Put(p.D!, modulusLength);
        return blob;
    }
}
