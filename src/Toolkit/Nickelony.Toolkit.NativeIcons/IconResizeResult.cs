namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// The outcome of <see cref="IconImageSet.ResizeTo"/>: the images that were produced and the sizes that were not.
/// </summary>
/// <param name="Icon">
/// The images, one for each size that could be produced, smallest first; <see langword="null"/> when no size could.
/// </param>
/// <param name="MissingSizes">
/// The requested sizes that no image could give without being enlarged, which are neither invented nor listed
/// in <paramref name="Icon"/>.
/// </param>
/// <param name="UpscaledSizes">
/// The sizes of <paramref name="Icon"/> that were enlarged from a smaller image because the caller allowed it.
/// </param>
public sealed record IconResizeResult(IconImageSet? Icon, IReadOnlyList<int> MissingSizes, IReadOnlyList<int> UpscaledSizes);
