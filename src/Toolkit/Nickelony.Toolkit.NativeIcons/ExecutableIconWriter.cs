using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Replaces the application icon of a Windows executable by rewriting its resource section, on any platform.
/// </summary>
/// <remarks>
/// <para>
/// The writer replaces the images of one group icon, which is the first group
/// of the file unless <see cref="ExecutableIconOptions.GroupId"/> names another, and keeps the other resources,
/// such as the manifest and the version. It keeps the virtual address of every other section,
/// so the executable runs as before. The new resource section stays where it was when it still fits
/// before the next section. Otherwise, it moves behind the last section and leaves its old range as an empty
/// section named <c>.gap</c>, because the loader maps sections without a gap. A section table with no free slot for that
/// section grows its header area by one file alignment block when the first section leaves room for it, and the data of every section
/// moves back with the file offsets that point at it. An executable that cannot grow its headers keeps the
/// resource section in place and moves up the base relocation section behind it, when no other section follows.
/// An executable with no resource section, or whose layout allows none of these, is refused with a
/// <see cref="NotSupportedException"/> that names the constraint of each placement.
/// </para>
/// <para>
/// A rewrite invalidates an Authenticode signature, so the writer refuses a signed executable, unless
/// <see cref="ExecutableIconOptions.RemoveSignature"/> asks it to remove the signature. The host signs the
/// executable after it replaces the icon.
/// </para>
/// <para>
/// Data appended behind the sections, such as the payload of an installer or a .NET single-file bundle, is found by its file
/// offset, so the writer never moves it: it keeps the raw size of the resource section when the new resources fit in it,
/// and otherwise refuses the executable with a <see cref="NotSupportedException"/>.
/// </para>
/// </remarks>
public static class ExecutableIconWriter
{
	/// <summary>Builds the executable with another application icon.</summary>
	/// <param name="image">The complete content of the executable.</param>
	/// <param name="icon">The images of the new icon.</param>
	/// <param name="options">
	/// The ids of the group icon and of its first image;
	/// <see langword="null"/> takes <see cref="ExecutableIconOptions.Default"/>.
	/// </param>
	/// <returns>The complete content of the changed executable.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="icon"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// An image of <paramref name="icon"/> is wider or higher than <see cref="IcoCodec.MaxImageSize"/> pixels,
	/// the image ids from <see cref="ExecutableIconOptions.FirstImageId"/> pass 65535, or an image id belongs
	/// to another group icon of the file.
	/// </exception>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PE image, or its headers or resources are malformed.
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// The executable has no resource section, it is signed and <see cref="ExecutableIconOptions.RemoveSignature"/>
	/// is <see langword="false"/>, or its layout allows no place for the new resource section; the message names
	/// the constraint.
	/// </exception>
	/// <remarks>
	/// Each image is stored as given, in the form it has. <see cref="ApplicationIconWriter"/> stores the sizes below
	/// 256 as bitmaps and reports a refusal as an outcome, where this method throws.
	/// </remarks>
	public static byte[] Replace(ReadOnlySpan<byte> image, IconImageSet icon, ExecutableIconOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(icon);

		options ??= ExecutableIconOptions.Default;

		var pe = PeImage.Open(image.ToArray());

		if (pe.IsSigned)
		{
			if (!options.RemoveSignature)
			{
				throw new UnrewritableExecutableException(
					"The executable is signed, and a new icon invalidates its signature. Set RemoveSignature to remove the signature, and sign the executable afterwards."
				);
			}

			pe = PeImage.Open(pe.WithoutSignature());
		}

		ResourceDirectory resources = pe.ReadResources();

		IconResources.Replace(resources, icon, options);

		return ResourceSectionWriter.Write(pe, resources);
	}

	/// <summary>Replaces the application icon of the executable at a path.</summary>
	/// <param name="path">The path of the executable.</param>
	/// <param name="icon">The images of the new icon.</param>
	/// <param name="options">
	/// The ids of the group icon and of its first image;
	/// <see langword="null"/> takes <see cref="ExecutableIconOptions.Default"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// A task that ends when the executable holds the new icon. When it fails, the file keeps its old content, unless
	/// the exception is an <see cref="AtomicWriteException"/> whose <see cref="AtomicWriteException.Outcome"/> is
	/// <see cref="AtomicWriteOutcome.PublishStateUnknown"/>.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="path"/> is blank, an image of <paramref name="icon"/>
	/// is wider or higher than <see cref="IcoCodec.MaxImageSize"/> pixels, the image ids
	/// from <see cref="ExecutableIconOptions.FirstImageId"/> pass 65535, or an image id belongs to another group
	/// icon of the file.
	/// </exception>
	/// <exception cref="InvalidDataException">
	/// The file is no PE image, or its headers or resources are malformed.
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// The executable has no resource section, it is signed and <see cref="ExecutableIconOptions.RemoveSignature"/>
	/// is <see langword="false"/>, or its layout allows no place for the new resource section; the message names
	/// the constraint.
	/// </exception>
	/// <exception cref="IOException">
	/// The file cannot be read or replaced, such as when a running process holds it. A replace that ends with an
	/// effect that is not known throws an <see cref="AtomicWriteException"/>, which derives from this type.
	/// </exception>
	/// <exception cref="UnauthorizedAccessException">
	/// The system refused to read or replace the file, such as a read-only file or a folder the account may not write.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> canceled the write.
	/// </exception>
	/// <remarks>
	/// Each image is stored as given, in the form it has, as <see cref="Replace"/> does.
	/// </remarks>
	public static async Task ReplaceAsync(
		string path,
		IconImageSet icon,
		ExecutableIconOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentNullException.ThrowIfNull(icon);

		byte[] original = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
		byte[] changed = Replace(original, icon, options);

		await TargetFileWriter.WriteAsync(path, content: changed, cancellationToken, mode: AtomicWriteMode.ReplaceExisting).ConfigureAwait(false);
	}
}
