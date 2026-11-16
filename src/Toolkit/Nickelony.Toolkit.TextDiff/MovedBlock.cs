namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// A block of lines that the diff reports as removed in one place and added in another, without a change.
/// </summary>
/// <param name="Original">The lines where the original text holds the block.</param>
/// <param name="Modified">The lines where the modified text holds it.</param>
public readonly record struct MovedBlock(LineSpan Original, LineSpan Modified);
