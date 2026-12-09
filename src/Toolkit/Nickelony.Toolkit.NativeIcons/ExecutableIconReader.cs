namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Reads the application icon of a Windows executable from its resources, on any platform.</summary>
/// <remarks>
/// <para>
/// The application icon is the first group icon of the file, which is the one the shell shows. The reader parses the PE
/// image itself and calls no Windows API, so it also reads an executable that was copied to Linux or macOS.
/// </para>
/// <para>
/// A host reads each file once: the returned <see cref="IconImageSet"/> holds every image of the icon, so the host
/// keeps the set and picks a size from it with <see cref="IconImageSet.FindBestFit"/>, rather than reading the file
/// again for each size.
/// </para>
/// <para>
/// The reader enters the icon and group icon resources only, so a damaged resource of another type
/// does not fail the read. It refuses a resource tree that lists a directory twice, that lists more entries
/// than its section holds or more than 1,048,576, whose names are together longer than the section, or whose payload
/// ranges overlap and together pass it, and a resource section larger than 256 MiB. Several data entries
/// may list one payload, as a resource compiler writes for an icon that two ids share.
/// </para>
/// </remarks>
public static class ExecutableIconReader
{
	/// <summary>Reads the application icon of the executable at a path.</summary>
	/// <param name="path">The path of a PE file such as an <c>.exe</c> or a <c>.dll</c>.</param>
	/// <returns>The images of the icon, or <see langword="null"/> when the file holds no icon.</returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
	/// <exception cref="InvalidDataException">
	/// The file is no PE image, it ends inside its headers, its resources are malformed, or its resource section
	/// is larger than 256 MiB.
	/// </exception>
	/// <exception cref="IOException">The file cannot be read.</exception>
	/// <exception cref="UnauthorizedAccessException">
	/// The system refused to read the file, such as a directory or a file that the account may not read.
	/// </exception>
	/// <remarks>
	/// The reader reads the headers and the resource section of the file,
	/// and not the rest of it. It holds the resource section, which is at most 256 MiB, and a copy of the icon
	/// and group icon resources in it.
	/// </remarks>
	public static IconImageSet? Read(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		return IconResources.Extract(PeResourceReader.ReadIconTree(path));
	}

	/// <summary>Reads the application icon of a PE image in memory.</summary>
	/// <param name="image">The complete content of the executable.</param>
	/// <returns>The images of the icon, or <see langword="null"/> when the image holds no icon.</returns>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PE image, its resources are malformed, or its resource section is larger than 256 MiB.
	/// </exception>
	/// <remarks>
	/// The reader reads the image in place and copies the icon and group icon resources of the file, whatever the size
	/// of the icon it returns.
	/// </remarks>
	public static IconImageSet? Read(ReadOnlySpan<byte> image) => IconResources.Extract(PeResourceReader.ReadIconTree(image));

	/// <summary>Tells whether a PE image in memory carries a certificate table, which a new icon invalidates.</summary>
	/// <param name="image">The complete content of the executable.</param>
	/// <returns>
	/// <see langword="true"/> when the image is signed; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="InvalidDataException">The bytes are no PE image, or its headers are malformed.</exception>
	/// <remarks>
	/// A host asks before it writes anything, such as to show that the signature would be lost.
	/// <see cref="ExecutableIconWriter"/> refuses a signed executable unless
	/// <see cref="ExecutableIconOptions.RemoveSignature"/> is set, and <see cref="ApplicationIconWriter"/> reports
	/// that refusal as <see cref="IconTargetOutcome.UnsupportedExecutable"/>. The test reads the headers and does not
	/// check the certificate.
	/// </remarks>
	public static bool IsSigned(ReadOnlySpan<byte> image) => PeHeaderReader.Read(image).Optional.CertificateTableDirectory.Size != 0;
}
