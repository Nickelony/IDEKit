using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// Makes the icons that a writer produced show up for the current user, by the way each operating system learns
/// of new icons.
/// </summary>
/// <remarks>
/// <para>
/// Linux copies a staged theme tree into the icon folder of the user and runs <c>gtk-update-icon-cache</c>.
/// Windows tells the shell that icons changed, so it drops the icons it cached. macOS touches the bundle,
/// so Finder reads its icon again.
/// </para>
/// <para>
/// Each operation answers <see cref="IconInstallOutcome.Unsupported"/> on another operating system,
/// and an installation is optional: the writers of the icon targets work without it.
/// </para>
/// </remarks>
public sealed class IconInstaller
{
	private readonly XdgRoots _roots;
	private readonly IProcessRunner _runner;
	private readonly IconInstallPrimitives _primitives;

	/// <summary>Creates an installer for the operating system and the user the host runs as.</summary>
	public IconInstaller()
		: this(
			XdgRoots.FromEnvironment(Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
			new ProcessRunner(),
			IconInstallPrimitives.ForThisMachine()
		) { }

	internal IconInstaller(XdgRoots roots, IProcessRunner runner, IconInstallPrimitives primitives)
	{
		_roots = roots;
		_runner = runner;
		_primitives = primitives;
	}

	/// <summary>
	/// Copies a staged icon theme into the icon folder of the current user and refreshes the icon cache, on Linux.
	/// </summary>
	/// <param name="stagingPrefixFolderPath">
	/// The prefix that holds <c>share/icons</c>, as <see cref="IconThemeWriter"/> writes it.
	/// </param>
	/// <param name="themeName">The theme folder to copy; the default is <c>hicolor</c>.</param>
	/// <param name="cancellationToken">A token that can cancel the installation.</param>
	/// <returns>
	/// The outcome and the files copied. The cache refresh runs when <c>gtk-update-icon-cache</c> is installed,
	/// and a missing tool or a failed refresh is a note in <see cref="IconInstallResult.Message"/> and no failure,
	/// because a desktop reads the folder again on its own.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="stagingPrefixFolderPath"/> is blank, or <paramref name="themeName"/> is not a plain folder name.
	/// </exception>
	public async Task<IconInstallResult> InstallLinuxThemeAsync(
		string stagingPrefixFolderPath,
		string themeName = "hicolor",
		CancellationToken cancellationToken = default
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(stagingPrefixFolderPath);
		ArgumentException.ThrowIfNullOrWhiteSpace(themeName);

		if (themeName.Any(c => c is '/' or '\\' || char.IsControl(c)) || themeName.StartsWith('.'))
			throw new ArgumentException("A theme name is a plain folder name.", nameof(themeName));

		if (!_primitives.IsLinux())
			return new IconInstallResult { Outcome = IconInstallOutcome.Unsupported, Message = "The icon theme folders belong to Linux." };

		string source = Path.Combine(path1: stagingPrefixFolderPath, path2: "share", path3: "icons", path4: themeName);

		if (!Directory.Exists(source))
			return new IconInstallResult { Outcome = IconInstallOutcome.NothingToInstall, Message = $"The folder '{source}' does not exist." };

		string target = Path.Combine(_roots.DataHome, "icons", themeName);
		List<string> copied = [];

		try
		{
			foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
			{
				string destination = Path.Combine(target, Path.GetRelativePath(source, file));

				await TargetFileWriter
					.WriteAsync(destination, await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false), cancellationToken)
					.ConfigureAwait(false);

				copied.Add(destination);
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new IconInstallResult { Outcome = IconInstallOutcome.Canceled, CopiedPaths = copied };
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new IconInstallResult
			{
				Outcome = IconInstallOutcome.Failed,
				CopiedPaths = copied,
				Message = exception.Message,
				Exception = exception,
			};
		}

		return new IconInstallResult
		{
			Outcome = IconInstallOutcome.Installed,
			CopiedPaths = copied,
			Message = RefreshIconCache(target),
		};
	}

	/// <summary>Tells the Windows shell that icons changed, so it drops the icons it cached for files.</summary>
	/// <returns>The outcome; it is <see cref="IconInstallOutcome.Unsupported"/> on another operating system.</returns>
	public IconInstallResult NotifyWindowsShell()
	{
		if (!_primitives.IsWindows())
			return new IconInstallResult { Outcome = IconInstallOutcome.Unsupported, Message = "The shell notification belongs to Windows." };

		_primitives.NotifyShell();

		return new IconInstallResult { Outcome = IconInstallOutcome.Installed };
	}

	/// <summary>
	/// Sets the modification time of a macOS application bundle to now, so Finder reads its icon again.
	/// </summary>
	/// <param name="bundlePath">The path of the <c>.app</c> folder.</param>
	/// <returns>The outcome; it is <see cref="IconInstallOutcome.Unsupported"/> on another operating system.</returns>
	/// <exception cref="ArgumentException"><paramref name="bundlePath"/> is blank.</exception>
	public IconInstallResult TouchMacOSBundle(string bundlePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(bundlePath);

		if (!_primitives.IsMacOS())
			return new IconInstallResult { Outcome = IconInstallOutcome.Unsupported, Message = "Finder belongs to macOS." };

		if (!Directory.Exists(bundlePath))
			return new IconInstallResult { Outcome = IconInstallOutcome.NothingToInstall, Message = $"The folder '{bundlePath}' does not exist." };

		try
		{
			Directory.SetLastWriteTimeUtc(bundlePath, _primitives.GetUtcNow());
			return new IconInstallResult { Outcome = IconInstallOutcome.Installed };
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new IconInstallResult { Outcome = IconInstallOutcome.Failed, Message = exception.Message, Exception = exception };
		}
	}

	/// <summary>Runs <c>gtk-update-icon-cache</c> on the theme folder.</summary>
	/// <returns>A note when the tool is missing or fails; otherwise, <see langword="null"/>.</returns>
	private string? RefreshIconCache(string themeFolder)
	{
		ProcessRunResult run = DesktopToolRunner.Run(_runner, "gtk-update-icon-cache", "-f", "-t", themeFolder);

		if (run.Succeeded)
			return null;

		return run.Exception is not null
			? "gtk-update-icon-cache is not installed, so the icon cache was not refreshed."
			: $"gtk-update-icon-cache ended with {run.Outcome}, so the icon cache was not refreshed.";
	}
}
