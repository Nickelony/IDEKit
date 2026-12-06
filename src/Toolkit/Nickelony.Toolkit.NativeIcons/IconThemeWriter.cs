namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Lays out the icons of an application in the folders of a Linux icon theme, on any platform.</summary>
/// <remarks>
/// <para>
/// The writer scales the source to each size of <see cref="IconThemeOptions.Sizes"/> and writes
/// <c>{prefixFolder}/share/icons/{theme}/{N}x{N}/{context}/{name}.png</c> for each, and
/// <c>scalable/{context}/{name}.svg</c> when the options carry an SVG. The prefix folder is the prefix of a Linux
/// installation, such as a staging folder for an AppImage, a Debian package or a Flatpak, or <c>~/.local</c> for
/// the current user. The writer creates missing folders and replaces a file already there.
/// </para>
/// <para>
/// A desktop entry names the icon without its folder and extension, and the theme
/// lookup finds the size. Pass the same name as <c>FileAssociationRequest.IconName</c> to write it as the <c>Icon</c>
/// key of the entry. The theme folder gets no <c>index.theme</c>, so the writer is meant for <c>hicolor</c>,
/// whose definition every system holds.
/// </para>
/// </remarks>
public static class IconThemeWriter
{
	/// <summary>Writes the icon of an application into a theme tree.</summary>
	/// <param name="prefixFolderPath">
	/// The prefix that holds <c>share/icons</c>; the folder is created when it is missing.
	/// </param>
	/// <param name="iconName">
	/// The name of the icon, such as <c>tomb-editor</c> or <c>org.example.TombEditor</c>.
	/// </param>
	/// <param name="source">The images to make the icon from; one large square image is enough.</param>
	/// <param name="options">
	/// The theme, context, sizes and SVG; <see langword="null"/> takes <see cref="IconThemeOptions.Default"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// The outcome and the files written. A failure to write is reported in the outcome and is not thrown.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="prefixFolderPath"/> is blank, or <paramref name="iconName"/> is not a valid icon name.
	/// </exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="iconName"/> or <paramref name="source"/> is <see langword="null"/>.
	/// </exception>
	public static async Task<IconTargetResult> WriteAsync(
		string prefixFolderPath,
		string iconName,
		IconImageSet source,
		IconThemeOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(prefixFolderPath);

		ArgumentNullException.ThrowIfNull(iconName);
		ArgumentNullException.ThrowIfNull(source);

		ValidateIconName(iconName);

		try
		{
			return await WriteCoreAsync(prefixFolderPath, iconName, source, options: options ?? IconThemeOptions.Default, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return IconTargetResult.Refused(IconTargetKind.LinuxIconTheme, IconTargetOutcome.Canceled);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
		{
			return IconTargetResult.Refused(IconTargetKind.LinuxIconTheme, IconTargetOutcome.Failed, exception.Message, exception: exception);
		}
	}

	private static async Task<IconTargetResult> WriteCoreAsync(
		string prefixFolderPath,
		string iconName,
		IconImageSet source,
		IconThemeOptions options,
		CancellationToken cancellationToken
	)
	{
		IconResizeResult sized = source.ResizeTo(options.Sizes, options.AllowUpscaling);

		if (sized.Icon is null && options.Svg is null)
		{
			return IconTargetResult.Refused(
				kind: IconTargetKind.LinuxIconTheme,
				outcome: IconTargetOutcome.NoImages,
				message: "The source has no square image for any size of the icon.",
				missingSizes: sized.MissingSizes
			);
		}

		string theme = Path.Combine(path1: prefixFolderPath, path2: "share", path3: "icons", path4: options.ThemeName);
		List<string> written = [];

		foreach (IconImage image in (IEnumerable<IconImage>?)sized.Icon ?? [])
		{
			string path = Path.Combine(path1: theme, path2: $"{image.Width}x{image.Height}", path3: options.Context, path4: $"{iconName}.png");
			byte[] png = image.IsPng ? image.Data.ToArray() : PngCodec.Encode(image.Decode());

			await TargetFileWriter.WriteAsync(path, png, cancellationToken).ConfigureAwait(false);
			written.Add(Path.GetFullPath(path));
		}

		if (options.Svg is { } svg)
		{
			string path = Path.Combine(path1: theme, path2: "scalable", path3: options.Context, path4: $"{iconName}.svg");

			await TargetFileWriter.WriteAsync(path, svg, cancellationToken).ConfigureAwait(false);
			written.Add(Path.GetFullPath(path));
		}

		return new IconTargetResult
		{
			Kind = IconTargetKind.LinuxIconTheme,
			Outcome = sized.MissingSizes.Count > 0 ? IconTargetOutcome.WrittenWithMissingSizes : IconTargetOutcome.Written,
			WrittenPaths = written,
			MissingSizes = sized.MissingSizes,
			UpscaledSizes = sized.UpscaledSizes,
		};
	}

	/// <summary>
	/// Tells whether a name can be the name of an icon file, which is how <see cref="WriteAsync"/> and the one-call
	/// writer check it.
	/// </summary>
	internal static bool IsIconName(string iconName)
	{
		return iconName.Length is not (0 or > 128)
			&& !iconName.StartsWith('.')
			&& iconName.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '+');
	}

	/// <summary>
	/// The rule that <see cref="IsIconName"/> checks, as the message of the exception for a name that breaks it.
	/// </summary>
	internal static string IconNameRule => "An icon name is from 1 to 128 letters, digits, '-', '_', '.' or '+', and does not start with a dot.";

	private static void ValidateIconName(string iconName)
	{
		if (!IsIconName(iconName))
			throw new ArgumentException(IconNameRule, nameof(iconName));
	}
}
