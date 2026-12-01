using System.Reflection.PortableExecutable;
using JIT.NuGetStrongName.Inspection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace JIT.NuGetStrongName.Signing;

public sealed record RewriteResult(IReadOnlyList<string> ReferencesRewritten, IReadOnlyList<string> Warnings);

/// <summary>
///     Rewrites assembly references, InternalsVisibleTo friends, type-valued custom attribute arguments and embedded
///     assembly resources, then strong-name signs the assembly with Mono.Cecil. Assembly versions are never changed.
/// </summary>
public static class AssemblyRewriter
{
    public static RewriteResult Rewrite(
        string path,
        StrongNameKey key,
        IReadOnlyDictionary<string, string> referenceRewrites,
        IReadOnlyDictionary<string, string?> friendKeys,
        IEnumerable<string> searchDirectories,
        IReadOnlyDictionary<string, string> resourceReplacements)
    {
        List<string> warnings = new();
        List<string> rewritten = new();
        SymbolKind symbols = DetectSymbols(path);
        if (symbols == SymbolKind.Native)
        {
            warnings.Add("native (Windows) PDB kept unchanged; it no longer matches the rewritten assembly");
        }

        using ExternalEnumStubResolver resolver = new();
        foreach (string dir in searchDirectories.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            resolver.AddSearchDirectory(dir);
        }

        ReaderParameters readerParameters = new()
                                            {
                                                InMemory = true,
                                                ReadingMode = ReadingMode.Immediate,
                                                AssemblyResolver = resolver,
                                                ReadSymbols = symbols is SymbolKind.Portable or SymbolKind.Embedded,
                                                SymbolReaderProvider = symbols switch
                                                {
                                                    SymbolKind.Portable => new PortablePdbReaderProvider(),
                                                    SymbolKind.Embedded => new EmbeddedPortablePdbReaderProvider(),
                                                    _ => null,
                                                },
                                            };

        using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path, readerParameters);
        ModuleDefinition module = assembly.MainModule;
        resolver.CollectEnumConstantTypes(module);

        // Type arguments in custom attributes are stored as assembly-qualified strings. Cecil maps them onto
        // the module's assembly references, so decoding every attribute up front makes them re-serialize with
        // the rewritten tokens; anything undecodable is reported (and caught later by package verification).
        DecodeCustomAttributes(assembly, warnings);

        Dictionary<string, byte[]> tokens = referenceRewrites.ToDictionary(kv => kv.Key,
            kv => Convert.FromHexString(kv.Value), StringComparer.OrdinalIgnoreCase);
        foreach (AssemblyNameReference reference in module.AssemblyReferences)
        {
            if (!reference.HasPublicKey && (reference.PublicKeyToken is null || reference.PublicKeyToken.Length == 0)
                                        && tokens.TryGetValue(reference.Name, out byte[]? token))
            {
                reference.PublicKeyToken = token;
                rewritten.Add($"{reference.Name}, Version={reference.Version} -> {Convert.ToHexStringLower(token)}");
            }
        }

        RewriteInternalsVisibleTo(assembly, key, friendKeys);

        // Embedded resources replaced by their rewritten content (assemblies embedded in this one), name → file.
        for (int i = 0; i < module.Resources.Count; i++)
        {
            if (module.Resources[i] is EmbeddedResource resource &&
                resourceReplacements.TryGetValue(resource.Name, out string? replacement))
            {
                module.Resources[i] = new EmbeddedResource(resource.Name, resource.Attributes,
                    File.ReadAllBytes(replacement));
            }
        }

        assembly.Name.PublicKey = key.PublicKey;
        assembly.Name.HasPublicKey = true;

        WriterParameters writerParameters = new()
                                            {
                                                StrongNameKeyBlob = key.KeyBlob,
                                                DeterministicMvid = false,
                                                WriteSymbols = symbols is SymbolKind.Portable or SymbolKind.Embedded,
                                                SymbolWriterProvider = symbols switch
                                                {
                                                    SymbolKind.Portable => new PortablePdbWriterProvider(),
                                                    SymbolKind.Embedded => new EmbeddedPortablePdbWriterProvider(),
                                                    _ => null,
                                                },
                                            };

