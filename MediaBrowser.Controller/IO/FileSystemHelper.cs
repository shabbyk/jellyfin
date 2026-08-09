using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging;

namespace MediaBrowser.Controller.IO;

/// <summary>
/// Helper methods for file system management.
/// </summary>
public static class FileSystemHelper
{
    /// <summary>
    /// Deletes the file.
    /// </summary>
    /// <param name="fileSystem">The fileSystem.</param>
    /// <param name="path">The path.</param>
    /// <param name="logger">The logger.</param>
    public static void DeleteFile(IFileSystem fileSystem, string path, ILogger logger)
    {
        try
        {
            fileSystem.DeleteFile(path);
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogError(ex, "Error deleting file {Path}", path);
        }
        catch (IOException ex)
        {
            logger.LogError(ex, "Error deleting file {Path}", path);
        }
    }

    /// <summary>
    /// Recursively delete empty folders.
    /// </summary>
    /// <param name="fileSystem">The fileSystem.</param>
    /// <param name="path">The path.</param>
    /// <param name="logger">The logger.</param>
    public static void DeleteEmptyFolders(IFileSystem fileSystem, string path, ILogger logger)
    {
        foreach (var directory in fileSystem.GetDirectoryPaths(path))
        {
            DeleteEmptyFolders(fileSystem, directory, logger);
            if (!fileSystem.GetFileSystemEntryPaths(directory).Any())
            {
                try
                {
                    Directory.Delete(directory, false);
                }
                catch (UnauthorizedAccessException ex)
                {
                    logger.LogError(ex, "Error deleting directory {Path}", directory);
                }
                catch (IOException ex)
                {
                    logger.LogError(ex, "Error deleting directory {Path}", directory);
                }
            }
        }
    }

    /// <summary>
    /// Resolves a single link hop for the specified path.
    /// </summary>
    /// <remarks>
    /// Returns <c>null</c> if the path is not a symbolic link or the filesystem does not support link resolution (e.g., exFAT).
    /// </remarks>
    /// <param name="path">The file path to resolve.</param>
    /// <returns>
    /// A <see cref="FileInfo"/> representing the next link target if the path is a link; otherwise, <c>null</c>.
    /// </returns>
    private static FileInfo? Resolve(string path)
    {
        try
        {
            return File.ResolveLinkTarget(path, returnFinalTarget: false) as FileInfo;
        }
        catch (IOException)
        {
            // Filesystem doesn't support links (e.g., exFAT).
            return null;
        }
    }

    /// <summary>
    /// Resolves the fully canonical path of an existing file or directory, following
    /// every symbolic link (including intermediate path components) to its final target.
    /// </summary>
    /// <param name="path">The path to resolve.</param>
    /// <returns>
    /// The fully resolved path, or <c>null</c> if the path does not exist, is empty, or the
    /// filesystem does not support link resolution (e.g., exFAT).
    /// </returns>
    public static string? GetResolvedPath(string? path)
    {
        if (string.IsNullOrEmpty(path) || OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            return ResolveComponents(Path.GetFullPath(path));
        }
        catch (Exception)
        {
            // Missing permissions, invalid path, or filesystem does not support links.
            return null;
        }
    }

    private static string? ResolveComponents(string path)
    {
        FileSystemInfo leaf = new FileInfo(path);
        if (!leaf.Exists)
        {
            leaf = new DirectoryInfo(path);
        }

        if (!leaf.Exists)
        {
            return null;
        }

        // Resolve the leaf component if it is itself a symlink. Note that this only
        // follows the link chain of the leaf, so any symlinks in the parent path are
        // handled by the recursive walk below.
        FileSystemInfo? resolvedLeaf = null;
        try
        {
            resolvedLeaf = leaf.ResolveLinkTarget(returnFinalTarget: true);
        }
        catch (IOException)
        {
            // Filesystem doesn't support links (e.g., exFAT).
        }

        var effectiveLeaf = resolvedLeaf?.FullName ?? leaf.FullName;

        var parent = Directory.GetParent(effectiveLeaf);
        if (parent is null)
        {
            // Root of the filesystem.
            return effectiveLeaf;
        }

        var resolvedParent = ResolveComponents(parent.FullName);
        if (resolvedParent is null)
        {
            return null;
        }

        return Path.Combine(resolvedParent, Path.GetFileName(effectiveLeaf));
    }

