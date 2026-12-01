using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using JIT.NuGetStrongName.Signing;

namespace JIT.NuGetStrongName.Inspection;

public sealed record AssemblyReferenceInfo(string Name, string? PublicKeyToken);

public sealed record AssemblyInfo(
    string Name,
    Version Version,
    string Culture,
    string? PublicKeyToken,
    SignatureState Signature,
    bool IsReferenceAssembly,
    IReadOnlyList<AssemblyReferenceInfo> References,
    bool IsILOnly,
    bool HasAuthenticode,
    string? PublicKey,
    IReadOnlyList<FriendAssembly> InternalsVisibleTo)
{
    public bool HasPublicKey => PublicKeyToken is not null;

    /// <summary>
    ///     Strong-named for its role: implementation assemblies need a verifiable signature; reference
    ///     assemblies (never loaded for execution) conventionally only carry the public key, often public-signed.
    /// </summary>
    public bool IsStrongNamedForRole(bool referenceRole)
    {
        return Signature switch
        {
            SignatureState.Valid or SignatureState.PlatformKey => true,
            SignatureState.Invalid => referenceRole || IsReferenceAssembly,
            _ => false,
        };
    }
}

public static class AssemblyInspector
{
    private const string CompilerServicesNamespace = "System.Runtime.CompilerServices";

    /// <summary>
    ///     Returns null when the file is not a managed assembly (not a PE, native image, netmodule).
    ///     Throws <see cref="InvalidDataException" /> for a PE with a CLI header whose metadata is corrupt.
    /// </summary>
    public static AssemblyInfo? Inspect(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Inspect(stream);
    }

    public static AssemblyInfo? Inspect(Stream stream)
    {
        using PEReader pe = new(stream, PEStreamOptions.LeaveOpen | PEStreamOptions.PrefetchEntireImage);
        CorHeader? corHeader;
        try
        {
            corHeader = pe.PEHeaders.CorHeader;
        }
        catch (BadImageFormatException)
        {
            return null; // not a PE image at all
        }

        if (corHeader is null || corHeader.MetadataDirectory.Size == 0)
        {
            return null; // native image
        }

        try
        {
            MetadataReader md = pe.GetMetadataReader();
            if (!md.IsAssembly)
            {
                return null;
            }

            AssemblyDefinition def = md.GetAssemblyDefinition();
            byte[] publicKey = md.GetBlobBytes(def.PublicKey);
            List<AssemblyReferenceInfo> references = md.AssemblyReferences
                .Select(md.GetAssemblyReference)
                .Select(r => new AssemblyReferenceInfo(
                            md.GetString(r.Name),
                            TokenOf(md.GetBlobBytes(r.PublicKeyOrToken), (r.Flags & AssemblyFlags.PublicKey) != 0)))
                .ToList();

            return new AssemblyInfo(
                md.GetString(def.Name),
                def.Version,
                md.GetString(def.Culture),
                publicKey.Length == 0 ? null : Convert.ToHexStringLower(StrongNameIdentity.ComputeToken(publicKey)),
                StrongNameIdentity.Verify(pe),
                HasReferenceAssemblyAttribute(md),
                references,
                (corHeader.Flags & CorFlags.ILOnly) != 0 && corHeader.ManagedNativeHeaderDirectory.Size == 0,
                pe.PEHeaders.PEHeader!.CertificateTableDirectory.Size > 0,
                publicKey.Length == 0 ? null : Convert.ToHexStringLower(publicKey),
                ReadInternalsVisibleTo(md));
        }
        catch (BadImageFormatException ex)
        {
            throw new InvalidDataException($"corrupt managed assembly: {ex.Message}", ex);
        }
    }

    /// <summary>
    ///     The manifest resources stored inside the assembly file itself (not linked files or other assemblies).
    /// </summary>
    public static List<(string Name, byte[] Content)> ReadEmbeddedResources(string path)
    {
        using PEReader pe = new(File.OpenRead(path), PEStreamOptions.PrefetchEntireImage);
        MetadataReader md = pe.GetMetadataReader();
        List<(string Name, byte[] Content)> resources = new();
        if (pe.PEHeaders.CorHeader!.ResourcesDirectory.Size == 0)
        {
            return resources;
        }

        PEMemoryBlock section = pe.GetSectionData(pe.PEHeaders.CorHeader.ResourcesDirectory.RelativeVirtualAddress);
        foreach (ManifestResourceHandle handle in md.ManifestResources)
        {
            ManifestResource resource = md.GetManifestResource(handle);
            if (!resource.Implementation.IsNil)
            {
                continue;
            }

            // Each embedded resource is a 4-byte length followed by its bytes, at its offset in the resources
            // directory.
            BlobReader reader = section.GetReader((int)resource.Offset, section.Length - (int)resource.Offset);
            resources.Add((md.GetString(resource.Name), reader.ReadBytes(reader.ReadInt32())));
        }

        return resources;
    }

    private static string? TokenOf(byte[] keyOrToken, bool isFullKey)
    {
        if (keyOrToken.Length == 0)
        {
            return null;
        }

        return Convert.ToHexStringLower(isFullKey ? StrongNameIdentity.ComputeToken(keyOrToken) : keyOrToken);
    }

    private static bool HasReferenceAssemblyAttribute(MetadataReader md)
    {
        return AssemblyAttributes(md, CompilerServicesNamespace, "ReferenceAssemblyAttribute").Any();
    }

    private static List<FriendAssembly> ReadInternalsVisibleTo(MetadataReader md)
    {
        List<FriendAssembly> friends = new();
        foreach (CustomAttribute attribute in AssemblyAttributes(md, CompilerServicesNamespace,
                     "InternalsVisibleToAttribute"))
        {
            BlobReader blob = md.GetBlobReader(attribute.Value);
            if (blob.Length < 2 || blob.ReadUInt16() != 1)
            {
                continue; // no custom attribute prolog
            }

            if (blob.ReadSerializedString() is { } value && FriendAssembly.Parse(value) is { } friend)
            {
                friends.Add(friend);
            }
        }

        return friends;
    }

    /// <summary>Assembly-level attributes of the given type, matched by namespace and name.</summary>
    internal static IEnumerable<CustomAttribute> AssemblyAttributes(MetadataReader md, string ns, string typeName)
    {
        foreach (CustomAttributeHandle handle in md.GetAssemblyDefinition().GetCustomAttributes())
        {
            CustomAttribute attribute = md.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference)
            {
                continue;
            }

            EntityHandle parent = md.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
            if (parent.Kind == HandleKind.TypeReference)
            {
                TypeReference type = md.GetTypeReference((TypeReferenceHandle)parent);
                if (md.StringComparer.Equals(type.Name, typeName) && md.StringComparer.Equals(type.Namespace, ns))
                {
                    yield return attribute;
                }
            }
        }
    }
}
