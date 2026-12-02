using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using JIT.NuGetStrongName.Cli;
using JIT.NuGetStrongName.Inspection;
using JIT.NuGetStrongName.Signing;

namespace JIT.NuGetStrongName.Tool.Tests;

public sealed record CliResult(int ExitCode, JsonElement Json, string StdOut, string StdErr)
{
    public string Status => Json.GetProperty("status").GetString()!;

    public IEnumerable<JsonElement> Assemblies => Json.GetProperty("assetGroups").EnumerateArray()
        .SelectMany(g => g.GetProperty("assemblies").EnumerateArray());

    public JsonElement Assembly(string group, string file)
    {
        return Json.GetProperty("assetGroups").EnumerateArray()
            .Single(g => g.GetProperty("path").GetString() == group)
            .GetProperty("assemblies").EnumerateArray()
            .Single(a => a.GetProperty("file").GetString() == file);
    }

    public override string ToString()
    {
        return $"exit {ExitCode}\n{StdOut}\n{StdErr}";
    }
}

/// <summary>
///     Runs once before any test in this namespace: removes work directories left over from earlier runs. Each test
///     process works under its own root, named by its process id, because <c>dotnet test</c> runs the net10.0 and
///     net11.0 test processes at the same time.
/// </summary>
[SetUpFixture]
public sealed class WorkRootCleanup
{
    private static readonly string m_workRootParent = Path.Combine(Path.GetTempPath(), "nuget strongname tests");

    public static readonly string WorkRoot = Path.Combine(m_workRootParent, $"{Environment.ProcessId}");

    [OneTimeSetUp]
    public void DeleteWorkRootsOfExitedProcesses()
    {
        DeleteStaleWorkRoots(m_workRootParent, IsProcessRunning);
    }

    /// <summary>
    ///     Deletes every directory under <paramref name="parent" /> except the work roots of running processes,
    ///     including work directories left by the earlier layout that shared one root.
    /// </summary>
    public static void DeleteStaleWorkRoots(string parent, Func<int, bool> isProcessRunning)
    {
        if (!Directory.Exists(parent))
        {
            return;
        }

        foreach (string directory in Directory.EnumerateDirectories(parent))
        {
            if (int.TryParse(Path.GetFileName(directory), out int processId) && isProcessRunning(processId))
            {
                continue;
            }

            try
            {
                Directory.Delete(directory, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A file may still be open; stale leftovers are harmless.
            }
        }
    }

    private static bool IsProcessRunning(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>Base fixture: a unique working directory whose path contains spaces.</summary>
public abstract class CliTestBase
{
    protected string Work { get; private set; } = "";

    [SetUp]
    public void CreateWorkDirectory()
    {
        Work = Path.Combine(WorkRootCleanup.WorkRoot, Guid.NewGuid().ToString("N")[..8] + " work dir");
        Directory.CreateDirectory(Work);
    }

    [TearDown]
    public void DeleteWorkDirectory()
    {
        try
        {
            Directory.Delete(Work, true);
        }
        catch (IOException)
        {
        }
    }

    protected static async Task<CliResult> RunAsync(params string[] args)
    {
        StringWriter stdout = new();
        StringWriter stderr = new();
        int exit = await CliApp.RunAsync(args, stdout, stderr);
        string text = stdout.ToString();
        JsonElement json = default;
        if (text.TrimStart().StartsWith('{'))
        {
            json = JsonDocument.Parse(text).RootElement.Clone();
        }

        return new CliResult(exit, json, text, stderr.ToString());
    }

    protected string WriteKey(byte[] key, string name = "signing key.snk")
    {
        string path = Path.Combine(Work, name);
        File.WriteAllBytes(path, key);
        return path;
    }

    protected static string TokenOf(byte[] key)
    {
        return StrongNameKey.FromBlob(key).PublicKeyTokenHex;
    }

    /// <summary>The key's full public key as lower-case hex, as written in InternalsVisibleTo.</summary>
    protected static string PublicKeyOf(byte[] key)
    {
        return Convert.ToHexStringLower(StrongNameKey.FromBlob(key).PublicKey);
    }

    protected static string Sha256(string path)
    {
        return Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    }

    protected static Dictionary<string, byte[]> ReadEntries(string nupkg)
    {
        using ZipArchive zip = ZipFile.OpenRead(nupkg);
        return zip.Entries.Where(e => !e.FullName.EndsWith('/')).ToDictionary(e => e.FullName, e =>
            {
                using Stream s = e.Open();
                using MemoryStream m = new();
                s.CopyTo(m);
                return m.ToArray();
            });
    }

    protected static AssemblyInfo? Inspect(byte[] image)
    {
        return AssemblyInspector.Inspect(new MemoryStream(image));
    }
}
