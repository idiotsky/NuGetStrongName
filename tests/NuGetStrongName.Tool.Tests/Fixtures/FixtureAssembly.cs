using System.Buffers.Binary;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using JIT.NuGetStrongName.Signing;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace JIT.NuGetStrongName.Tool.Tests.Fixtures;

/// <summary>Describes a small generated assembly. References are emitted with a null public key token unless given.</summary>
public sealed class FixtureAssembly
{
    public required string Name { get; init; }

    public Version Version { get; init; } = new(1, 2, 3, 4);

    public string? Culture { get; init; }

    /// <summary>Referenced assembly names; "Name=token" pins a token.</summary>
    public string[] References { get; init; } = [];

    /// <summary>Strong-name key (.snk blob) to sign with; null leaves the assembly unsigned.</summary>
    public byte[]? Key { get; init; }

    /// <summary>Only set the public key flag/key without a valid signature (public/delay signing).</summary>
    public bool PublicSignOnly { get; init; }

    public string[] InternalsVisibleTo { get; init; } = [];

    /// <summary>Name of a referenced assembly whose type is used as a typeof() custom attribute argument.</summary>
    public string? TypeArgumentFrom { get; init; }

    public bool ReferenceAssembly { get; init; }

    /// <summary>Manifest resources embedded in the assembly: resource name → content.</summary>
    public Dictionary<string, byte[]> EmbeddedResources { get; init; } = [];

    public bool PortablePdb { get; init; }

    /// <summary>Clears the ILOnly flag, as for a C++/CLI mixed-mode image.</summary>
    public bool NotILOnly { get; init; }

    /// <summary>
    ///     Appends a placeholder Authenticode signature (a WIN_CERTIFICATE with dummy PKCS#7 bytes) and points the
    ///     certificate table at it. Only its presence matters to the tool; the content is never validated.
    /// </summary>
    public bool Authenticode { get; init; }

    /// <summary>
    ///     Enhanced strong naming: <see cref="Key" /> stays the identity key in metadata (SHA-1), while the file is
    ///     signed with this key using SHA-256, declared in its public key, so a verifier that hashes with the identity
    ///     key's algorithm fails. An AssemblySignatureKeyAttribute carries this key's public key countersigned by
    ///     <see cref="Key" />. The key must have the same size as <see cref="Key" />.
    /// </summary>
    public byte[]? SignatureKey { get; init; }

    /// <summary>
    ///     With <see cref="SignatureKey" />, corrupts the countersignature in AssemblySignatureKeyAttribute.
    /// </summary>
    public bool TamperCountersignature { get; init; }

    /// <summary>Signs with <see cref="Key" /> using SHA-256, declared as the hash algorithm of its public key.</summary>
    public bool Sha256 { get; init; }

    public byte[] Build()
    {
        return Build(out _);
    }

    public byte[] Build(out byte[]? pdb)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"nsn-fixture-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var name = new AssemblyNameDefinition(Name, Version) { Culture = Culture ?? "" };
            using var assembly = AssemblyDefinition.CreateAssembly(name, Name, ModuleKind.Dll);
            ModuleDefinition module = assembly.MainModule;
            var marker = new TypeDefinition(Name, "Marker", TypeAttributes.Public | TypeAttributes.Class,
                module.TypeSystem.Object);
            module.Types.Add(marker);

