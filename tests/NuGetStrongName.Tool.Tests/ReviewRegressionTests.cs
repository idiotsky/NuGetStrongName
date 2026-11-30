using System.IO.Compression;
using System.Text;
using JIT.NuGetStrongName.Acquisition;
using JIT.NuGetStrongName.Inspection;
using JIT.NuGetStrongName.Signing;
using JIT.NuGetStrongName.Tool.Tests.Fixtures;

namespace JIT.NuGetStrongName.Tool.Tests;

/// <summary>Regression tests for the independent review findings of Slice 1.</summary>
[TestFixture]
public sealed class ReviewRegressionTests : CliTestBase
{
    private async Task<CliResult> SignAsync(string input, byte[]? key = null)
    {
        return await RunAsync("sign-package", "--input", input, "--key-file", WriteKey(key ?? TestKeys.SigningKey),
            "--output", Path.Combine(Work, "out"), "--output-version", "1.0.0-signed");
    }

    /// <summary>Vendor.Lib signed with the vendor key in lib/net48 and unsigned in lib/netstandard2.0.</summary>
    private string MixedVendorPackage()
    {
        return new FixturePackage { Id = "Mixed.Vendor", Version = "1.0.0" }
            .Add("lib/net48", new FixtureAssembly { Name = "Vendor.Lib", Key = TestKeys.VendorKey })
            .Add("lib/netstandard2.0", new FixtureAssembly { Name = "Vendor.Lib" })
            .Write(Work);
    }

    /// <summary>Vendor.Core, signed with the vendor key, grants its internals to Vendor.Friend, which is unsigned.</summary>
    private string PreservedGrantorPackage()
    {
        return new FixturePackage { Id = "Ivt.Vendor", Version = "1.0.0" }
            .Add("lib/net48", new FixtureAssembly
                              {
                                  Name = "Vendor.Core", Key = TestKeys.VendorKey,
                                  InternalsVisibleTo = [$"Vendor.Friend, PublicKey={PublicKeyOf(TestKeys.VendorKey)}"]
                              })
            .Add("lib/net48", new FixtureAssembly { Name = "Vendor.Friend" })
            .Write(Work);
    }

    [Test]
    public async Task Mixed_mode_image_is_never_rewritten()
    {
        string input = new FixturePackage { Id = "Mixed.Mode", Version = "1.0.0" }
            .Add("lib/net48", new FixtureAssembly { Name = "Cpp.Cli", NotILOnly = true })
            .Write(Work);

        CliResult result = await SignAsync(input);

        Assert.That(result.ExitCode, Is.EqualTo(1), result.ToString());
        Assert.That(result.StdOut, Does.Contain("mixed-mode or ReadyToRun"));
        Assert.That(Directory.Exists(Path.Combine(Work, "out")), Is.False);
    }

    [TestCase("\r\n", true)]
    [TestCase("\r\n", false)]
    [TestCase("\n", true)]
    [TestCase("\n", false)]
    public async Task Edited_manifests_keep_their_line_endings_and_bom_on_every_platform(string newLine, bool bom)
    {
        string input = new FixturePackage
                       {
                           Id = "Line.Endings",
                           Version = "1.0.0",
                           NewLine = newLine,
                           WithUtf8Bom = bom,
                           Description = "first line\nsecond line",
                       }
            .Add("lib/net48", new FixtureAssembly { Name = "Line.Endings" })
            .Write(Work);

        CliResult result = await SignAsync(input);

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        Dictionary<string, byte[]> entries = ReadEntries(result.Json.GetProperty("outputPath").GetString()!);
        foreach (string name in new[] { "Line.Endings.nuspec", "package/services/metadata/core-properties/abc.psmdcp" })
        {
            byte[] bytes = entries[name];
            Assert.That(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble), Is.EqualTo(bom), $"{name} changed its BOM");
            string text = new UTF8Encoding(false).GetString(bytes);
            Assert.That(text, Does.Contain("1.0.0-signed"), name);
            Assert.That(text.ReplaceLineEndings(newLine), Is.EqualTo(text), $"{name} changed its line endings");
            Assert.That(text, Does.Contain(newLine), name);
        }

