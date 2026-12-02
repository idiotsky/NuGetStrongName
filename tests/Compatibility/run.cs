#:property PublishAot=false
// Compiled-assembly compatibility matrix for nuget-strongname (DotNet-Compatibility-Plan slice 2).
//   dotnet run tests/Compatibility/run.cs -- [--tool-tfm <tfm>]... [--work <dir>]
// Packs the unsigned compiler-built Compat.Fixture package, signs and verifies it with each tool TFM, checks every
// target group, then builds strong-named consumers with CS8002 as an error and runs them. Framework consumers run on
// Windows only; elsewhere they are compiled but not run. Exit code 0 only when every check passes.
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

string compatDir = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
string repoDir = Path.GetFullPath(Path.Combine(compatDir, "..", ".."));
List<string> toolTfms = [];
string workDir = Path.Combine(repoDir, "artifacts", "compat");
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--tool-tfm": toolTfms.Add(args[++i]); break;
        case "--work": workDir = Path.GetFullPath(args[++i]); break;
        default: Console.Error.WriteLine($"unknown argument '{args[i]}'"); return 2;
    }
}

if (toolTfms.Count == 0)
{
    toolTfms.AddRange(["net10.0", "net11.0"]);
}

bool isWindows = OperatingSystem.IsWindows();
string[] fixtureTfms = ["net462", "net472", "net48", "netstandard2.0", "netstandard2.1", "net8.0", "net10.0",
    "net11.0"];
string[] assemblyNames = ["Compat.Api", "Compat.Core"];
(string Consumer, string Fixture, string Framework)[] consumers =
[
    ("net462", "net462", ".NETFramework,Version=v4.6.2"),
    ("net472", "net472", ".NETFramework,Version=v4.7.2"),
    ("net48", "net48", ".NETFramework,Version=v4.8"),
    ("net48", "netstandard2.0", ".NETStandard,Version=v2.0"),
    ("net8.0", "net8.0", ".NETCoreApp,Version=v8.0"),
    ("net10.0", "netstandard2.0", ".NETStandard,Version=v2.0"),
    ("net10.0", "netstandard2.1", ".NETStandard,Version=v2.1"),
    ("net10.0", "net10.0", ".NETCoreApp,Version=v10.0"),
    ("net11.0", "net11.0", ".NETCoreApp,Version=v11.0"),
];

if (Directory.Exists(workDir))
{
    Directory.Delete(workDir, true);
}

string logDir = Path.Combine(workDir, "logs");
Directory.CreateDirectory(logDir);
List<string> failures = [];
int logIndex = 0;

Console.WriteLine($"os={RuntimeInformation.OSDescription} arch={RuntimeInformation.OSArchitecture} work={workDir}");
Run("dotnet", ["--list-sdks"], repoDir, "list-sdks", echo: true);
Run("dotnet", ["--list-runtimes"], repoDir, "list-runtimes", echo: true);

string signingKeyPath = Path.Combine(workDir, "keys", "package signing.snk");
string consumerKeyPath = Path.Combine(workDir, "keys", "consumer.snk");
Directory.CreateDirectory(Path.GetDirectoryName(signingKeyPath)!);
File.WriteAllBytes(signingKeyPath, CreateSnk());
File.WriteAllBytes(consumerKeyPath, CreateSnk());
string token = TokenOf(File.ReadAllBytes(signingKeyPath));
Console.WriteLine($"package signing token={token}");

string inputDir = Path.Combine(workDir, "input");
Require(Run("dotnet", ["pack", Path.Combine(compatDir, "Fixture", "Compat.Api", "Compat.Api.csproj"), "-c", "Release",
    "-o", inputDir, "--artifacts-path", Path.Combine(workDir, "build", "fixture")], repoDir, "pack-fixture").Exit == 0,
    "pack fixture");
string inputPackage = Path.Combine(inputDir, "Compat.Fixture.1.2.3.nupkg");
string inputExtracted = Path.Combine(workDir, "input-extracted");
ZipFile.ExtractToDirectory(inputPackage, inputExtracted);

Require(Run("dotnet", ["build", Path.Combine(repoDir, "src", "NuGetStrongName.Tool", "NuGetStrongName.Tool.csproj"),
    "-c", "Release"], repoDir, "build-tool").Exit == 0, "build tool");

string? snPath = isWindows ? FindSn() : null;
if (isWindows)
{
    Require(snPath is not null, "sn.exe found (Windows SDK NETFX tools)");
    Console.WriteLine($"sn.exe={snPath}");
}

