extern alias ClashSharpUi;

using System.Text;
using DurableAtomicFile = ClashSharpUi::ClashSharp.Service.DurableAtomicFile;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Verifies the durable writer produces exactly the bytes of the writer it replaced.</summary>
/// <remarks>
/// Profile sources and history are staged with it before a rename publishes them, so the only intended difference
/// from File.WriteAllText is that the bytes are on the disk before the call returns.
/// </remarks>
public sealed class DurableAtomicFileTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WriteAllTextDurably_WritesTheBytesOfWriteAllText_AndReplacesLongerContent(bool emitPreamble)
    {
        string directory = Path.Combine(Path.GetTempPath(), "clashsharp-durable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Encoding encoding = new UTF8Encoding(emitPreamble);
            const string Text = "proxies: []\n# 节点 ✓ تست\n";
            string expected = Path.Combine(directory, "expected.yaml");
            string actual = Path.Combine(directory, "actual.yaml");
            File.WriteAllText(expected, Text, encoding);
            File.WriteAllText(actual, new string('x', 4096));

            DurableAtomicFile.WriteAllTextDurably(actual, Text, encoding);

            Assert.Equal(File.ReadAllBytes(expected), File.ReadAllBytes(actual));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
