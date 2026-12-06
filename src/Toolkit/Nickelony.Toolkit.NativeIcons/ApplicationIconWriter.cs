namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Writes the icon of an application for every platform a build targets, from one set of source images, on any host.
/// </summary>
/// <remarks>
/// <para>
/// The writer works through the targets
/// that the request names, in the order executable, <c>.ico</c> file, bundle, <c>.icns</c> file and Linux tree,
/// and returns one <see cref="IconTargetResult"/> for each. A target that cannot take the icon, such as a binary
/// property list or an executable with no resource section, is an outcome and stops no other target.
/// </para>
/// <para>
/// A size the source cannot give is reported in <see cref="IconTargetResult.MissingSizes"/> and not invented,
/// unless the request allows upscaling. Every file is written atomically, and a rewritten executable or bundle needs
/// signing afterwards.
/// </para>
/// </remarks>
public static class ApplicationIconWriter
{
	/// <summary>Writes the icon to each target the request names.</summary>
	/// <param name="request">The source images and the targets.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the write; the targets after the cancellation
	/// report <see cref="IconTargetOutcome.Canceled"/>.
	/// </param>
	/// <returns>One result for each target, in the order the remarks give.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or its <c>Source</c> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// The request names no target, a path of the request is blank, or <c>ThemePrefixFolderPath</c> has no
	/// <c>ThemeIconName</c> or one that is no icon name. No target is written in any of these cases.
	/// </exception>
	public static async Task<ApplicationIconResult> WriteAsync(ApplicationIconRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Source);

		Validate(request);

		List<Func<CancellationToken, Task<IconTargetResult>>> targets = [];

		if (request.ExecutablePath is { } executable)
			targets.Add(token => WriteExecutableAsync(request, executable, token));

		if (request.IcoFilePath is { } ico)
			targets.Add(token => WriteIcoAsync(request, ico, token));

		if (request.BundlePath is { } bundle)
		{
			targets.Add(token =>
				AppBundleIconWriter.WriteAsync(
					bundlePath: bundle,
					source: request.Source,
					options: BundleOptionsOf(request),
					cancellationToken: token
				)
			);
		}

		if (request.IcnsFilePath is { } icns)
			targets.Add(token => WriteIcnsAsync(request, icns, token));

		if (request.ThemePrefixFolderPath is { } prefixFolderPath && request.ThemeIconName is { } name)
		{
			targets.Add(token =>
				IconThemeWriter.WriteAsync(
					prefixFolderPath: prefixFolderPath,
					iconName: name,
					source: request.Source,
					options: ThemeOptionsOf(request),
					cancellationToken: token
				)
			);
		}

		List<IconTargetResult> results = [];

		foreach (Func<CancellationToken, Task<IconTargetResult>> writeTargetAsync in targets)
			results.Add(await writeTargetAsync(cancellationToken).ConfigureAwait(false));