// Negative control: the consumer against the unsigned input must fail with CS8002, or the compile check proves
// nothing. The compiler reports CS8002 only for .NET Framework consumers; modern consumers are covered by their
// runtime token checks.
string controlOutput = Path.Combine(workDir, "control");
(int controlExit, string controlLog) = Run("dotnet",
    ConsumerBuildArgs("net48", Path.Combine(inputExtracted, "lib", "net48"), controlOutput), repoDir,
    "control-unsigned-consumer");
Require(controlExit != 0 && controlLog.Contains("CS8002"), "unsigned net48 control consumer fails with CS8002");

foreach (string toolTfm in toolTfms)
{
    string toolDll = Path.Combine(repoDir, "src", "NuGetStrongName.Tool", "bin", "Release", toolTfm,
        "NuGetStrongName.Tool.dll");
    string toolWork = Path.Combine(workDir, toolTfm);
    string signedDir = Path.Combine(toolWork, "signed");
    Console.WriteLine();
    Console.WriteLine($"=== tool {toolTfm} ===");
    Run("dotnet", [toolDll, "--version"], repoDir, $"{toolTfm}-version", echo: true);

    (int signExit, string signLog) = Run("dotnet", [toolDll, "sign-package", "--input", inputPackage,
        "--key-file", signingKeyPath, "--output", signedDir, "--output-version", "1.2.3-signed"], repoDir,
        $"{toolTfm}-sign");
    Require(signExit == 0 && StatusOf(signLog) == "signed", $"{toolTfm}: sign-package status signed");
    string signedPackage = Path.Combine(signedDir, "Compat.Fixture.1.2.3-signed.nupkg");
    if (!File.Exists(signedPackage))
    {
        continue;
    }

    (int verifyExit, string verifyLog) = Run("dotnet", [toolDll, "verify-package", "--input", signedPackage,
        "--public-key-token", token], repoDir, $"{toolTfm}-verify");
    Require(verifyExit == 0 && StatusOf(verifyLog) == "verified", $"{toolTfm}: verify-package status verified");

    string signedExtracted = Path.Combine(toolWork, "signed-extracted");
    ZipFile.ExtractToDirectory(signedPackage, signedExtracted);
    CheckPackageContents(toolTfm, inputPackage, signedPackage);
    foreach (string tfm in fixtureTfms)
    {
        CheckTargetGroup(toolTfm, tfm, Path.Combine(inputExtracted, "lib", tfm),
            Path.Combine(signedExtracted, "lib", tfm));
    }

    foreach ((string consumerTfm, string fixtureTfm, string framework) in consumers)
    {
        string label = $"{toolTfm}: consumer {consumerTfm} on lib/{fixtureTfm}";
        string outputDir = Path.Combine(toolWork, "consumers", $"{consumerTfm}-{fixtureTfm}");
        int buildExit = Run("dotnet",
            ConsumerBuildArgs(consumerTfm, Path.Combine(signedExtracted, "lib", fixtureTfm), outputDir), repoDir,
            $"{toolTfm}-build-{consumerTfm}-{fixtureTfm}").Exit;
        if (!Require(buildExit == 0, $"{label} builds with CS8002 as error"))
        {
            continue;
        }

        bool isFramework = consumerTfm.StartsWith("net4", StringComparison.Ordinal);
        if (isFramework && !isWindows)
        {
            Console.WriteLine($"SKIP {label} run: .NET Framework consumers run on Windows only");
            continue;
        }

        (string file, string[] runArgs) = isFramework
            ? (Path.Combine(outputDir, "Consumer.exe"), new[] { token, framework })
            : ("dotnet", new[] { Path.Combine(outputDir, "Consumer.dll"), token, framework });
        (int runExit, string runLog) = Run(file, runArgs, outputDir, $"{toolTfm}-run-{consumerTfm}-{fixtureTfm}",
            echo: true);
        Require(runExit == 0 && runLog.Contains("CONSUMER OK"), $"{label} runs");
    }
}

Console.WriteLine();
if (failures.Count > 0)
{
    Console.WriteLine($"COMPAT FAILED ({failures.Count}): logs in {logDir}");
    failures.ForEach(f => Console.WriteLine($"  - {f}"));
    return 1;
}

string consumerNote = isWindows ? "Framework consumers run" : "Framework consumers compiled only";
Console.WriteLine($"COMPAT OK ({string.Join(", ", toolTfms)}; {consumerNote})");
return 0;