            var ctor = new MethodDefinition(".ctor",
                MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName |
                MethodAttributes.RTSpecialName,
                module.TypeSystem.Void);
            ILProcessor il = ctor.Body.GetILProcessor();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call,
                module.ImportReference(new MethodReference(".ctor", module.TypeSystem.Void, module.TypeSystem.Object)
                                       { HasThis = true }));
            il.Emit(OpCodes.Ret);
            marker.Methods.Add(ctor);

            var references = new Dictionary<string, AssemblyNameReference>();
            foreach (string spec in References)
            {
                string[] parts = spec.Split('=');
                var reference = new AssemblyNameReference(parts[0], Version);
                if (parts.Length == 2)
                {
                    reference.PublicKeyToken = Convert.FromHexString(parts[1]);
                }

                module.AssemblyReferences.Add(reference);
                references[parts[0]] = reference;

                // Use the reference so it is meaningful metadata, like a compiler would.
                var foreign = new TypeReference(parts[0], "Marker", module, reference);
                marker.Fields.Add(new FieldDefinition($"f{parts[0].Replace(".", "")}", FieldAttributes.Public,
                    foreign));
            }

            var corlib = (AssemblyNameReference)module.TypeSystem.CoreLibrary;
            foreach (string friend in InternalsVisibleTo)
            {
                AddAttribute(module, corlib, "System.Runtime.CompilerServices", "InternalsVisibleToAttribute",
                    module.TypeSystem.String, friend);
            }

            if (TypeArgumentFrom is not null)
            {
                var typeType = new TypeReference("System", "Type", module, corlib);
                var target = new TypeReference(TypeArgumentFrom, "Marker", module, references[TypeArgumentFrom]);
                var attrType = new TypeReference("System.ComponentModel", "TypeConverterAttribute", module, corlib);
                var attrCtor = new MethodReference(".ctor", module.TypeSystem.Void, attrType) { HasThis = true };
                attrCtor.Parameters.Add(new ParameterDefinition(typeType));
                var attribute = new CustomAttribute(attrCtor);
                attribute.ConstructorArguments.Add(new CustomAttributeArgument(typeType, target));
                marker.CustomAttributes.Add(attribute);
            }

            if (ReferenceAssembly)
            {
                var attrType = new TypeReference("System.Runtime.CompilerServices", "ReferenceAssemblyAttribute",
                    module, corlib);
                assembly.CustomAttributes.Add(new CustomAttribute(
                    new MethodReference(".ctor", module.TypeSystem.Void, attrType) { HasThis = true }));
            }

            foreach ((string resourceName, byte[] content) in EmbeddedResources)
            {
                module.Resources.Add(new EmbeddedResource(resourceName, ManifestResourceAttributes.Public, content));
            }

            string path = Path.Combine(dir, $"{Name}.dll");
            var parameters = new WriterParameters();
            if (PortablePdb)
            {
                parameters.WriteSymbols = true;
                parameters.SymbolWriterProvider = new PortablePdbWriterProvider();
            }

            if (Key is not null)
            {
                assembly.Name.PublicKey = Sha256 ? Sha256PublicKey(Key) : StrongNameKey.FromBlob(Key).PublicKey;
                assembly.Name.HasPublicKey = true;
                if (SignatureKey is not null)
                {
                    AddSignatureKeyAttribute(module, corlib);
                }
                else if (!PublicSignOnly && !Sha256)
                {
                    parameters.StrongNameKeyBlob = Key;
                }
            }

            assembly.Write(path, parameters);
            string pdbPath = Path.ChangeExtension(path, ".pdb");
            pdb = File.Exists(pdbPath) ? File.ReadAllBytes(pdbPath) : null;
            byte[] image = File.ReadAllBytes(path);
            if (NotILOnly)
            {
                // Cecil refuses to write mixed-mode images,
                // so clear COMIMAGE_FLAGS_ILONLY in the CLI header afterward.
                int corHeader;
                using (var pe = new PEReader(new MemoryStream(image)))
                {
                    corHeader = pe.PEHeaders.CorHeaderStartOffset;
                }

                image[corHeader + 16] &= 0xFE;
            }

            if (SignatureKey is not null || Sha256)
            {
                SignWithSha256(image, SignatureKey ?? Key!);
            }

            if (Authenticode)
            {
                image = AppendAuthenticode(image);
            }

            return image;
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>
    ///     Adds a certificate table the way signtool does: an 8-byte-aligned WIN_CERTIFICATE after the last section,
    ///     addressed by file offset in data directory 4. Strong-name hashing excludes both, so an existing strong-name
    ///     signature stays valid.
    /// </summary>
    private static byte[] AppendAuthenticode(byte[] image)
    {
        int directoryOffset;
        using (var pe = new PEReader(new MemoryStream(image)))
        {
            bool pe32Plus = pe.PEHeaders.PEHeader!.Magic == PEMagic.PE32Plus;
            directoryOffset = pe.PEHeaders.PEHeaderStartOffset + (pe32Plus ? 112 : 96) + 4 * 8;
        }

        int start = (image.Length + 7) & ~7;
        byte[] certificate = [.. "dummy PKCS#7 signed data"u8];
        int length = 8 + certificate.Length;
        var result = new byte[start + ((length + 7) & ~7)];
        image.CopyTo(result, 0);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(start), length);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(start + 4), 0x0200); // WIN_CERT_REVISION_2_0
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(start + 6), 0x0002); // WIN_CERT_TYPE_PKCS_SIGNED_DATA
        certificate.CopyTo(result, start + 8);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(directoryOffset), start);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(directoryOffset + 4), result.Length - start);
        return result;
    }

    /// <summary>
    ///     A key's public key blob declaring SHA-256 as its hash algorithm (as "sn -p key.snk pub.snk sha256").
    /// </summary>
    private static byte[] Sha256PublicKey(byte[] key)
    {
        byte[] publicKey = StrongNameKey.FromBlob(key).PublicKey;
        BinaryPrimitives.WriteUInt32LittleEndian(publicKey.AsSpan(4), 0x800c); // CALG_SHA_256
        return publicKey;
    }

    /// <summary>
    ///     Adds [AssemblySignatureKey(signature public key, countersignature)], where the countersignature is the
    ///     identity key's signature over the signature public key, hashed with the identity key's algorithm (SHA-1).
    /// </summary>
    private void AddSignatureKeyAttribute(ModuleDefinition module, IMetadataScope corlib)
    {
        byte[] signaturePublicKey = Sha256PublicKey(SignatureKey!);
        byte[] countersignature = TestKeys.SignHash(Key!, SHA1.HashData(signaturePublicKey), HashAlgorithmName.SHA1);
        if (TamperCountersignature)
        {
            countersignature[0] ^= 0xFF;
        }

        var attrType = new TypeReference("System.Reflection", "AssemblySignatureKeyAttribute", module, corlib);
        var ctor = new MethodReference(".ctor", module.TypeSystem.Void, attrType) { HasThis = true };
        ctor.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
        ctor.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
        var attribute = new CustomAttribute(ctor);
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String,
            Convert.ToHexStringLower(signaturePublicKey)));
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String,
            Convert.ToHexStringLower(countersignature)));
        module.Assembly.CustomAttributes.Add(attribute);
    }

    /// <summary>
    ///     Sets COMIMAGE_FLAGS_STRONGNAMESIGNED and fills the reserved signature slot with a SHA-256 signature.
    /// </summary>
    private static void SignWithSha256(byte[] image, byte[] key)
    {
        int corHeader;
        int signatureOffset;
        using (var pe = new PEReader(new MemoryStream(image)))
        {
            corHeader = pe.PEHeaders.CorHeaderStartOffset;
            pe.PEHeaders.TryGetDirectoryOffset(pe.PEHeaders.CorHeader!.StrongNameSignatureDirectory,
                out signatureOffset);
        }

        image[corHeader + 16] |= 0x08;
        byte[] hash = StrongNameIdentity.ComputeSigningHash(image, HashAlgorithmName.SHA256)!;
        byte[] signature = TestKeys.SignHash(key, hash, HashAlgorithmName.SHA256);
        signature.CopyTo(image, signatureOffset);
    }

    private static void AddAttribute(ModuleDefinition module, IMetadataScope scope, string ns, string type,
        TypeReference argType, object value)
    {
        var attrType = new TypeReference(ns, type, module, scope);
        var ctor = new MethodReference(".ctor", module.TypeSystem.Void, attrType) { HasThis = true };
        ctor.Parameters.Add(new ParameterDefinition(argType));
        var attribute = new CustomAttribute(ctor);
        attribute.ConstructorArguments.Add(new CustomAttributeArgument(argType, value));
        module.Assembly.CustomAttributes.Add(attribute);
    }

    /// <summary>A minimal valid PE image without CLI metadata, standing in for a native DLL.</summary>
    public static byte[] NativeImage()
    {
        // Build a managed image and strip the CLI header data directory, leaving a valid PE that has no metadata.
        byte[] bytes = new FixtureAssembly { Name = "NativeStub" }.Build();
        var peOffset = BitConverter.ToInt32(bytes, 0x3c);
        int optionalHeader = peOffset + 24;
        bool isPe32Plus = BitConverter.ToUInt16(bytes, optionalHeader) == 0x20b;
        int cliDirectory = optionalHeader + (isPe32Plus ? 112 : 96) + 14 * 8;
        Array.Clear(bytes, cliDirectory, 8);
        return bytes;
    }
}