        Assert.That(new UTF8Encoding(false).GetString(entries["Line.Endings.nuspec"]),
            Does.Contain($"<description>first line{newLine}second line</description>"), "multi-line text content");
    }

    [Test]
    public async Task Corrupt_managed_assembly_fails_instead_of_passing_as_native()
    {
        byte[] image = new FixtureAssembly { Name = "Corrupt" }.Build();
        int bsjb = image.AsSpan().IndexOf("BSJB"u8);
        image[bsjb] = (byte)'X';
        string input = new FixturePackage { Id = "Corrupt", Version = "1.0.0" }.Add("lib/net48/Corrupt.dll", image)
            .Write(Work);

        CliResult verify = await RunAsync("verify-package", "--input", input);
        CliResult sign = await SignAsync(input);

        Assert.That(verify.ExitCode, Is.EqualTo(1), verify.ToString());
        Assert.That(sign.ExitCode, Is.EqualTo(1), sign.ToString());
        Assert.That(sign.StdOut, Does.Contain("corrupt managed assembly"));
    }

    [Test]
    public void Truncated_signed_image_is_invalid_rather_than_a_crash()
    {
        byte[] image = new FixtureAssembly { Name = "Truncated", Key = TestKeys.SigningKey }.Build();
        byte[] truncated = image.AsSpan(0, image.Length - 16).ToArray();

        AssemblyInfo? info = AssemblyInspector.Inspect(new MemoryStream(truncated));

        Assert.That(info!.Signature, Is.EqualTo(SignatureState.Invalid));
    }

    [TestCase("lib/net48/../evil.dll")]
    [TestCase("lib/./net48/a.dll")]
    [TestCase("lib//net48/a.dll")]
    [TestCase("lib/net48/a.dll:stream")]
    public async Task Unsafe_entry_names_are_rejected(string entry)
    {
        string input = new FixturePackage { Id = "Unsafe", Version = "1.0.0" }
            .Add(entry, new FixtureAssembly { Name = "A" }.Build())
            .Write(Work);

        CliResult result = await SignAsync(input);

        Assert.That(result.ExitCode, Is.EqualTo(1), result.ToString());
        Assert.That(result.StdOut, Does.Contain("unsafe or invalid path"));
    }

    [Test]
    public async Task Entries_differing_only_in_case_are_rejected_on_every_platform()
    {
        string input = new FixturePackage { Id = "Cased", Version = "1.0.0" }
            .Add("lib/net48/A.dll", new FixtureAssembly { Name = "A" }.Build())
            .Add("lib/NET48/A.dll", new FixtureAssembly { Name = "A" }.Build())
            .Write(Work);

        CliResult result = await SignAsync(input);

        Assert.That(result.ExitCode, Is.EqualTo(1), result.ToString());
        Assert.That(result.StdOut, Does.Contain("differ only in case"));
    }

    [Test]
    public async Task Malformed_manifest_layout_reports_json_and_exit_1()
    {
        string input = new FixturePackage { Id = "TwoSpecs", Version = "1.0.0" }
            .Add("Extra.nuspec", "<package/>"u8.ToArray())
            .Add("lib/net48", new FixtureAssembly { Name = "A" })
            .Write(Work);

        CliResult result = await SignAsync(input);

        Assert.That(result.ExitCode, Is.EqualTo(1), result.ToString());
        Assert.That(result.Status, Is.EqualTo("failed"));
        Assert.That(result.StdOut, Does.Contain("exactly one root .nuspec"));
    }

    [Test]
    public async Task Nuspec_with_a_dtd_is_rejected()
    {
        string input = new FixturePackage { Id = "Dtd", Version = "1.0.0" }
            .Add("lib/net48", new FixtureAssembly { Name = "A" }).Write(Work);
        string path = Path.Combine(Work, "dtd.nupkg");
        await using (ZipArchive source = await ZipFile.OpenReadAsync(input))
        await using (ZipArchive target = await ZipFile.OpenAsync(path, ZipArchiveMode.Create))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                await using Stream from = await entry.OpenAsync();
                await using Stream to = await target.CreateEntry(entry.FullName).OpenAsync();
                if (entry.FullName == "Dtd.nuspec")
                {
                    to.Write("<?xml version=\"1.0\"?><!DOCTYPE package [<!ENTITY a \"aaaa\">]><package><metadata>"u8 +
                             "<id>Dtd</id><version>1.0.0</version></metadata></package>"u8);
                }
                else
                {
                    await from.CopyToAsync(to);
                }
            }
        }

        CliResult result = await SignAsync(path);

        Assert.That(result.ExitCode, Is.EqualTo(1), result.ToString());
        Assert.That(result.Status, Is.EqualTo("failed"));
    }

    [Test]
    public async Task Malformed_nuget_config_reports_json_and_exit_1()
    {
        string config = Path.Combine(Work, "nuget.config");
        await File.WriteAllTextAsync(config, "<configuration><packageSources><add key=");

        CliResult result = await RunAsync("verify-package", "--package-id", "A", "--version", "1.0.0", "--configfile",
            config);

        Assert.That(result.ExitCode, Is.EqualTo(1), result.ToString());
        Assert.That(result.StdOut, Does.Contain("Invalid NuGet configuration"));
    }

    [Test]
    public async Task Vendor_assembly_referencing_an_external_unsigned_assembly_is_consistent_in_sign_and_verify()
    {
        string input = new FixturePackage { Id = "Vendor.External", Version = "1.0.0" }
            .Add("lib/net48", new FixtureAssembly
                              {
                                  Name = "Vendor.External",
                                  References = ["Somebody.Else"],
                                  Key = TestKeys.VendorKey
                              })
            .Write(Work);

        CliResult sign = await RunAsync("sign-package", "--input", input);
        CliResult verify = await RunAsync("verify-package", "--input", input);

        Assert.That(sign.Status, Is.EqualTo("already-strong-named"), sign.ToString());
        Assert.That(verify.ExitCode, Is.EqualTo(0), verify.ToString());
        Assert.That(sign.StdOut, Does.Contain("Somebody.Else"));
        Assert.That(verify.StdOut, Does.Contain("Somebody.Else"));
    }

    [Test]
    public async Task Removed_package_signature_is_reported()
    {
        string input = new FixturePackage { Id = "Sig", Version = "1.0.0", WithPackageSignature = true }
            .Add("lib/net48", new FixtureAssembly { Name = "A" })
            .Write(Work);

        CliResult result = await SignAsync(input);

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        Assert.That(result.Json.GetProperty("warnings").EnumerateArray().Select(w => w.GetString()),
            Has.Some.Contains(".signature.p7s"));
    }

    [Test]
    public async Task Vendor_token_in_one_framework_and_unsigned_in_another_fails_before_rewriting()
    {
        CliResult result = await SignAsync(MixedVendorPackage());

        Assert.That(result.ExitCode, Is.EqualTo(1), result.ToString());
        Assert.That(result.StdOut, Does.Contain("The package cannot be strong-named as requested."));
        Assert.That(result.StdOut, Does.Not.Contain("Verification of the signed package failed"));
        Assert.That(result.StdOut, Does.Contain(
            $"keep a different token: lib/net48/Vendor.Lib.dll ({TokenOf(TestKeys.VendorKey)}); sign with that key"));
        Assert.That(result.Assembly("lib/netstandard2.0", "Vendor.Lib.dll").GetProperty("outcome").GetString(),
            Is.EqualTo("failed"));
        Assert.That(result.StdErr, Does.Not.Contain("sign: "), "nothing may be rewritten");
        Assert.That(Directory.Exists(Path.Combine(Work, "out")), Is.False);
    }

    [Test]
    public async Task Vendor_token_in_one_framework_signs_with_the_vendor_key()
    {
        CliResult result = await SignAsync(MixedVendorPackage(), TestKeys.VendorKey);

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        foreach (string group in new[] { "lib/net48", "lib/netstandard2.0" })
        {
            Assert.That(result.Assembly(group, "Vendor.Lib.dll").GetProperty("publicKeyToken").GetString(),
                Is.EqualTo(TokenOf(TestKeys.VendorKey)), group);
        }
    }

    [Test]
    public async Task Friend_of_a_preserved_assembly_fails_when_signed_with_another_key()
    {
        CliResult result = await SignAsync(PreservedGrantorPackage());

        Assert.That(result.ExitCode, Is.EqualTo(1), result.ToString());
        Assert.That(result.StdOut, Does.Contain("The package cannot be strong-named as requested."));
        Assert.That(result.StdOut, Does.Contain(
            $"lib/net48/Vendor.Core.dll only grants its internals to 'Vendor.Friend' with public key token " +
            $"{TokenOf(TestKeys.VendorKey)}; sign with that key"));
        Assert.That(result.Assembly("lib/net48", "Vendor.Friend.dll").GetProperty("outcome").GetString(),
            Is.EqualTo("failed"));
        Assert.That(result.StdErr, Does.Not.Contain("sign: "), "nothing may be rewritten");
        Assert.That(Directory.Exists(Path.Combine(Work, "out")), Is.False);
    }

    [Test]
    public async Task Friend_of_a_preserved_assembly_signs_with_the_granted_key()
    {
        CliResult result = await SignAsync(PreservedGrantorPackage(), TestKeys.VendorKey);

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        Assert.That(result.Assembly("lib/net48", "Vendor.Friend.dll").GetProperty("publicKeyToken").GetString(),
            Is.EqualTo(TokenOf(TestKeys.VendorKey)));
    }

    [Test]
    public async Task Internals_visible_to_names_each_in_package_friend_by_its_final_key()
    {
        string vendorKey = PublicKeyOf(TestKeys.VendorKey);
        string input = new FixturePackage { Id = "Ivt.Friends", Version = "1.0.0" }
            .Add("lib/net48", new FixtureAssembly
                              {
                                  Name = "App",
                                  InternalsVisibleTo =
                                      ["Kept.Helper", $"Signed.Helper, PublicKey={vendorKey}", "App.Tests"]
                              })
            .Add("lib/net48", new FixtureAssembly { Name = "Kept.Helper", Key = TestKeys.VendorKey })
            .Add("lib/net48", new FixtureAssembly { Name = "Signed.Helper" })
            .Write(Work);

        CliResult result = await SignAsync(input);

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        byte[] app = ReadEntries(result.Json.GetProperty("outputPath").GetString()!)["lib/net48/App.dll"];
        Assert.That(Inspect(app)!.InternalsVisibleTo, Is.EquivalentTo([
            new FriendAssembly("Kept.Helper", vendorKey),
            new FriendAssembly("Signed.Helper", PublicKeyOf(TestKeys.SigningKey)),
            new FriendAssembly("App.Tests", null)
        ]), "a preserved friend keeps its own key, a signed friend gets ours, an outside friend is untouched");
    }

    [TestCase("Friend", "Friend", null)]
    [TestCase(" Friend , PublicKey=00AB ", "Friend", "00ab")]
    [TestCase("Friend, PublicKeyToken=0011223344556677", null, null)]
    [TestCase("Friend, PublicKey=zz", null, null)]
    [TestCase("Friend, Version=1.0.0.0, PublicKey=00ab", null, null)]
    [TestCase("", null, null)]
    public void Internals_visible_to_values_parse_only_name_and_public_key(string value, string? name, string? key)
    {
        Assert.That(FriendAssembly.Parse(value), Is.EqualTo(name is null ? null : new FriendAssembly(name, key)));
    }

    [Test]
    public async Task Authenticode_removal_is_reported_for_each_rewritten_assembly()
    {
        byte[] withAuthenticode = new FixtureAssembly { Name = "Signed.Code", Authenticode = true }.Build();
        Assert.That(Inspect(withAuthenticode)!.HasAuthenticode, Is.True, "fixture must carry a certificate table");
        string input = new FixturePackage { Id = "Auth", Version = "1.0.0" }
            .Add("lib/net48/Signed.Code.dll", withAuthenticode)
            .Add("lib/net48", new FixtureAssembly { Name = "Plain.Code" })
            .Write(Work);

        CliResult result = await SignAsync(input);

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        string?[] warnings = result.Json.GetProperty("warnings").EnumerateArray().Select(w => w.GetString()).ToArray();
        Assert.That(warnings.Where(w => w!.Contains("Authenticode")),
            Is.EqualTo(["lib/net48/Signed.Code.dll: Authenticode signature removed by rewriting"]));
        AssemblyInfo signed = Inspect(ReadEntries(result.Json.GetProperty("outputPath").GetString()!)
            ["lib/net48/Signed.Code.dll"])!;
        Assert.That(signed.HasAuthenticode, Is.False, "rewriting drops the certificate table");
        Assert.That(signed.Signature, Is.EqualTo(SignatureState.Valid));
    }

    [Test]
    public async Task Preserved_authenticode_assembly_is_untouched_and_not_reported()
    {
        // Strong-name hashing excludes the certificate table, so a vendor build can carry both signatures.
        byte[] vendor = new FixtureAssembly { Name = "Vendor.Signed", Key = TestKeys.VendorKey, Authenticode = true }
            .Build();
        AssemblyInfo vendorInfo = Inspect(vendor)!;
        Assert.That(vendorInfo.HasAuthenticode, Is.True, "fixture must carry a certificate table");
        Assert.That(vendorInfo.Signature, Is.EqualTo(SignatureState.Valid), "fixture must stay strong-name valid");
        string input = new FixturePackage { Id = "Auth.Kept", Version = "1.0.0" }
            .Add("lib/net48/Vendor.Signed.dll", vendor)
            .Add("lib/net48", new FixtureAssembly { Name = "Plain.Code" })
            .Write(Work);

        CliResult result = await SignAsync(input);

        Assert.That(result.ExitCode, Is.EqualTo(0), result.ToString());
        Assert.That(result.Json.GetProperty("warnings").EnumerateArray().Select(w => w.GetString()),
            Has.None.Contains("Authenticode"));
        Assert.That(ReadEntries(result.Json.GetProperty("outputPath").GetString()!)["lib/net48/Vendor.Signed.dll"],
            Is.EqualTo(vendor), "a preserved assembly keeps its bytes, Authenticode included");
    }

    [Test]
    public async Task Enhanced_strong_named_vendor_assembly_is_preserved_and_verified()
    {
        byte[] vendor = new FixtureAssembly
                        {
                            Name = "Vendor.Enhanced",
                            Key = TestKeys.VendorKey,
                            SignatureKey = TestKeys.EnhancedSignatureKey
                        }.Build();
        string input = new FixturePackage { Id = "Enhanced.Kept", Version = "1.0.0" }
            .Add("lib/net48/Vendor.Enhanced.dll", vendor)
            .Add("lib/net48", new FixtureAssembly { Name = "App", References = ["Vendor.Enhanced"] })
            .Write(Work);

        CliResult sign = await SignAsync(input);
        Assert.That(sign.ExitCode, Is.EqualTo(0), sign.ToString());
        string output = sign.Json.GetProperty("outputPath").GetString()!;
        Assert.That(ReadEntries(output)["lib/net48/Vendor.Enhanced.dll"], Is.EqualTo(vendor),
            "a valid enhanced strong name is preserved, not re-signed");
        Assert.That(sign.StdOut, Does.Contain($"Vendor.Enhanced, Version=1.2.3.4 -> {TokenOf(TestKeys.VendorKey)}"),
            "references follow the identity key's token");

        CliResult verify = await RunAsync("verify-package", "--input", output);
        Assert.That(verify.ExitCode, Is.EqualTo(0), verify.ToString());
    }

    [TestCase("https://user:secret@feed.example/v3/index.json?code=token", "https://feed.example/v3/index.json")]
    [TestCase("https://api.nuget.org/v3/index.json", "https://api.nuget.org/v3/index.json")]
    public void Source_urls_are_redacted_before_logging(string source, string expected)
    {
        Assert.That(PackageDownloader.Redact(source), Is.EqualTo(expected));
    }
}
