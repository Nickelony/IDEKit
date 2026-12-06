namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>Classifies how an installation of icons for the current user ended.</summary>
/// <remarks>
/// The enum can grow, so a host that switches over it keeps a default branch.
/// </remarks>
public enum IconInstallOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The operating system holds the change.</summary>
	Installed = 1,

	/// <summary>There was nothing to install: the staged theme folder or the bundle does not exist.</summary>
	NothingToInstall = 2,

	/// <summary>The operation belongs to another operating system than the one the host runs on.</summary>
	Unsupported = 3,

	/// <summary>
	/// A file could not be copied or touched; <see cref="IconInstallResult.Message"/> names the reason.
	/// </summary>
	Failed = 4,

	/// <summary>The token canceled the installation.</summary>
	Canceled = 5,
}

/// <summary>What an installation of icons for the current user did.</summary>
public sealed record IconInstallResult
{
	/// <summary>How the installation ended.</summary>
	public required IconInstallOutcome Outcome { get; init; }

	/// <summary>The full paths of the files that the installation created or replaced.</summary>
	public IReadOnlyList<string> CopiedPaths { get; init; } = [];

	/// <summary>
	/// The reason of a failure, or a note about a step that did not run, such as a missing icon cache tool.
	/// </summary>
	public string? Message { get; init; }

	/// <summary>
	/// The exception that the installation caught and turned into this result, such as the <see cref="IOException"/>
	/// of a failed copy; <see langword="null"/> when no exception was caught. <see cref="Message"/> carries the
	/// exception's message.
	/// </summary>
	public Exception? Exception { get; init; }

	/// <summary>
	/// Whether the operating system holds the change; an installed result can still carry a <see cref="Message"/> about
	/// a step that did not run, such as a missing icon cache tool.
	/// </summary>
	public bool Succeeded => Outcome == IconInstallOutcome.Installed;
}
