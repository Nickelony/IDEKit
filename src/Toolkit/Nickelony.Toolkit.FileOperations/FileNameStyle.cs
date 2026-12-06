namespace Nickelony.Toolkit.FileOperations;

/// <summary>Which file system's naming rules a <see cref="FileNamePolicy"/> applies.</summary>
/// <remarks>
/// The enum can grow as the policy learns the naming rules of another file system, so a host that switches
/// over it keeps a default branch. Under every style, a blank name, <c>.</c> and <c>..</c> are errors.
/// </remarks>
public enum FileNameStyle
{
	/// <summary>
	/// The rules of Windows: reserved device names, no trailing dot or space, and the characters that Win32 refuses.
	/// </summary>
	Windows = 0,

	/// <summary>
	/// The rules of Linux: only the separator, NUL, and an unpaired surrogate are invalid characters, and the limit
	/// counts UTF-8 bytes.
	/// </summary>
	Linux = 1,

	/// <summary>The rules of macOS: the Linux rules, and the colon and a leading dot draw a warning.</summary>
	MacOS = 2,

	/// <summary>The strictest union of the rules, for a name that must be valid on every system.</summary>
	Portable = 3,
}
