using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Replaces the application icon of a Windows executable by rewriting its resource section, on any platform.
/// </summary>
/// <remarks>
/// <para>
/// The writer replaces the images of one group icon, which is the first group
/// of the file unless <see cref="ExecutableIconWriteOptions.GroupId"/> names another, and keeps every other resource,
/// such as the manifest and the version. It leaves the virtual address of every other section
/// as it is, so the executable runs as before. The new resource section stays where it was when it still fits
/// before the next section, and otherwise, moves behind the last section and leaves its old range as an empty
/// section named <c>.gap</c>, because the loader maps sections without a gap. An executable with no resource section
/// is refused with a <see cref="NotSupportedException"/>.
/// </para>
/// <para>
/// A rewrite invalidates an Authenticode signature. The host signs the executable after it replaces the icon.
/// </para>
/// </remarks>
public static class ExecutableIconWriter
{
	/// <summary>Builds the executable with another application icon.</summary>
	/// <param name="image">The complete content of the executable.</param>
	/// <param name="icon">The images of the new icon.</param>
	/// <param name="options">
	/// The ids of the group icon and of its first image;
	/// <see langword="null"/> takes <see cref="ExecutableIconWriteOptions.Default"/>.
	/// </param>
	/// <returns>The complete content of the changed executable.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="icon"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// An image of <paramref name="icon"/> is wider or higher than <see cref="IconFileCodec.MaxImageSize"/> pixels,
	/// the image ids from <see cref="ExecutableIconWriteOptions.FirstImageId"/> pass 65535, or an image id belongs
	/// to another group icon of the file.
	/// </exception>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PE image, or its headers or resources are malformed.
	/// </exception>
	/// <exception cref="NotSupportedException">The executable has no resource section.</exception>
	public static byte[] Replace(ReadOnlySpan<byte> image, IconImageSet icon, ExecutableIconWriteOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(icon);

		var pe = PeImage.Open(image.ToArray());
		ResourceDirectory resources = pe.ReadResources();

		IconResources.Replace(resources, icon, options ?? ExecutableIconWriteOptions.Default);

		return pe.WithResources(resources);
	}

	/// <summary>Replaces the application icon of the executable at a path.</summary>
	/// <param name="path">The path of the executable.</param>
	/// <param name="icon">The images of the new icon.</param>
	/// <param name="options">
	/// The ids of the group icon and of its first image;
	/// <see langword="null"/> takes <see cref="ExecutableIconWriteOptions.Default"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// A task that ends when the executable holds the new icon; the file keeps its old content when the task fails.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="path"/> is blank, an image of <paramref name="icon"/>
	/// is wider or higher than <see cref="IconFileCodec.MaxImageSize"/> pixels, the image ids
	/// from <see cref="ExecutableIconWriteOptions.FirstImageId"/> pass 65535, or an image id belongs to another group
	/// icon of the file.
	/// </exception>
	/// <exception cref="InvalidDataException">
	/// The file is no PE image, or its headers or resources are malformed.
	/// </exception>
	/// <exception cref="NotSupportedException">The executable has no resource section.</exception>
	/// <exception cref="IOException">
	/// The file cannot be read or replaced, such as when a running process holds it.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> canceled the write.
	/// </exception>
	public static async Task ReplaceAsync(
		string path,
		IconImageSet icon,
		ExecutableIconWriteOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentNullException.ThrowIfNull(icon);

		byte[] original = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
		byte[] changed = Replace(original, icon, options);

		AtomicWriteResult result = await new AtomicFileWriter()
			.WriteAsync(
				destinationPath: path,
				content: changed,
				options: new AtomicWriteOptions { Mode = AtomicWriteMode.ReplaceExisting },
				cancellationToken
			)
			.ConfigureAwait(false);

		cancellationToken.ThrowIfCancellationRequested();

		if (result.Outcome != AtomicWriteOutcome.Written)
			throw new IOException($"The executable '{path}' was not replaced ({result.Outcome}).", result.Exception);
	}
}
