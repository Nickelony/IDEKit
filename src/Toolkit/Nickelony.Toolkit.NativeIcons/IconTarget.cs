namespace Nickelony.Toolkit.NativeIcons;

/// <summary>The kind of place that an icon writer put an icon into.</summary>
/// <remarks>
/// The enum can grow as the icon writers learn another place to put an icon, so a host that switches over it keeps
/// a default branch.
/// </remarks>
public enum IconTargetKind
{
	/// <summary>The icon group of a Windows executable or library.</summary>
	WindowsExecutable,

	/// <summary>A standalone <c>.ico</c> file.</summary>
	WindowsIconFile,

	/// <summary>The <c>Contents/Resources</c> folder and the <c>Info.plist</c> of a macOS application bundle.</summary>
	MacOSBundle,

	/// <summary>A standalone <c>.icns</c> file.</summary>
	MacOSIconFile,

	/// <summary>The <c>hicolor</c> icon theme folders of a Linux installation tree.</summary>
	LinuxIconTheme,
}

/// <summary>Classifies how writing an icon to one target ended.</summary>
/// <remarks>
/// A member other than <see cref="Written"/> and <see cref="WrittenWithMissingSizes"/> means that the target
/// was not changed, except <see cref="Failed"/> and <see cref="Canceled"/>, which can leave the files that were written
/// before the failure or the cancellation. The enum can grow as the icon writers learn another way for a write to end,
/// so a host that switches over it keeps a default branch.
/// </remarks>
public enum IconTargetOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>Every requested size was written.</summary>
	Written = 1,

	/// <summary>
	/// The icon was written, but the source had no image for some requested sizes,
	/// which <see cref="IconTargetResult.MissingSizes"/> lists.
	/// </summary>
	WrittenWithMissingSizes = 2,

	/// <summary>The source had no image for any requested size, so nothing was written.</summary>
	NoImages = 3,

	/// <summary>The executable, the bundle or the folder that the icon was meant for does not exist.</summary>
	TargetNotFound = 4,

	/// <summary>The file is no PE image, or its headers or resources are malformed.</summary>
	NotAnExecutable = 5,

	/// <summary>The executable has no resource section, and the writer adds none.</summary>
	NoResourceSection = 6,

	/// <summary>The bundle has no <c>Contents/Info.plist</c>.</summary>
	InfoPlistMissing = 7,

	/// <summary>
	/// The <c>Info.plist</c> is a binary property list, which the writer does not edit;
	/// <c>plutil -convert xml1</c> converts it.
	/// </summary>
	BinaryPropertyList = 8,

	/// <summary>
	/// The <c>Info.plist</c> is no XML property list with a dictionary at its root, or it is not UTF-8, so the writer
	/// left it alone.
	/// </summary>
	UnsupportedPropertyList = 9,

	/// <summary>A file could not be read or written; <see cref="IconTargetResult.Message"/> names the reason.</summary>
	Failed = 10,

	/// <summary>The token canceled the write.</summary>
	Canceled = 11,

	/// <summary>
	/// The executable is signed and the options keep the signature, or its layout leaves no place for the
	/// new resource section; <see cref="IconTargetResult.Message"/> names the constraint.
	/// </summary>
	UnsupportedExecutable = 12,
}

/// <summary>What a writer did for one target: the files it wrote, and the sizes and notes it reports.</summary>
public sealed record IconTargetResult
{
	/// <summary>The kind of target that the writer worked on.</summary>
	public required IconTargetKind Kind { get; init; }

	/// <summary>How the write ended.</summary>
	public required IconTargetOutcome Outcome { get; init; }

	/// <summary>The full paths of the files that the writer created or replaced.</summary>
	public IReadOnlyList<string> WrittenPaths { get; init; } = [];

	/// <summary>The requested sizes that the source had no image for, and that the writer did not invent.</summary>
	public IReadOnlyList<int> MissingSizes { get; init; } = [];

	/// <summary>The sizes that were enlarged from a smaller image because the request allowed upscaling.</summary>
	public IReadOnlyList<int> UpscaledSizes { get; init; } = [];

	/// <summary>
	/// A note for the user: the reason of a failure, or a fact about the target that the icon does not fix, such as
	/// an <c>Info.plist</c> that names <c>CFBundleIconName</c> for an outcome of <see cref="IconTargetOutcome.Written"/>.
	/// </summary>
	public string? Message { get; init; }

	/// <summary>
	/// The exception that the writer caught and turned into this result, such as the <see cref="IOException"/> of a
	/// failed write; <see langword="null"/> when no exception was caught, and for a refusal that the writer detected
	/// itself. <see cref="Message"/> carries the exception's message.
	/// </summary>
	public Exception? Exception { get; init; }

	/// <summary>
	/// Whether the icon was written, with every requested size or with some of them; a written target can still carry
	/// a <see cref="Message"/> that says why the system may not show it, such as an <c>Info.plist</c> that names
	/// <c>CFBundleIconName</c>.
	/// </summary>
	public bool Succeeded => Outcome is IconTargetOutcome.Written or IconTargetOutcome.WrittenWithMissingSizes;

	/// <summary>Builds the result of a target that was not changed.</summary>
	internal static IconTargetResult Refused(
		IconTargetKind kind,
		IconTargetOutcome outcome,
		string? message = null,
		IReadOnlyList<int>? missingSizes = null,
		Exception? exception = null
	)
	{
		return new()
		{
			Kind = kind,
			Outcome = outcome,
			Message = message,
			MissingSizes = missingSizes ?? [],
			Exception = exception,
		};
	}
}