		return new ApplicationIconResult { Targets = results };
	}

	/// <summary>
	/// Checks the arguments of every target before the first write, so a bad one cannot leave the targets
	/// before it changed.
	/// </summary>
	private static void Validate(ApplicationIconRequest request)
	{
		(string? Path, string Name)[] paths =
		[
			(request.ExecutablePath, nameof(request.ExecutablePath)),
			(request.IcoFilePath, nameof(request.IcoFilePath)),
			(request.BundlePath, nameof(request.BundlePath)),
			(request.IcnsFilePath, nameof(request.IcnsFilePath)),
			(request.ThemePrefixFolderPath, nameof(request.ThemePrefixFolderPath)),
		];

		if (paths.All(entry => entry.Path is null))
			throw new ArgumentException("The request names no target.", nameof(request));

		foreach ((string? path, string name) in paths)
		{
			if (path is not null && string.IsNullOrWhiteSpace(path))
				throw new ArgumentException($"{name} is blank.", nameof(request));
		}

		if (request.ThemePrefixFolderPath is not null && string.IsNullOrWhiteSpace(request.ThemeIconName))
			throw new ArgumentException("A Linux tree needs the name of the icon.", nameof(request));

		if (request.ThemePrefixFolderPath is not null && request.ThemeIconName is { } iconName && !IconThemeWriter.IsIconName(iconName))
			throw new ArgumentException(IconThemeWriter.IconNameRule, nameof(request));
	}

	private static AppBundleIconOptions BundleOptionsOf(ApplicationIconRequest request)
	{
		AppBundleIconOptions options = request.BundleOptions ?? AppBundleIconOptions.Default;
		return options with { AllowUpscaling = options.AllowUpscaling || request.AllowUpscaling };
	}

	private static IconThemeOptions ThemeOptionsOf(ApplicationIconRequest request)
	{
		IconThemeOptions options = request.ThemeOptions ?? IconThemeOptions.Default;
		return options with { AllowUpscaling = options.AllowUpscaling || request.AllowUpscaling };
	}

	private static async Task<IconTargetResult> WriteExecutableAsync(ApplicationIconRequest request, string path, CancellationToken cancellationToken)
	{
		if (!File.Exists(path))
			return IconTargetResult.Refused(IconTargetKind.WindowsExecutable, IconTargetOutcome.TargetNotFound, $"The file '{path}' does not exist.");

		return await WriteWindowsAsync(
				request,
				kind: IconTargetKind.WindowsExecutable,
				path,
				writeAsync: (icon, token) => ExecutableIconWriter.ReplaceAsync(path, icon, options: request.ExecutableOptions, cancellationToken: token),
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private static async Task<IconTargetResult> WriteIcoAsync(ApplicationIconRequest request, string path, CancellationToken cancellationToken)
	{
		return await WriteWindowsAsync(
				request,
				kind: IconTargetKind.WindowsIconFile,
				path,
				writeAsync: (icon, token) => TargetFileWriter.WriteAsync(path, IcoCodec.Encode(icon), token),
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private static async Task<IconTargetResult> WriteIcnsAsync(ApplicationIconRequest request, string path, CancellationToken cancellationToken)
	{
		AppBundleIconOptions options = BundleOptionsOf(request);

		try
		{
			IconResizeResult sized = request.Source.ResizeTo(options.Sizes, options.AllowUpscaling);

			if (sized.Icon is null)
			{
				return IconTargetResult.Refused(
					kind: IconTargetKind.MacOSIconFile,
					outcome: IconTargetOutcome.NoImages,
					message: "The source has no square image for any size of the icon.",
					missingSizes: sized.MissingSizes
				);
			}

			await TargetFileWriter.WriteAsync(path, IcnsCodec.Encode(sized.Icon), cancellationToken).ConfigureAwait(false);

			return Written(IconTargetKind.MacOSIconFile, path, sized);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return IconTargetResult.Refused(IconTargetKind.MacOSIconFile, IconTargetOutcome.Canceled);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
		{
			return IconTargetResult.Refused(IconTargetKind.MacOSIconFile, IconTargetOutcome.Failed, exception.Message, exception: exception);
		}
	}

	/// <summary>
	/// Scales the source to the Windows sizes, stores the images the way Windows reads them, and runs the write
	/// of one target.
	/// </summary>
	private static async Task<IconTargetResult> WriteWindowsAsync(
		ApplicationIconRequest request,
		IconTargetKind kind,
		string path,
		Func<IconImageSet, CancellationToken, Task> writeAsync,
		CancellationToken cancellationToken
	)
	{
		IconResizeResult sized;
		IconImageSet? prepared;

		try
		{
			sized = request.Source.ResizeTo(request.WindowsSizes, request.AllowUpscaling);
			prepared = sized.Icon is null ? null : WindowsIconOperations.Prepare(sized.Icon);
		}
		catch (InvalidDataException exception)
		{
			return IconTargetResult.Refused(
				kind,
				IconTargetOutcome.Failed,
				$"A source image holds damaged data: {exception.Message}",
				exception: exception
			);
		}

		if (prepared is null)
		{
			return IconTargetResult.Refused(
				kind,
				outcome: IconTargetOutcome.NoImages,
				message: "The source has no square image for any size of the icon.",
				missingSizes: sized.MissingSizes
			);
		}

		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			await writeAsync(prepared, cancellationToken).ConfigureAwait(false);

			return Written(kind, path, sized);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return IconTargetResult.Refused(kind, IconTargetOutcome.Canceled);
		}
		catch (UnrewritableExecutableException exception)
		{
			return IconTargetResult.Refused(kind, IconTargetOutcome.UnsupportedExecutable, exception.Message, exception: exception);
		}
		catch (NotSupportedException exception)
		{
			return IconTargetResult.Refused(kind, IconTargetOutcome.NoResourceSection, exception.Message, exception: exception);
		}
		catch (InvalidDataException exception)
		{
			return IconTargetResult.Refused(kind, IconTargetOutcome.NotAnExecutable, exception.Message, exception: exception);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			return IconTargetResult.Refused(kind, IconTargetOutcome.Failed, exception.Message, exception: exception);
		}
	}

	private static IconTargetResult Written(IconTargetKind kind, string path, IconResizeResult sized)
	{
		return new()
		{
			Kind = kind,
			Outcome = sized.MissingSizes.Count > 0 ? IconTargetOutcome.WrittenWithMissingSizes : IconTargetOutcome.Written,
			WrittenPaths = [Path.GetFullPath(path)],
			MissingSizes = sized.MissingSizes,
			UpscaledSizes = sized.UpscaledSizes,
		};
	}
}
