namespace JIT.NuGetStrongName.Tool.Tests;

/// <summary>
///     The net10.0 and net11.0 test processes of one <c>dotnet test</c> run share the temp directory; neither may
///     delete the other's work directories.
/// </summary>
[TestFixture]
public sealed class WorkRootCleanupTests
{
    [Test]
    public void Keeps_the_work_roots_of_running_processes_and_deletes_the_rest()
    {
        string parent = Path.Combine(Path.GetTempPath(), $"nsn work roots {Guid.NewGuid().ToString("N")[..8]}");
        string running = Path.Combine(parent, "100");
        string exited = Path.Combine(parent, "200");
        string legacy = Path.Combine(parent, "1a2b3c4d work dir");
        foreach (string directory in new[] { running, exited, legacy })
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "signing key.snk"), "key");
        }

        try
        {
            WorkRootCleanup.DeleteStaleWorkRoots(parent, processId => processId == 100);

            Assert.That(File.Exists(Path.Combine(running, "signing key.snk")), Is.True,
                "work root of a running test process");
            Assert.That(Directory.Exists(exited), Is.False, "work root of an exited test process");
            Assert.That(Directory.Exists(legacy), Is.False, "work directory left by the shared-root layout");
        }
        finally
        {
            if (Directory.Exists(parent))
            {
                Directory.Delete(parent, true);
            }
        }
    }
}
