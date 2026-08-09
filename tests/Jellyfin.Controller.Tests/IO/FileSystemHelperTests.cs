using System;
using System.IO;
using MediaBrowser.Controller.IO;
using Xunit;

namespace Jellyfin.Controller.Tests.IO;

public class FileSystemHelperTests
{
    [Fact]
    public void ResolvesToSamePath_SymlinkToAncestor_DetectsCycle()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix-only test");

        using var temp = new TempRoot();
        var targetDir = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "Movies"));
        var collectionsDir = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "Collections"));
        var loopLink = Path.Combine(collectionsDir.FullName, "loop");
        Directory.CreateSymbolicLink(loopLink, collectionsDir.FullName);

        // The symlink points back at its own ancestor: this is the symlink-induced
        // cycle that would otherwise make the recursive scan run forever.
        Assert.True(FileSystemHelper.ResolvesToSamePath(collectionsDir.FullName, loopLink));
    }

    [Fact]
    public void ResolvesToSamePath_UnrelatedDirectories_ReturnsFalse()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix-only test");

        using var temp = new TempRoot();
        var first = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "First"));
        var second = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "Second"));

        Assert.False(FileSystemHelper.ResolvesToSamePath(first.FullName, second.FullName));
    }

    [Fact]
    public void ResolvesToSamePath_SymlinkToSibling_ReturnsTrue()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix-only test");

        using var temp = new TempRoot();
        var targetDir = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "Back to the Future (1985)"));
        var linkDir = Path.Combine(temp.Root.FullName, "Collections", "Back to the Future (1985)");
        Directory.CreateDirectory(Path.GetDirectoryName(linkDir)!);
        Directory.CreateSymbolicLink(linkDir, targetDir.FullName);

        Assert.True(FileSystemHelper.ResolvesToSamePath(targetDir.FullName, linkDir));
    }

    private sealed class TempRoot : IDisposable
    {
        public TempRoot()
        {
            Root = Directory.CreateTempSubdirectory();
        }

        public DirectoryInfo Root { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root.FullName, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