        assembly.Write(path, writerParameters);
        return new RewriteResult(rewritten, warnings);
    }

    /// <summary>
    ///     Rewrites each listed InternalsVisibleTo entry to "Name, PublicKey=hex"; other entries are unchanged.
    /// </summary>
    /// <param name="assembly">
    ///     The assembly being rewritten, whose assembly-level attributes are edited in place.
    /// </param>
    /// <param name="key">The signing key, whose public key is written for friends mapped to null.</param>
    /// <param name="friendKeys">Friend name → full public key (hex) to write, null meaning the signing key.</param>
    private static void RewriteInternalsVisibleTo(AssemblyDefinition assembly, StrongNameKey key,
        IReadOnlyDictionary<string, string?> friendKeys)
    {
        string signingKeyHex = Convert.ToHexStringLower(key.PublicKey);
        const string internalsVisibleToAttribute = "System.Runtime.CompilerServices.InternalsVisibleToAttribute";
        foreach (CustomAttribute attribute in assembly.CustomAttributes.Where
                 (a => a.AttributeType.FullName == internalsVisibleToAttribute &&
                       a.ConstructorArguments.Count == 1))
        {
            // Parse exactly as the inspector did, so only entries the planner looked at change.
            if (attribute.ConstructorArguments[0].Value is string value && FriendAssembly.Parse(value) is { } friend &&
                friendKeys.TryGetValue(friend.Name, out string? friendKey))
            {
                attribute.ConstructorArguments[0] = new CustomAttributeArgument(
                    attribute.ConstructorArguments[0].Type, $"{friend.Name}, PublicKey={friendKey ?? signingKeyHex}");
            }
        }
    }

    private static void DecodeCustomAttributes(AssemblyDefinition assembly, List<string> warnings)
    {
        int unreadable = 0;

        void Visit(ICustomAttributeProvider provider)
        {
            if (!provider.HasCustomAttributes)
            {
                return;
            }

            foreach (CustomAttribute attribute in provider.CustomAttributes)
            {
                try
                {
                    _ = attribute.ConstructorArguments.Count + attribute.Fields.Count + attribute.Properties.Count;
                }
                catch (Exception ex) when (ex is AssemblyResolutionException or InvalidOperationException
                                               or NotSupportedException or ArgumentException)
                {
                    unreadable++;
                }
            }
        }

        Visit(assembly);
        foreach (ModuleDefinition module in assembly.Modules)
        {
            Visit(module);
            foreach (TypeDefinition type in module.GetTypes())
            {
                Visit(type);
                foreach (GenericParameter gp in type.GenericParameters)
                {
                    Visit(gp);
                }

                foreach (FieldDefinition field in type.Fields)
                {
                    Visit(field);
                }

                foreach (PropertyDefinition property in type.Properties)
                {
                    Visit(property);
                }

                foreach (EventDefinition @event in type.Events)
                {
                    Visit(@event);
                }

                foreach (MethodDefinition method in type.Methods)
                {
                    Visit(method);
                    Visit(method.MethodReturnType);
                    foreach (ParameterDefinition parameter in method.Parameters)
                    {
                        Visit(parameter);
                    }

                    foreach (GenericParameter gp in method.GenericParameters)
                    {
                        Visit(gp);
                    }
                }
            }
        }

        if (unreadable > 0)
        {
            warnings.Add($"{unreadable} custom attribute(s) could not be decoded and were kept byte-for-byte");
        }
    }

    /// <summary>
    ///     Writing a constant whose type is an enum makes Cecil resolve that enum for its underlying type. When the
    ///     enum lives outside the package (a dependency's LogEventLevel as a parameter default), this resolver falls
    ///     back to an in-memory stub assembly declaring just those enums, each with the type of the stored constant as
    ///     its underlying type, so the constant is written back unchanged. Stubs are never written.
    /// </summary>
    private sealed class ExternalEnumStubResolver : DefaultAssemblyResolver
    {
        // Assembly name → enum type reference (by full name) → CLR type of its stored constants.
        private readonly Dictionary<string, Dictionary<string, (TypeReference Type, Type UnderlyingType)>>
            m_enumTypesByAssembly = new(StringComparer.Ordinal);

        public void CollectEnumConstantTypes(ModuleDefinition module)
        {
            foreach (TypeDefinition type in module.GetTypes())
            {
                foreach (FieldDefinition field in type.Fields.Where(f => f.HasConstant))
                {
                    Collect(field.FieldType, field.Constant);
                }

                foreach (PropertyDefinition property in type.Properties.Where(p => p.HasConstant))
                {
                    Collect(property.PropertyType, property.Constant);
                }

                foreach (ParameterDefinition parameter in type.Methods.SelectMany(m => m.Parameters)
                             .Where(p => p.HasConstant))
                {
                    Collect(parameter.ParameterType, parameter.Constant);
                }
            }
        }

        private void Collect(TypeReference type, object? constant)
        {
            // Unwrapped as Cecil does when it picks a constant's element type.
            while (true)
            {
                if (type is OptionalModifierType or RequiredModifierType or ByReferenceType)
                {
                    type = ((TypeSpecification)type).ElementType;
                }
                else if (type is GenericInstanceType { ElementType.FullName: "System.Nullable`1" } nullable)
                {
                    type = nullable.GenericArguments[0];
                }
                else
                {
                    break;
                }
            }

            if (constant is null || type.MetadataType != MetadataType.ValueType ||
                type.Scope is not AssemblyNameReference scope)
            {
                return;
            }

            if (!m_enumTypesByAssembly.TryGetValue(scope.Name,
                    out Dictionary<string, (TypeReference Type, Type UnderlyingType)>? enumTypes))
            {
                m_enumTypesByAssembly[scope.Name] = enumTypes = new Dictionary<string, (TypeReference, Type)>();
            }

            Type underlyingType = constant.GetType();
            if (enumTypes.TryGetValue(type.FullName, out (TypeReference Type, Type UnderlyingType) known) &&
                known.UnderlyingType != underlyingType)
            {
                string storedTypeNames = $"{known.UnderlyingType.Name} and {underlyingType.Name}";
                throw new InvalidOperationException(
                    $"constants of enum {type.FullName} in {scope.Name} are stored as both {storedTypeNames}");
            }

            enumTypes[type.FullName] = (type, underlyingType);
        }

        public override AssemblyDefinition Resolve(AssemblyNameReference name)
        {
            try
            {
                return base.Resolve(name);
            }
            catch (AssemblyResolutionException) when (m_enumTypesByAssembly.ContainsKey(name.Name))
            {
                AssemblyDefinition stub = CreateStub(name, m_enumTypesByAssembly[name.Name].Values);
                RegisterAssembly(stub);
                return stub;
            }
        }

        private static AssemblyDefinition CreateStub(AssemblyNameReference assemblyReference,
            IEnumerable<(TypeReference Type, Type UnderlyingType)> enumTypes)
        {
            AssemblyNameDefinition stubAssemblyName = new(assemblyReference.Name, assemblyReference.Version)
                                                      {
                                                          Culture = assemblyReference.Culture,
                                                          PublicKeyToken = assemblyReference.PublicKeyToken,
                                                      };
            AssemblyDefinition stub = AssemblyDefinition.CreateAssembly(stubAssemblyName, assemblyReference.Name,
                ModuleKind.Dll);
            ModuleDefinition module = stub.MainModule;
            TypeReference enumBaseType = module.ImportReference(typeof(Enum));
            Dictionary<string, TypeDefinition> stubTypes = new(StringComparer.Ordinal);

            TypeDefinition GetOrAdd(TypeReference type, Type? underlyingType)
            {
                if (stubTypes.TryGetValue(type.FullName, out TypeDefinition? stubType))
                {
                    return stubType;
                }

                stubType = underlyingType is null
                    ? new TypeDefinition(type.Namespace, type.Name, TypeAttributes.Public, module.TypeSystem.Object)
                    : new TypeDefinition(type.Namespace, type.Name, TypeAttributes.Public | TypeAttributes.Sealed,
                        enumBaseType);
                if (underlyingType is not null)
                {
                    stubType.Fields.Add(new FieldDefinition("value__",
                        FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName,
                        module.ImportReference(underlyingType)));
                }

                if (type.DeclaringType is { } declaringType)
                {
                    stubType.Attributes = (stubType.Attributes & ~TypeAttributes.VisibilityMask) |
                                          TypeAttributes.NestedPublic;
                    GetOrAdd(declaringType, null).NestedTypes.Add(stubType);
                }
                else
                {
                    module.Types.Add(stubType);
                }

                stubTypes[type.FullName] = stubType;
                return stubType;
            }

            foreach ((TypeReference type, Type underlyingType) in enumTypes)
            {
                GetOrAdd(type, underlyingType);
            }

            return stub;
        }
    }

    private enum SymbolKind
    {
        None,
        Portable,
        Embedded,
        Native,
    }

    private static SymbolKind DetectSymbols(string path)
    {
        using (PEReader pe = new(File.OpenRead(path)))
        {
            if (pe.ReadDebugDirectory().Any(e => e.Type == DebugDirectoryEntryType.EmbeddedPortablePdb))
            {
                return SymbolKind.Embedded;
            }
        }

        string pdb = Path.ChangeExtension(path, ".pdb");
        if (!File.Exists(pdb))
        {
            return SymbolKind.None;
        }

        Span<byte> header = stackalloc byte[4];
        using FileStream stream = File.OpenRead(pdb);
        return stream.Read(header) == 4 && header.SequenceEqual("BSJB"u8) ? SymbolKind.Portable : SymbolKind.Native;
    }
}
