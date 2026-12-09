// -----------------------------------------------------------------------
//  <copyright file="ConfigurationPathGuard.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Abstractions.Diagnostics;

namespace SimuKit.Configuration.Internal;

internal static class ConfigurationPathGuard
{
    public static (string? Path, string? Root, Diagnostic? Diagnostic) ResolveWorkspace(string path, ConfigurationLoadOptions options)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return (null, null, Error("CFG_PATH_INVALID", "Workspace path is invalid.", path));
        }

        string root = options.WorkspaceRoot ?? Path.GetDirectoryName(fullPath)!;
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!IsWithin(fullPath, root))
        {
            return (null, root, Error("CFG_PATH_OUTSIDE_WORKSPACE", "Workspace file is outside the configured workspace root.", fullPath));
        }

        Diagnostic? guardError = EnsureNoReparsePoints(fullPath, root);
        return guardError is null ? (fullPath, root, null) : (null, root, guardError);
    }

    public static (string? Path, Diagnostic? Diagnostic) ResolveWorkspaceReference(
        string reference,
        string workspaceRoot,
        ConfigurationLoadOptions options,
        string sourceFile,
        string jsonPointer)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return (null, Error("CFG_PATH_INVALID", "File reference must be non-empty.", sourceFile, jsonPointer));
        }

        if (!Path.IsPathRooted(reference) && ContainsParentTraversal(reference))
        {
            return (null, Error("CFG_PATH_TRAVERSAL", "File references cannot contain parent-directory traversal.", sourceFile, jsonPointer));
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(Path.IsPathRooted(reference) ? reference : Path.Combine(workspaceRoot, reference));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return (null, Error("CFG_PATH_INVALID", "File reference path is invalid.", sourceFile, jsonPointer));
        }

        string? boundary = IsWithin(fullPath, workspaceRoot)
            ? workspaceRoot
            : options.TrustedFileRoots
                .Where(root => IsWithin(fullPath, root))
                .OrderByDescending(root => root.Length)
                .FirstOrDefault();
        if (boundary is null)
        {
            return (null, Error("CFG_PATH_OUTSIDE_WORKSPACE", "File reference escapes the workspace and no trusted file root contains it.", sourceFile, jsonPointer));
        }

        Diagnostic? reparseError = EnsureNoReparsePoints(fullPath, boundary);
        return reparseError is null ? (fullPath, null) : (null, reparseError with
        {
            JsonPointer = jsonPointer
        });
    }

    public static Diagnostic? EnsureNoReparsePoints(string path, string boundary)
    {
        string fullPath = Path.GetFullPath(path);
        string fullBoundary = Path.TrimEndingDirectorySeparator(Path.GetFullPath(boundary));
        if (!IsWithin(fullPath, fullBoundary))
        {
            return Error("CFG_PATH_OUTSIDE_WORKSPACE", "File reference escapes its trusted root.", fullPath);
        }

        FileSystemInfo? current = File.Exists(fullPath) ? new FileInfo(fullPath) : new DirectoryInfo(fullPath);
        while (current is not null && IsWithin(current.FullName, fullBoundary))
        {
            if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return Error("CFG_PATH_REPARSE_POINT", "Configuration paths cannot traverse symbolic links or reparse points.", fullPath);
            }

            if (PathComparer.Equals(Path.TrimEndingDirectorySeparator(current.FullName), fullBoundary))
            {
                break;
            }

            current = current switch
            {
                FileInfo fileInfo => fileInfo.Directory,
                DirectoryInfo directoryInfo => directoryInfo.Parent,
                _ => null
            };
        }

        return null;
    }

    public static bool IsWithin(string candidate, string root)
    {
        string relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(candidate));
        return relative == "." ||
            (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
    }

    private static bool ContainsParentTraversal(string path)
    {
        return path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(segment => segment == "..");
    }

    private static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static Diagnostic Error(string code, string message, string file, string? pointer = null)
    {
        return new(code, DiagnosticSeverity.Error, message, file, pointer);
    }
}