    /// <summary>
    /// Determines whether two paths point to the same physical file or directory after
    /// resolving all symbolic links in both paths.
    /// </summary>
    /// <param name="pathA">The first path.</param>
    /// <param name="pathB">The second path.</param>
    /// <returns>
    /// <c>true</c> if both paths resolve to the same physical location (or resolve to the
    /// same raw path when a path cannot be resolved); otherwise, <c>false</c>.
    /// </returns>
    public static bool ResolvesToSamePath(string? pathA, string? pathB)
    {
        if (string.IsNullOrEmpty(pathA) || string.IsNullOrEmpty(pathB))
        {
            return false;
        }

        var resolvedA = GetResolvedPath(pathA) ?? pathA;
        var resolvedB = GetResolvedPath(pathB) ?? pathB;

        return string.Equals(resolvedA, resolvedB, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>
    /// Gets the target of the specified file link.
    /// </summary>
    /// <remarks>
    /// This helper exists because of this upstream runtime issue; https://github.com/dotnet/runtime/issues/92128.
    /// </remarks>
    /// <param name="linkPath">The path of the file link.</param>
    /// <param name="returnFinalTarget">true to follow links to the final target; false to return the immediate next link.</param>
    /// <returns>
    /// A <see cref="FileInfo"/> if the <paramref name="linkPath"/> is a link, regardless of if the target exists; otherwise, <c>null</c>.
    /// </returns>
    public static FileInfo? ResolveLinkTarget(string linkPath, bool returnFinalTarget = false)
    {
        // Check if the file exists so the native resolve handler won't throw at us.
        if (!File.Exists(linkPath))
        {
            return null;
        }

        if (!returnFinalTarget)
        {
            return Resolve(linkPath);
        }

        var targetInfo = Resolve(linkPath);
        if (targetInfo is null || !targetInfo.Exists)
        {
            return targetInfo;
        }

        var currentPath = targetInfo.FullName;
        var visited = new HashSet<string>(StringComparer.Ordinal) { linkPath, currentPath };

        while (true)
        {
            var linkInfo = Resolve(currentPath);
            if (linkInfo is null)
            {
                break;
            }

            var targetPath = linkInfo.FullName;

            // If an infinite loop is detected, return the file info for the
            // first link in the loop we encountered.
            if (!visited.Add(targetPath))
            {
                return new FileInfo(targetPath);
            }

            targetInfo = linkInfo;
            currentPath = targetPath;

            // Exit if the target doesn't exist, so the native resolve handler won't throw at us.
            if (!targetInfo.Exists)
            {
                break;
            }
        }

        return targetInfo;
    }

    /// <summary>
    /// Gets the target of the specified file link.
    /// </summary>
    /// <remarks>
    /// This helper exists because of this upstream runtime issue; https://github.com/dotnet/runtime/issues/92128.
    /// </remarks>
    /// <param name="fileInfo">The file info of the file link.</param>
    /// <param name="returnFinalTarget">true to follow links to the final target; false to return the immediate next link.</param>
    /// <returns>
    /// A <see cref="FileInfo"/> if the <paramref name="fileInfo"/> is a link, regardless of if the target exists; otherwise, <c>null</c>.
    /// </returns>
    public static FileInfo? ResolveLinkTarget(FileInfo fileInfo, bool returnFinalTarget = false)
    {
        ArgumentNullException.ThrowIfNull(fileInfo);

        return ResolveLinkTarget(fileInfo.FullName, returnFinalTarget);
    }
}
