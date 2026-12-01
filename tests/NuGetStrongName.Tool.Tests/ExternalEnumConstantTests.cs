using JIT.NuGetStrongName.Inspection;
using JIT.NuGetStrongName.Signing;
using JIT.NuGetStrongName.Tool.Tests.Fixtures;
using Mono.Cecil;

namespace JIT.NuGetStrongName.Tool.Tests;

/// <summary>
///     Constants (optional parameter defaults, const fields) typed as an enum from an assembly outside the package, as
///     Serilog sinks do with LogEventLevel. Mono.Cecil resolves that enum when it writes the constant.
/// </summary>
[TestFixture]
public sealed class ExternalEnumConstantTests : CliTestBase
{
    private const string GroupPath = "lib/netstandard2.0";
    private const string EntryPath = $"{GroupPath}/Log.Sink.dll";

    private string BuildPackage(string depReference)
    {
        return new FixturePackage { Id = "Log.Sink", Version = "4.2.0" }
            .Add(GroupPath, new FixtureAssembly
                            {
                                Name = "Log.Sink", References = [depReference], EnumConstantsFrom = "Dep",
                            })
            .Write(Path.Combine(Work, "input feed"));
    }

    private static void AssertConstantsUnchanged(byte[] image)
    {
        using ModuleDefinition module = ModuleDefinition.ReadModule(new MemoryStream(image));
        TypeDefinition marker = module.GetType("Log.Sink", "Marker");
        MethodDefinition configure = marker.Methods.Single(m => m.Name == "Configure");
        Assert.That(configure.Parameters[0].ParameterType.FullName, Is.EqualTo("Dep.Level"));
        Assert.That(configure.Parameters[0].Constant, Is.EqualTo(2).And.TypeOf<int>());
        Assert.That(configure.Parameters[1].ParameterType.FullName, Is.EqualTo("Dep.Outer/Inner"));
        Assert.That(configure.Parameters[1].Constant, Is.EqualTo((byte)7).And.TypeOf<byte>());
        Assert.That(configure.Parameters[2].ParameterType.FullName, Is.EqualTo("System.Nullable`1<Dep.Mode>"));
        Assert.That(configure.Parameters[2].Constant, Is.EqualTo((short)3).And.TypeOf<short>());
        FieldDefinition defaultLevel = marker.Fields.Single(f => f.Name == "DefaultLevel");
        Assert.That(defaultLevel.Constant, Is.EqualTo(2).And.TypeOf<int>());
    }

    [Test]
    public async Task Signs_an_assembly_whose_constants_are_typed_as_a_strong_named_dependency_enum()
    {
        string vendorToken = TokenOf(TestKeys.VendorKey);
        string input = BuildPackage($"Dep={vendorToken}");
        string token = TokenOf(TestKeys.SigningKey);

        CliResult result = await RunAsync("sign-package", "--input", input, "--key-file",
            WriteKey(TestKeys.SigningKey), "--output", Path.Combine(Work, "signed output"), "--output-version",
            "4.2.0-signed");

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        string outputPath = result.Json.GetProperty("outputPath").GetString()!;
        byte[] image = ReadEntries(outputPath)[EntryPath];
        AssemblyInfo info = Inspect(image)!;
        Assert.That(info.Signature, Is.EqualTo(SignatureState.Valid));
        Assert.That(info.References.Single(r => r.Name == "Dep").PublicKeyToken, Is.EqualTo(vendorToken));
        AssertConstantsUnchanged(image);

        CliResult verified = await RunAsync("verify-package", "--input", outputPath, "--public-key-token", token);
        Assert.That(verified.ExitCode, Is.EqualTo(0), verified.ToString());
    }

    [Test]
    public async Task Rewrites_a_mapped_dependency_reference_and_keeps_its_enum_constants()
    {
        string input = BuildPackage("Dep");
        string token = TokenOf(TestKeys.SigningKey);

        CliResult result = await RunAsync("sign-package", "--input", input, "--key-file",
            WriteKey(TestKeys.SigningKey), "--output", Path.Combine(Work, "signed output"), "--output-version",
            "4.2.0-signed", "--map-assembly", "Dep");

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        byte[] image = ReadEntries(result.Json.GetProperty("outputPath").GetString()!)[EntryPath];
        Assert.That(Inspect(image)!.References.Single(r => r.Name == "Dep").PublicKeyToken, Is.EqualTo(token));
        AssertConstantsUnchanged(image);
    }
}
