using System.Collections.ObjectModel;
using System.Text;
using JIT.NuGetStrongName.Packaging;

namespace JIT.NuGetStrongName.Tool.Tests;

/// <summary>
///     Byte-level tests of <see cref="ManifestEditor" />: a manifest is rewritten with only its version changed (to a
///     value of the same length), and every other byte must survive, whatever the OS.
/// </summary>
[TestFixture]
public sealed class ManifestEditorTests : CliTestBase
{
    private const string Utf8Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";

    private static string Manifest(string declaration, string newLine, string version)
    {
        return $"{declaration}{newLine}<package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\">" +
               $"{newLine}  <metadata>{newLine}    <id>A</id>{newLine}    <version>{version}</version>{newLine}" +
               $"    <description>first{newLine}second ✓</description>{newLine}" +
               $"    <!-- comment{newLine}over two lines -->{newLine}" +
               $"    <tags><![CDATA[cdata{newLine}text]]></tags>{newLine}  </metadata>{newLine}</package>{newLine}";
    }

    private byte[] Rewrite(byte[] input)
    {
        string path = Path.Combine(Work, $"{Guid.NewGuid():N}.nuspec");
        File.WriteAllBytes(path, input);
        ManifestEditor.RewriteManifest(path, ReadOnlyDictionary<string, PackageDependencyMapping>.Empty, "A", "2.0.0");
        return File.ReadAllBytes(path);
    }

    private static byte[] Encode(Encoding encoding, string text, bool bom)
    {
        return bom ? [.. encoding.Preamble, .. encoding.GetBytes(text)] : encoding.GetBytes(text);
    }

    [TestCase("\r\n", true)]
    [TestCase("\r\n", false)]
    [TestCase("\n", true)]
    [TestCase("\n", false)]
    public void Utf8_manifest_keeps_every_byte_but_the_edit(string newLine, bool bom)
    {
        byte[] input = Encode(Encoding.UTF8, Manifest(Utf8Declaration, newLine, "1.0.0"), bom);

        byte[] output = Rewrite(input);

        Assert.That(output, Is.EqualTo(Encode(Encoding.UTF8, Manifest(Utf8Declaration, newLine, "2.0.0"), bom)));
    }

    [Test]
    public void Manifest_without_declaration_does_not_gain_one()
    {
        byte[] output = Rewrite(Encoding.UTF8.GetBytes(Manifest("", "\n", "1.0.0")));

        Assert.That(output, Is.EqualTo(Encoding.UTF8.GetBytes(Manifest("", "\n", "2.0.0"))));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Utf16_manifest_keeps_its_byte_order_and_bom(bool bigEndian)
    {
        var utf16 = new UnicodeEncoding(bigEndian, true);
        const string declaration = "<?xml version=\"1.0\" encoding=\"utf-16\"?>";

        byte[] output = Rewrite(Encode(utf16, Manifest(declaration, "\r\n", "1.0.0"), true));

        // The writer names big-endian UTF-16 "utf-16BE" in the declaration; the bytes keep their order and BOM.
        string written = bigEndian ? declaration.Replace("utf-16", "utf-16BE") : declaration;
        Assert.That(output, Is.EqualTo(Encode(utf16, Manifest(written, "\r\n", "2.0.0"), true)));
    }

    [Test]
    public void Utf16_manifest_without_declaration_stays_utf16()
    {
        byte[] output = Rewrite(Encode(Encoding.Unicode, Manifest("", "\n", "1.0.0"), true));

        Assert.That(output, Is.EqualTo(Encode(Encoding.Unicode, Manifest("", "\n", "2.0.0"), true)));
    }

    [Test]
    public void Utf8_bom_with_a_latin1_declaration_keeps_its_bytes()
    {
        const string latin1 = "<?xml version=\"1.0\" encoding=\"iso-8859-1\"?>";

        // A mislabeled file: the bytes are UTF-8 with a UTF-8 BOM, but the declaration says Latin-1. "✓" is the
        // three bytes E2 9C 93.
        byte[] input = Encode(Encoding.UTF8, Manifest(latin1, "\n", "1.0.0"), true);

        byte[] output = Rewrite(input);

        // The XML reader trusts the declaration, so it reads those three bytes as three Latin-1 characters, and
        // SaveXml writes them back as Latin-1 after copying the BOM. Latin-1 maps every byte to exactly one
        // character and back, so the bytes come out unchanged: the expected value is the input with only the
        // version edited, which is why it is built with UTF-8 too. Writing UTF-8 instead would turn E2 9C 93 into
        // C3 A2 C2 9C C2 93 and fail this test.
        Assert.That(output, Is.EqualTo(Encode(Encoding.UTF8, Manifest(latin1, "\n", "2.0.0"), true)));
    }

    [Test]
    public void Mixed_line_endings_are_written_as_crlf()
    {
        string mixed = Manifest(Utf8Declaration, "\n", "1.0.0").Replace("<id>", "\r\n<id>");

        string output = Encoding.UTF8.GetString(Rewrite(Encoding.UTF8.GetBytes(mixed)));

        Assert.That(output, Is.EqualTo(mixed.Replace("1.0.0", "2.0.0").ReplaceLineEndings("\r\n")));
    }
}
