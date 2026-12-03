namespace Nickelony.Toolkit.TreeList;

/// <summary>The files the clipboard of the operating system holds, and whether they were cut or copied.</summary>
/// <param name="FilePaths">The full paths of the files and folders.</param>
/// <param name="IsCut">Whether a paste moves the items, as a cut in a file manager asks, and not copies them.</param>
/// <remarks>
/// The record compares its list by reference, so two snapshots are equal when they came from the same read.
/// </remarks>
public sealed record FileClipboardSnapshot(IReadOnlyList<string> FilePaths, bool IsCut);
