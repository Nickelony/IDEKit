namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Chooses the resource ids that <see cref="ExecutableIconWriter"/> gives the icon group and its images.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The shell shows the first group icon of the file: a named one, such as <c>MAINICON</c>,
/// if the file has any, otherwise the one with the lowest number. In a file with no named group, a group with a lower
/// id than the others becomes the application icon.
/// </description>
/// </item>
/// <item>
/// <description>
/// The default keeps the group and the ids of the file's first icon, or uses the id 1 in a file with no icon.
/// </description>
/// </item>
/// <item>
/// <description>A group with the chosen id is replaced with its images, and the other groups stay.</description>
/// </item>
/// <item>
/// <description>
/// A new numbered group cannot sort before a named one, so in a file whose first group is named,
/// a <see cref="GroupId"/> that no group has replaces the named group and keeps its name.
/// </description>
/// </item>
/// <item>
/// <description>
/// A new icon invalidates an Authenticode signature, so the writer refuses a signed executable unless
/// <see cref="RemoveSignature"/> is set.
/// </description>
/// </item>
/// <item>
/// <description>
/// The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ShellIntegrationGuide.md#windows-executable-and-ico-file">shell integration guide</see>
/// covers the ids.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed record ExecutableIconWriteOptions
{
	private readonly int? _groupId;
	private readonly int? _firstImageId;

	/// <summary>
	/// Options that replace the first group icon of the file and number its images from the lowest free id.
	/// </summary>
	public static ExecutableIconWriteOptions Default { get; } = new();

	/// <summary>
	/// The id of the group icon to write, or <see langword="null"/> to replace the first group icon of the file.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is outside the range from 1 to 65535.</exception>
	/// <remarks>
	/// An id that the file lacks replaces the named first group instead, when the file has one.
	/// </remarks>
	public int? GroupId
	{
		get => _groupId;
		init => _groupId = Validate(value, nameof(GroupId));
	}

	/// <summary>
	/// The id of the first image, with the others following it in order, or <see langword="null"/> to number the images
	/// from the lowest id that no other group uses.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is outside the range from 1 to 65535.</exception>
	public int? FirstImageId
	{
		get => _firstImageId;
		init => _firstImageId = Validate(value, nameof(FirstImageId));
	}

	/// <summary>
	/// Whether the writer removes the Authenticode signature of a signed executable, which the new icon invalidates
	/// anyway; the default is <see langword="false"/>, and the writer then refuses a signed executable.
	/// </summary>
	/// <remarks>
	/// The writer cuts the certificate off the file and empties the security directory, so the host signs the executable
	/// again afterwards.
	/// </remarks>
	public bool RemoveSignature { get; init; }

	private static int? Validate(int? value, string parameterName)
	{
		if (value is { } id)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(id, 1, parameterName);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(id, ushort.MaxValue, parameterName);
		}

		return value;
	}
}
