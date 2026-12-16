// -----------------------------------------------------------------------
//  <copyright file="StudioPublisher.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Studio.Core;

namespace SimuKit.Studio;

/// <summary>Copies the current Studio application directory to a portable destination.</summary>
public sealed class StudioPublisher : IStudioPublisher
{
    /// <inheritdoc />
    public async Task<string> PublishPortableAsync(string destinationRoot, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationRoot);
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory));
        string destination = Path.GetFullPath(Path.Combine(destinationRoot, "SimuKitStudio-portable"));
        string relative = Path.GetRelativePath(source, destination);
        if (relative == "." || (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
            throw new InvalidOperationException("Portable output cannot be nested inside the current application directory.");
        string[] files = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
            .Where(path => !path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (string file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using FileStream input = new(file, FileMode.Open, FileAccess.Read, FileShare.Read, 65_536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using FileStream output = new(path, FileMode.Create, FileAccess.Write, FileShare.None, 65_536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
        }
        return destination;
    }
}