string[] ConsumerBuildArgs(string consumerTfm, string fixtureLibDir, string outputDir) =>
[
    "build", Path.Combine(compatDir, "Consumer", "Consumer.csproj"), "-c", "Release", $"-p:ConsumerTfm={consumerTfm}",
    $"-p:FixtureLibDir={fixtureLibDir}{Path.DirectorySeparatorChar}", $"-p:ConsumerKeyFile={consumerKeyPath}",
    "-o", outputDir, "--artifacts-path", Path.Combine($"{outputDir}-build"),
];

void CheckPackageContents(string toolTfm, string inputPath, string outputPath)
{
    using ZipArchive input = ZipFile.OpenRead(inputPath);
    using ZipArchive output = ZipFile.OpenRead(outputPath);
    Dictionary<string, ZipArchiveEntry> outputEntries = output.Entries.ToDictionary(e => e.FullName,
        StringComparer.Ordinal);
    foreach (ZipArchiveEntry entry in input.Entries)
    {
        if (!outputEntries.TryGetValue(entry.FullName, out ZipArchiveEntry? copy))
        {
            Require(false, $"{toolTfm}: signed package keeps {entry.FullName}");
            continue;
        }

        // Assemblies are rewritten; the nuspec and OPC metadata carry the new version. Everything else must be
        // unchanged.
        string extension = Path.GetExtension(entry.FullName);
        if (extension is not (".dll" or ".nuspec" or ".psmdcp"))
        {
            Require(HashOf(entry).SequenceEqual(HashOf(copy)), $"{toolTfm}: {entry.FullName} is byte-identical");
        }
    }

    Require(output.Entries.Count == input.Entries.Count,
        $"{toolTfm}: signed package has the same {input.Entries.Count} entries");
}

void CheckTargetGroup(string toolTfm, string tfm, string inputLib, string outputLib)
{
    foreach (string name in assemblyNames)
    {
        string label = $"{toolTfm}: lib/{tfm}/{name}.dll";
        string inputFile = Path.Combine(inputLib, $"{name}.dll");
        string outputFile = Path.Combine(outputLib, $"{name}.dll");
        (Version inputVersion, string inputToken, _, _) = ReadIdentity(inputFile);
        (Version outputVersion, string outputToken, bool signedFlag, Dictionary<string, (Version, string)> references) =
            ReadIdentity(outputFile);
        Require(inputToken.Length == 0, $"{label} input is unsigned");
        Require(outputToken == token && signedFlag, $"{label} has token {token} and the strong-name-signed flag");
        Require(outputVersion == inputVersion, $"{label} keeps version {inputVersion}");
        if (name == "Compat.Api")
        {
            bool repaired = references.TryGetValue("Compat.Core", out (Version Version, string Token) core)
                && core.Token == token && core.Version == inputVersion;
            Require(repaired, $"{label} references Compat.Core {inputVersion} with token {token}");
        }

        if (snPath is not null)
        {
            Require(Run(snPath, ["-q", "-vf", outputFile], outputLib, $"{toolTfm}-sn-{tfm}-{name}").Exit == 0,
                $"{label} passes sn -vf");
        }
    }
}

(Version Version, string Token, bool SignedFlag, Dictionary<string, (Version, string)> References)
    ReadIdentity(string path)
{
    using PEReader pe = new(File.OpenRead(path));
    MetadataReader metadata = pe.GetMetadataReader();
    AssemblyDefinition definition = metadata.GetAssemblyDefinition();
    byte[] publicKey = metadata.GetBlobBytes(definition.PublicKey);
    Dictionary<string, (Version, string)> references = [with(StringComparer.Ordinal)];
    foreach (AssemblyReferenceHandle handle in metadata.AssemblyReferences)
    {
        AssemblyReference reference = metadata.GetAssemblyReference(handle);
        byte[] value = metadata.GetBlobBytes(reference.PublicKeyOrToken);
        string referenceToken = (reference.Flags & System.Reflection.AssemblyFlags.PublicKey) != 0
            ? TokenOfPublicKey(value)
            : Convert.ToHexStringLower(value);
        references[metadata.GetString(reference.Name)] = (reference.Version, referenceToken);
    }

    bool signedFlag = (pe.PEHeaders.CorHeader!.Flags & CorFlags.StrongNameSigned) != 0;
    return (definition.Version, publicKey.Length == 0 ? "" : TokenOfPublicKey(publicKey), signedFlag, references);
}

