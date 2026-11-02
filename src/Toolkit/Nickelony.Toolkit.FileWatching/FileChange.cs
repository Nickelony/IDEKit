namespace Nickelony.Toolkit.FileWatching;

/// <summary>Represents one file change ready for forwarding.</summary>
/// <param name="FilePath">The affected file path.</param>
/// <param name="Kind">The effective file change kind.</param>
public readonly record struct FileChange(string FilePath, FileChangeKind Kind);
