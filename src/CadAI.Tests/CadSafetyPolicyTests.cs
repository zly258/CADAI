using CadAI.Mcp.AutoCAD.Core;
using Xunit;

namespace CadAI.Tests;

public sealed class CadSafetyPolicyTests
{
    [Theory]
    [InlineData("._FILLET")]
    [InlineData("_.CHAMFER")]
    [InlineData("HATCH")]
    [InlineData("MATCHPROP")]
    [InlineData("QSELECT")]
    [InlineData("OVERKILL")]
    public void SupportedInteractiveNativeCommandsAreAccepted(string command)
        => Assert.Null(CadSafetyPolicy.ValidateNativeCommand(command));

    [Theory]
    [InlineData("SCRIPT")]
    [InlineData("_.NETLOAD")]
    [InlineData("._QSAVE")]
    [InlineData("._FILLET _ALL")]
    [InlineData("._FILLET;_QSAVE")]
    [InlineData("._FILLET\n_QSAVE")]
    [InlineData("\r._FILLET")]
    [InlineData("(princ nil)")]
    [InlineData("C:SomeCustomCommand")]
    [InlineData("._-FILLET")]
    public void NativeFallbackRejectsUnboundedOrChainedCommands(string command)
        => Assert.NotNull(CadSafetyPolicy.ValidateNativeCommand(command));

    [Fact]
    public void WorkspaceScopeFailsClosedAndRejectsSiblingAndTraversal()
    {
        string root = Path.Combine(Path.GetTempPath(), "DwgAI-policy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Assert.True(CadSafetyPolicy.IsWithinRoots(Path.Combine(root, "sheet.pdf"), new[] { root }));
            Assert.False(CadSafetyPolicy.IsWithinRoots(Path.Combine(root + "-sibling", "sheet.pdf"), new[] { root }));
            Assert.False(CadSafetyPolicy.IsWithinRoots(Path.Combine(root, "..", "outside.pdf"), new[] { root }));
            Assert.False(CadSafetyPolicy.IsWithinRoots(Path.Combine(root, "sheet.pdf"), Array.Empty<string>()));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ExistingOutputNeedsExplicitOverwriteAndExtensionMustMatch()
    {
        string root = Path.Combine(Path.GetTempPath(), "DwgAI-output-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string target = Path.Combine(root, "drawing.pdf");
        try
        {
            Assert.Null(CadSafetyPolicy.ValidateOutputPath(ref target, ".pdf", false));
            File.WriteAllText(target, "original");
            Assert.NotNull(CadSafetyPolicy.ValidateOutputPath(ref target, ".pdf", false));
            Assert.Equal("original", File.ReadAllText(target));
            Assert.Null(CadSafetyPolicy.ValidateOutputPath(ref target, ".pdf", true));
            Assert.NotNull(CadSafetyPolicy.ValidateOutputPath(ref target, ".dxf", true));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void LinuxSymlinkEscapeIsRejected()
    {
        if (!OperatingSystem.IsLinux()) return;
        string root = Path.Combine(Path.GetTempPath(), "DwgAI-link-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string outside = Path.Combine(root, "..");
            string link = Path.Combine(root, "link");
            Directory.CreateSymbolicLink(link, outside);
            string target = Path.Combine(link, "sheet.pdf");
            Assert.False(CadSafetyPolicy.IsWithinRoots(target, new[] { root }));
            Assert.NotNull(CadSafetyPolicy.ValidateOutputPath(ref target, ".pdf", true));
        }
        finally { Directory.Delete(root, true); }
    }
}