(int Exit, string Log) Run(string file, string[] arguments, string workingDirectory, string name, bool echo = false)
{
    ProcessStartInfo start =
        new(file)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
    foreach (string argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using Process process = Process.Start(start)!;
    Task<string> stderr = process.StandardError.ReadToEndAsync();
    string stdout = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    string log = $"{stdout}{stderr.Result}";
    string logPath = Path.Combine(logDir, $"{++logIndex:D3}-{name}.log");
    File.WriteAllText(logPath, $"> {file} {string.Join(" ", arguments)}{Environment.NewLine}" +
        $"exit {process.ExitCode}{Environment.NewLine}{log}");
    if (echo)
    {
        Console.Write(log);
    }

    return (process.ExitCode, log);
}

bool Require(bool condition, string check)
{
    Console.WriteLine($"{(condition ? "PASS" : "FAIL")} {check}");
    if (!condition)
    {
        failures.Add(check);
    }

    return condition;
}

static string? StatusOf(string log)
{
    int start = log.IndexOf('{');
    int end = log.LastIndexOf('}');
    if (start < 0 || end < start)
    {
        return null;
    }

    using JsonDocument report = JsonDocument.Parse(log[start..(end + 1)]);
    return report.RootElement.GetProperty("status").GetString();
}

static byte[] HashOf(ZipArchiveEntry entry)
{
    using Stream stream = entry.Open();
    return SHA256.HashData(stream);
}

static string? FindSn()
{
    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft SDKs",
        "Windows");
    if (!Directory.Exists(root))
    {
        return null;
    }

    // The newest "NETFX <version> Tools" folder wins, compared as a version, not as a string; within it, the x64 copy.
    return Directory.EnumerateFiles(root, "sn.exe", SearchOption.AllDirectories)
        .Select(path => (SnPath: path, ToolsMatch: Regex.Match(path, @"NETFX (\d+(?:\.\d+)+) Tools")))
        .Where(sn => sn.ToolsMatch.Success)
        .OrderBy(sn => Version.Parse(sn.ToolsMatch.Groups[1].Value))
        .ThenBy(sn => string.Equals(Path.GetFileName(Path.GetDirectoryName(sn.SnPath)), "x64",
                    StringComparison.OrdinalIgnoreCase))
        .Select(sn => sn.SnPath)
        .LastOrDefault();
}

// Token of a strong-name key pair: SHA-1 over the public key blob (PUBLICKEYBLOB header + RSAPUBKEY + modulus).
static string TokenOf(byte[] snk)
{
    int modulusLength = BinaryPrimitives.ReadInt32LittleEndian(snk.AsSpan(12)) / 8;
    byte[] publicKey = new byte[12 + 20 + modulusLength];
    BinaryPrimitives.WriteUInt32LittleEndian(publicKey, 0x00002400); // CALG_RSA_SIGN
    BinaryPrimitives.WriteUInt32LittleEndian(publicKey.AsSpan(4), 0x00008004); // CALG_SHA1
    BinaryPrimitives.WriteInt32LittleEndian(publicKey.AsSpan(8), 20 + modulusLength);
    publicKey[12] = 0x06; // PUBLICKEYBLOB
    publicKey[13] = 0x02;
    BinaryPrimitives.WriteUInt32LittleEndian(publicKey.AsSpan(16), 0x00002400);
    BinaryPrimitives.WriteUInt32LittleEndian(publicKey.AsSpan(20), 0x31415352); // RSA1
    snk.AsSpan(12, 8 + modulusLength).CopyTo(publicKey.AsSpan(24));
    return TokenOfPublicKey(publicKey);
}

static string TokenOfPublicKey(byte[] publicKey)
{
    byte[] hash = SHA1.HashData(publicKey);
    return Convert.ToHexStringLower([.. hash.AsSpan(hash.Length - 8).ToArray().Reverse()]);
}

// A throw-away 2048-bit CAPI PRIVATEKEYBLOB (.snk); kept only in the work directory.
static byte[] CreateSnk()
{
    using RSA rsa = RSA.Create(2048);
    RSAParameters p = rsa.ExportParameters(true);
    List<byte> blob =
    [
        0x07, 0x02, 0, 0,
        .. BitConverter.GetBytes(0x00002400), // CALG_RSA_SIGN
        .. BitConverter.GetBytes(0x32415352), // RSA2
        .. BitConverter.GetBytes(2048),
    ];
    byte[] exponent = new byte[4];
    p.Exponent!.CopyTo(exponent, 4 - p.Exponent.Length);
    blob.AddRange(exponent.Reverse());
    foreach (byte[] part in new[] { p.Modulus!, p.P!, p.Q!, p.DP!, p.DQ!, p.InverseQ!, p.D! })
    {
        blob.AddRange(part.Reverse());
    }

    return [.. blob];
}
