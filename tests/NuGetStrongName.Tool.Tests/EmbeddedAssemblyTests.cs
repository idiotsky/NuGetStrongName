using JIT.NuGetStrongName.Inspection;
using JIT.NuGetStrongName.Signing;
using JIT.NuGetStrongName.Tool.Tests.Fixtures;
using Mono.Cecil;

namespace JIT.NuGetStrongName.Tool.Tests;

/// <summary>
///     Assemblies embedded as manifest resources and referenced by name from their host, loaded at run time by the
///     host (as NAudio.Lame does with LameDLLWrap). .NET Framework binds such a reference by strong name, so the embedded
///     copies are signed along with their host.
/// </summary>
[TestFixture]
public sealed class EmbeddedAssemblyTests : CliTestBase
{
    private const string GroupPath = "lib/netstandard2.0";
    private const string X86WrapResourceName = "Audio.Lame.x86.Wrap.dll";
    private const string X64WrapResourceName = "Audio.Lame.x64.Wrap.dll";
    private const string UnreferencedResourceName = "Audio.Lame.Unused.dll";
    private const string TextResourceName = "Audio.Lame.notes.txt";

    private string BuildPackage(FixtureAssembly host)
    {
        return new FixturePackage { Id = "Audio.Lame", Version = "2.1.0" }
            .Add(GroupPath, host)
            .Write(Path.Combine(Work, "input feed"));
    }

    private static Dictionary<string, byte[]> UnsignedEmbeddedResources()
    {
        return new Dictionary<string, byte[]>
               {
                   [X86WrapResourceName] = new FixtureAssembly { Name = "Wrap" }.Build(),
                   [X64WrapResourceName] = new FixtureAssembly { Name = "Wrap", Version = new Version(1, 2, 3, 4) }
                       .Build(),
                   [UnreferencedResourceName] = new FixtureAssembly { Name = "Unused" }.Build(),
                   [TextResourceName] = "not an assembly"u8.ToArray(),
               };
    }

    private static Dictionary<string, byte[]> ReadResources(byte[] image)
    {
        using ModuleDefinition module = ModuleDefinition.ReadModule(new MemoryStream(image));
        return module.Resources.OfType<EmbeddedResource>().ToDictionary(r => r.Name, r => r.GetResourceData());
    }

    [Test]
    public async Task Signs_embedded_assemblies_the_host_references_and_rewrites_the_host_reference()
    {
        Dictionary<string, byte[]> originalResources = UnsignedEmbeddedResources();
        string input = BuildPackage(new FixtureAssembly
                                    {
                                        Name = "Audio.Lame",
                                        References = ["Wrap"],
                                        EmbeddedResources = originalResources,
                                    });
        string token = TokenOf(TestKeys.SigningKey);
        string output = Path.Combine(Work, "signed output");

        CliResult result = await RunAsync("sign-package", "--input", input, "--key-file",
            WriteKey(TestKeys.SigningKey), "--output", output, "--output-version", "2.1.0-signed");

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        string outputPath = result.Json.GetProperty("outputPath").GetString()!;
        byte[] host = ReadEntries(outputPath)[$"{GroupPath}/Audio.Lame.dll"];
        AssemblyInfo hostInfo = Inspect(host)!;
        Assert.That(hostInfo.Signature, Is.EqualTo(SignatureState.Valid));
        Assert.That(hostInfo.PublicKeyToken, Is.EqualTo(token));
        Assert.That(hostInfo.References.Single(r => r.Name == "Wrap").PublicKeyToken, Is.EqualTo(token));

        Dictionary<string, byte[]> resources = ReadResources(host);
        Assert.That(resources.Keys, Is.EquivalentTo(originalResources.Keys));
        foreach (string wrap in new[] { X86WrapResourceName, X64WrapResourceName })
        {
            AssemblyInfo wrapInfo = Inspect(resources[wrap])!;
            Assert.That(wrapInfo.Signature, Is.EqualTo(SignatureState.Valid), wrap);
            Assert.That(wrapInfo.PublicKeyToken, Is.EqualTo(token), wrap);
            Assert.That(result.Assembly(GroupPath, $"Audio.Lame.dll!{wrap}").GetProperty("outcome").GetString(),
                Is.EqualTo("signed"), wrap);
        }

        Assert.That(resources[UnreferencedResourceName], Is.EqualTo(originalResources[UnreferencedResourceName]),
            "an embedded assembly the host does not reference is kept byte-for-byte");
        Assert.That(resources[TextResourceName], Is.EqualTo(originalResources[TextResourceName]));

        CliResult verified = await RunAsync("verify-package", "--input", outputPath, "--public-key-token", token);
        Assert.That(verified.ExitCode, Is.EqualTo(0), verified.ToString());
    }

    [Test]
    public async Task Verify_rejects_a_strong_named_host_whose_referenced_embedded_assembly_is_unsigned()
    {
        string vendorToken = TokenOf(TestKeys.VendorKey);
        string input = BuildPackage(new FixtureAssembly
                                    {
                                        Name = "Audio.Lame",
                                        References = [$"Wrap={vendorToken}"],
                                        Key = TestKeys.VendorKey,
                                        EmbeddedResources = UnsignedEmbeddedResources(),
                                    });

        CliResult result = await RunAsync("verify-package", "--input", input);

        Assert.That(result.ExitCode, Is.EqualTo(1), result.ToString());
        Assert.That(result.StdErr, Does.Contain($"{GroupPath}/Audio.Lame.dll!{X86WrapResourceName}: not strong-named"));
        Assert.That(result.StdErr, Does.Not.Contain(UnreferencedResourceName));
    }

    [Test]
    public async Task A_strong_named_host_with_only_unreferenced_embedded_assemblies_is_already_strong_named()
    {
        var resources = new Dictionary<string, byte[]>
                        {
                            [UnreferencedResourceName] = new FixtureAssembly { Name = "Unused" }.Build(),
                        };
        string input = BuildPackage(new FixtureAssembly
                                    {
                                        Name = "Audio.Lame", Key = TestKeys.VendorKey, EmbeddedResources = resources,
                                    });

        CliResult result = await RunAsync("sign-package", "--input", input);

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        Assert.That(result.Status, Is.EqualTo("already-strong-named"));
    }
}
