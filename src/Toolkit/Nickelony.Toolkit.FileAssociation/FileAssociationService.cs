using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.FileAssociation;

/// <summary>
/// Associates file extensions with an application for the current user, on the operating system the host runs on.
/// </summary>
/// <remarks>
/// <para>
/// Windows writes the association below <c>HKEY_CURRENT_USER</c>
/// and tells the shell, so no administrator rights are needed. Linux writes a desktop entry and a MIME
/// type below the user's data folder and registers them with <c>update-mime-database</c> and <c>xdg-mime</c>.
/// macOS has no run-time association: the application declares
/// its document types in the <c>Info.plist</c> of its bundle, so <see cref="Set"/> and <see cref="Clear"/>
/// write nothing and return <see cref="FileAssociationOutcome.DeclaredAtBuildTime"/>. A host checks
/// <see cref="CanApplyAtRunTime"/> to hide the control that asks for an association, and renders the plist entries
/// with <see cref="InfoPlistDocumentTypeBuilder"/> at build time.
/// </para>
/// <para>
/// The service blocks while it writes or runs a tool, and reports a refusal in the result and never as an exception.
/// On Windows a call reads or writes the registry and takes milliseconds. On Linux, <see cref="Set"/> and
/// <see cref="Clear"/> run <c>update-mime-database</c>, <c>update-desktop-database</c> and <c>xdg-mime</c>, and
/// <see cref="GetAssociatedExecutablePath"/> and <see cref="IsAssociatedWith"/> run <c>xdg-mime</c>; each tool is
/// bounded at 20 seconds, plus the grace periods of the process runner, so a host calls the service off the UI thread.
/// </para>
/// </remarks>
public sealed class FileAssociationService
{
	private readonly IFileAssociationPlatform _platform;
	private readonly Func<string, string?> _findOnPath;

	/// <summary>Creates a service for the operating system the host runs on.</summary>
	public FileAssociationService()
		: this(CreatePlatform()) { }

	internal FileAssociationService(IFileAssociationPlatform platform)
		: this(platform, AssociatedProgramMatcher.FindOnPath) { }

	internal FileAssociationService(IFileAssociationPlatform platform, Func<string, string?> findOnPath)
	{
		_platform = platform;
		_findOnPath = findOnPath;
	}

	/// <summary>
	/// Whether <see cref="Set"/> and <see cref="Clear"/> change the operating system while the application runs,
	/// which is so on Windows and Linux.
	/// </summary>
	public bool CanApplyAtRunTime => _platform.CanApplyAtRunTime;

	/// <summary>
	/// Registers the association of an extension with an executable for the current user; on Windows a choice the
	/// user made in the settings stays unless <see cref="FileAssociationRequest.ReplaceUserChoice"/> is set.
	/// </summary>
	/// <param name="request">What to associate.</param>
	/// <returns>
	/// The result; a refusal of the operating system is in it and is not thrown. On Windows, a choice that the user
	/// made in the settings stays unless <see cref="FileAssociationRequest.ReplaceUserChoice"/> is set,
	/// and the outcome is then <see cref="FileAssociationOutcome.OverriddenByUserChoice"/>.
	/// </returns>
	public FileAssociationResult Set(FileAssociationRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		return _platform.Set(request);
	}

	/// <summary>
	/// Removes the association that this application registered for an extension, and leaves the registration
	/// of every other program alone.
	/// </summary>
	/// <param name="extension">The extension with its leading dot, such as <c>.prj2</c>.</param>
	/// <param name="executablePath">The full path of the executable that <see cref="Set"/> registered.</param>
	/// <param name="identifier">
	/// The <see cref="FileAssociationRequest.Identifier"/> that <see cref="Set"/> used,
	/// or <see langword="null"/> when the request left it unset.
	/// </param>
	/// <returns>
	/// The result; <see cref="FileAssociationOutcome.Unchanged"/> when this application has no association
	/// for the extension.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="extension"/> is not a valid extension,
	/// <paramref name="executablePath"/> is not a fully qualified path,
	/// or <paramref name="identifier"/> is not a valid identifier.
	/// </exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The identifier resolves as <see cref="Set"/> resolves it, so the same three values name the same association.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Windows resets the default of the extension only when it names the identifier,
	/// deletes only the identifier's own registration, and leaves a choice that names another program.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Windows acts only when the open command of the identifier names <paramref name="executablePath"/>.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Two copies of one executable name resolve the same identifier, so the copy that called <see cref="Set"/>
	/// last owns it, and a <c>Clear</c> for the other copy changes nothing.
	/// </description>
	/// </item>
	/// <item>
	/// <description>Linux deletes only the desktop entry and the MIME package that carry the identifier.</description>
	/// </item>
	/// <item>
	/// <description>
	/// Two extensions that <see cref="Set"/> registered with one explicit identifier share that registration
	/// on both platforms, so clearing one removes it for the other too. Give each extension its own identifier to clear
	/// them apart.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public FileAssociationResult Clear(string extension, string executablePath, string? identifier = null)
	{
		ArgumentNullException.ThrowIfNull(extension);
		ArgumentNullException.ThrowIfNull(executablePath);

		return _platform.Clear(extension, executablePath, FileAssociationRequest.ResolveIdentifier(executablePath, extension, identifier));
	}

	/// <summary>Finds the program that opens files of an extension.</summary>
	/// <param name="extension">The extension with its leading dot.</param>
	/// <returns>
	/// The program of the registered open command as written, with environment variables expanded, or
	/// <see langword="null"/> when none is associated, the registration cannot be read, or the platform cannot tell, as
	/// macOS cannot.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="extension"/> is not a valid extension.</exception>
	/// <remarks>
	/// The value is a full path when the command writes one, and it can be a bare file name, as the <c>Exec</c> key of a
	/// Linux desktop entry often holds. <see cref="IsAssociatedWith"/> compares it with an executable.
	/// </remarks>
	public string? GetAssociatedExecutablePath(string extension)
	{
		ArgumentNullException.ThrowIfNull(extension);

		FileAssociationRequest.ValidateExtension(extension, nameof(extension));
		return _platform.GetAssociatedExecutablePath(extension);
	}

	/// <summary>Tells whether a particular executable opens files of an extension.</summary>
	/// <param name="extension">The extension with its leading dot.</param>
	/// <param name="executablePath">The path of the executable, compared by full path.</param>
	/// <returns><see langword="true"/> when the associated executable is <paramref name="executablePath"/>.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="extension"/> is not a valid extension, or <paramref name="executablePath"/> is blank.
	/// </exception>
	/// <remarks>
	/// An associated program that the open command writes as a bare file name, such as <c>code</c>, is looked up in the
	/// folders of <c>PATH</c> first and compared by full path. When <c>PATH</c> does not hold it, the file names are
	/// compared. The answer never depends on the working directory of the host.
	/// </remarks>
	public bool IsAssociatedWith(string extension, string executablePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

		if (GetAssociatedExecutablePath(extension) is not { } associated)
			return false;

		StringComparison comparison =
			OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

		return AssociatedProgramMatcher.Matches(associated, executablePath, _findOnPath, comparison);
	}

	private static IFileAssociationPlatform CreatePlatform()
	{
		if (OperatingSystem.IsWindows())
			return new WindowsFileAssociationPlatform(new UserFileClassStore());

		if (OperatingSystem.IsMacOS())
			return new MacOSFileAssociationPlatform();

		if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
			return new LinuxFileAssociationPlatform(LinuxFileAssociationPlatform.DefaultDataHome(), new ProcessRunner());

		return new UnsupportedFileAssociationPlatform();
	}
}
