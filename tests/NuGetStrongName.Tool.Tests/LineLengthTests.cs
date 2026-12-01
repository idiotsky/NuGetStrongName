namespace JIT.NuGetStrongName.Tool.Tests;

/// <summary>Enforces the 120-character line limit, which no Roslyn analyzer or build check covers.</summary>
[TestFixture]
public sealed class LineLengthTests
{
    private const int MaxLineLength = 120;

    [Test]
    public void Every_cs_line_under_src_and_tests_is_at_most_120_characters()
    {
        string repositoryRoot = FindRepositoryRoot();
        List<string> longLines = new();
        foreach (string topDirectory in new[] { "src", "tests" })
        {
            foreach (string path in SourceFiles(Path.Combine(repositoryRoot, topDirectory)))
            {
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].Length > MaxLineLength)
                    {
                        string relativePath = Path.GetRelativePath(repositoryRoot, path).Replace('\\', '/');
                        longLines.Add($"{relativePath}:{i + 1} ({lines[i].Length})");
                    }
                }
            }
        }

        Assert.That(longLines, Is.Empty, $"Lines over {MaxLineLength} characters:\n{string.Join("\n", longLines)}");
    }

    /// <summary>The nearest directory above the test output that holds NuGetStrongName.slnx.</summary>
    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NuGetStrongName.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("NuGetStrongName.slnx not found.");
    }

    /// <summary>Every .cs file below the directory, skipping bin and obj directories.</summary>
    private static IEnumerable<string> SourceFiles(string directory)
    {
        foreach (string path in Directory.EnumerateFiles(directory, "*.cs"))
        {
            yield return path;
        }

        foreach (string subdirectory in Directory.EnumerateDirectories(directory))
        {
            string name = Path.GetFileName(subdirectory);
            if (name is "bin" or "obj")
            {
                continue;
            }

            foreach (string path in SourceFiles(subdirectory))
            {
                yield return path;
            }
        }
    }
}
