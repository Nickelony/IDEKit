namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>Which file system's naming rules a <see cref="FileNamePolicy"/> applies.</summary>
public enum FileNameStyle
{
	/// <summary>The rules of Windows: reserved device names, no trailing dot or space, and the characters that Win32 refuses.</summary>
	Windows = 0,

	/// <summary>The rules of Linux: only the separator and NUL are invalid, and the limit counts UTF-8 bytes.</summary>
	Linux = 1,

	/// <summary>The rules of macOS: the Linux rules, and the colon and a leading dot draw a warning.</summary>
	MacOS = 2,

	/// <summary>The strictest union of the rules, for a name that must be valid on every system.</summary>
	Portable = 3,
}
