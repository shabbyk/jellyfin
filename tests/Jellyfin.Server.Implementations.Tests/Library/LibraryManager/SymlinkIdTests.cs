using System;
using System.IO;
using AutoFixture;
using AutoFixture.AutoMoq;
using Emby.Naming.Common;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Persistence;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Library.LibraryManager;

public class SymlinkIdTests
{
    private readonly Emby.Server.Implementations.Library.LibraryManager _libraryManager;

    public SymlinkIdTests()
    {
        var fixture = new Fixture().Customize(new AutoMoqCustomization());
        fixture.Register(() => new NamingOptions());
        var configMock = fixture.Freeze<Mock<IServerConfigurationManager>>();
        configMock.Setup(c => c.ApplicationPaths.ProgramDataPath).Returns("/data");
        var itemRepository = fixture.Freeze<Mock<IItemRepository>>();
        itemRepository.Setup(i => i.RetrieveItem(It.IsAny<Guid>())).Returns<BaseItem>(null);

        _libraryManager = fixture.Build<Emby.Server.Implementations.Library.LibraryManager>()
            .Do(s => s.AddParts([], [], [], [], []))
            .Create();
    }

    [Fact]
    public void GetNewItemId_SymlinkedDirectory_MatchesRealDirectoryId()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix-only test");

        using var temp = new TempRoot();
        var realDir = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "Back to the Future (1985)"));
        var collectionsDir = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "Collections"));
        var linkDir = Path.Combine(collectionsDir.FullName, "Back to the Future (1985)");
        Directory.CreateSymbolicLink(linkDir, realDir.FullName);

        var realId = _libraryManager.GetNewItemId(realDir.FullName, typeof(Movie));
        var linkId = _libraryManager.GetNewItemId(linkDir, typeof(Movie));

        Assert.Equal(realId, linkId);
    }

    [Fact]
    public void GetNewItemId_FileBehindSymlinkedDirectory_MatchesRealFilePathId()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix-only test");

        using var temp = new TempRoot();
        var realDir = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "Back to the Future (1985)"));
        var collectionsDir = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "Collections"));
        var linkDir = Path.Combine(collectionsDir.FullName, "Back to the Future (1985)");
        Directory.CreateSymbolicLink(linkDir, realDir.FullName);

        const string MovieFile = "Back to the Future (1985).mkv";
        var realFile = Path.Combine(realDir.FullName, MovieFile);
        var linkFile = Path.Combine(linkDir, MovieFile);
        File.WriteAllText(realFile, string.Empty);

        var realId = _libraryManager.GetNewItemId(realFile, typeof(Movie));
        var linkId = _libraryManager.GetNewItemId(linkFile, typeof(Movie));

        Assert.Equal(realId, linkId);
    }

    [Fact]
    public void GetNewItemId_DifferentPaths_ProduceDifferentIds()
    {
        using var temp = new TempRoot();
        var first = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "First (1985)"));
        var second = Directory.CreateDirectory(Path.Combine(temp.Root.FullName, "Second (1989)"));

        var firstId = _libraryManager.GetNewItemId(first.FullName, typeof(Movie));
        var secondId = _libraryManager.GetNewItemId(second.FullName, typeof(Movie));

        Assert.NotEqual(firstId, secondId);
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
