using System.Text;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Puts an <c>.icns</c> file into a macOS application bundle and points the bundle's
/// <c>Info.plist</c> at it, on any platform.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The writer scales the source to the sizes of <see cref="AppBundleIconOptions.Sizes"/>,
/// writes <c>Contents/Resources/{name}.icns</c> and sets <c>CFBundleIconFile</c> in <c>Contents/Info.plist</c>
/// to the name. It writes the icon file first, so the property list never names a file that is missing.
/// </description>
/// </item>
/// <item>
/// <description>
/// It edits the XML text of the property list in place, so the other keys, the comments, the indentation and the line
/// terminators stay as they are.
/// </description>
/// </item>
/// <item>
/// <description>
/// A binary property list, an <c>Info.plist</c> with no dictionary at its root, and one that is not UTF-8
/// are not edited, and the outcome says so. A file is UTF-8 when its bytes are valid and its XML declaration,
/// if it has one, names no other encoding.
/// </description>
/// </item>
/// <item>
/// <description>
/// An <c>Info.plist</c> that names <c>CFBundleIconName</c> points at an icon of an asset catalog,
/// which macOS prefers to the icon file. The writer does not build a catalog, so it leaves that key alone and reports
/// it in <see cref="IconTargetResult.Detail"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A change to the files of a bundle invalidates its code signature. The host signs the bundle
/// after it writes the icon, and touches the bundle so Finder shows the new icon.
/// </description>
/// </item>
/// </list>
/// </remarks>
public static class AppBundleIconWriter
{
	private const string IconFileKey = "CFBundleIconFile";
	private const string IconNameKey = "CFBundleIconName";

	/// <summary>Writes the icon of an application bundle.</summary>
	/// <param name="bundlePath">The path of the <c>.app</c> folder.</param>
	/// <param name="source">The images to make the icon from; one large square image is enough.</param>
	/// <param name="options">
	/// The name, sizes and upscaling rule; <see langword="null"/> takes <see cref="AppBundleIconOptions.Default"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// The outcome and the files written. A bundle that cannot take the icon is reported in the outcome,
	/// and so is a failure to write.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="bundlePath"/> is blank.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
	public static async Task<IconTargetResult> WriteAsync(
		string bundlePath,
		IconImageSet source,
		AppBundleIconOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(bundlePath);
		ArgumentNullException.ThrowIfNull(source);

		try
		{
			return await WriteCoreAsync(bundlePath, source, options: options ?? AppBundleIconOptions.Default, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return IconTargetResult.Refused(IconTargetKind.MacOSBundle, IconTargetOutcome.Canceled);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
		{
			return IconTargetResult.Refused(IconTargetKind.MacOSBundle, IconTargetOutcome.Failed, exception.Message);
		}
	}

	private static async Task<IconTargetResult> WriteCoreAsync(
		string bundlePath,
		IconImageSet source,
		AppBundleIconOptions options,
		CancellationToken cancellationToken
	)
	{
		string contents = Path.Combine(bundlePath, "Contents");
		string plistPath = Path.Combine(contents, "Info.plist");

		if (!Directory.Exists(bundlePath))
		{
			return IconTargetResult.Refused(
				IconTargetKind.MacOSBundle,
				IconTargetOutcome.TargetNotFound,
				$"The folder '{bundlePath}' does not exist."
			);
		}

		if (!File.Exists(plistPath))
			return IconTargetResult.Refused(IconTargetKind.MacOSBundle, IconTargetOutcome.InfoPlistMissing, $"The bundle has no '{plistPath}'.");

		byte[] plistBytes = await File.ReadAllBytesAsync(plistPath, cancellationToken).ConfigureAwait(false);

		if (plistBytes.AsSpan().StartsWith("bplist"u8))
		{
			return IconTargetResult.Refused(
				IconTargetKind.MacOSBundle,
				IconTargetOutcome.BinaryPropertyList,
				"Convert Info.plist to XML with 'plutil -convert xml1' first."
			);
		}

		bool hasBom = plistBytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);

		(string Text, bool Changed) plistEdit;
		bool namesAssetCatalogIcon;

		try
		{
			string plist = InfoPlistWriter.DecodeUtf8(plistBytes.AsSpan(hasBom ? Encoding.UTF8.Preamble.Length : 0));

			plistEdit = InfoPlistWriter.SetString(plist, IconFileKey, options.IconFileName);
			namesAssetCatalogIcon = InfoPlistWriter.HasKey(plist, IconNameKey);
		}
		catch (InvalidDataException exception)
		{
			return IconTargetResult.Refused(IconTargetKind.MacOSBundle, IconTargetOutcome.UnsupportedPropertyList, exception.Message);
		}

		IconResizeResult sized = source.ResizeTo(options.Sizes, options.AllowUpscaling);

		if (sized.Icon is null)
		{
			return IconTargetResult.Refused(
				kind: IconTargetKind.MacOSBundle,
				outcome: IconTargetOutcome.NoImages,
				detail: "The source has no square image for any size of the icon.",
				missingSizes: sized.MissingSizes
			);
		}

		string iconPath = Path.Combine(contents, "Resources", $"{options.IconFileName}.icns");
		List<string> written = [];

		await TargetFileWriter.WriteAsync(iconPath, IcnsCodec.Encode(sized.Icon), cancellationToken).ConfigureAwait(false);
		written.Add(Path.GetFullPath(iconPath));

		if (plistEdit.Changed)
		{
			byte[] edited = [.. hasBom ? Encoding.UTF8.Preamble.ToArray() : [], .. Encoding.UTF8.GetBytes(plistEdit.Text)];

			await TargetFileWriter.WriteAsync(plistPath, edited, cancellationToken).ConfigureAwait(false);
			written.Add(Path.GetFullPath(plistPath));
		}

		return new IconTargetResult
		{
			Kind = IconTargetKind.MacOSBundle,
			Outcome = sized.MissingSizes.Count > 0 ? IconTargetOutcome.WrittenWithMissingSizes : IconTargetOutcome.Written,
			WrittenFiles = written,
			MissingSizes = sized.MissingSizes,
			UpscaledSizes = sized.UpscaledSizes,

			Detail = namesAssetCatalogIcon
				? "Info.plist names CFBundleIconName, which macOS prefers to the icon file. Remove that key, or rebuild the asset catalog."
				: null,
		};
	}
}
