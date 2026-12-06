using System.Text;
using System.Xml.Linq;
using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.FileAssociation;

/// <summary>
/// Writes a desktop entry and a MIME type below the user's data folder,
/// registers both with <c>update-mime-database</c>, and makes the entry the default application of the type
/// with <c>xdg-mime</c>.
/// </summary>
/// <remarks>
/// The MIME type is <c>application/x-{identifier}</c> with one glob for the extension.
/// The desktop entry carries <c>NoDisplay=true</c>, which keeps it out of the application menu. The default application
/// is recorded in <c>mimeapps.list</c> by <c>xdg-mime</c>; clearing an association removes the two files that carry
/// its identifier and leaves that line, which names a type that the clear deleted.
/// </remarks>
internal sealed class LinuxFileAssociationPlatform : IFileAssociationPlatform
{
	private const string XdgMime = "xdg-mime";
	private const string UpdateMimeDatabase = "update-mime-database";
	private const string UpdateDesktopDatabase = "update-desktop-database";
	private const string MimeNamespace = "http://www.freedesktop.org/standards/shared-mime-info";

	private static readonly TimeSpan s_toolTimeout = TimeSpan.FromSeconds(20);

	private readonly string _applicationsFolder;
	private readonly string _mimeFolder;
	private readonly string _packagesFolder;

	private readonly IReadOnlyList<string> _systemApplicationFolders;
	private readonly IProcessRunner _runner;

	internal LinuxFileAssociationPlatform(string dataHome, IProcessRunner runner, IReadOnlyList<string>? systemDataDirectories = null)
	{
		_applicationsFolder = Path.Combine(dataHome, "applications");
		_mimeFolder = Path.Combine(dataHome, "mime");
		_packagesFolder = Path.Combine(_mimeFolder, "packages");
		_runner = runner;

		_systemApplicationFolders =
		[
			.. (systemDataDirectories ?? DefaultSystemDataDirectories()).Select(directory => Path.Combine(directory, "applications")),
		];
	}

	public bool CanApplyAtRunTime => true;

	/// <summary>The user data folder of the XDG base directory specification.</summary>
	internal static string DefaultDataHome()
	{
		return Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } configured && Path.IsPathRooted(configured)
			? configured
			: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
	}

	public FileAssociationResult Set(FileAssociationRequest request)
	{
		string identifier = request.ResolveIdentifier();
		string desktopId = $"{identifier}.desktop";
		string mimeType = MimeTypeOf(identifier);
		string desktopPath = Path.Combine(_applicationsFolder, desktopId);
		string packagePath = Path.Combine(_packagesFolder, $"{identifier}.xml");
		string desktopEntry = BuildDesktopEntry(request, mimeType);
		string package = BuildMimePackage(request, mimeType);

		try
		{
			bool filesChanged = WriteIfDifferent(desktopPath, desktopEntry) | WriteIfDifferent(packagePath, package);

			if (filesChanged && Run(UpdateMimeDatabase, [_mimeFolder]) is { Succeeded: false } mimeFailure)
				return Failed(UpdateMimeDatabase, mimeFailure);

			if (filesChanged)
				_ = Run(UpdateDesktopDatabase, [_applicationsFolder]);

			ProcessRunResult current = Run(XdgMime, ["query", "default", mimeType]);

			if (!filesChanged && current.Succeeded && current.StandardOutput?.Trim() == desktopId)
				return new FileAssociationResult(FileAssociationOutcome.Unchanged);

			ProcessRunResult assigned = Run(XdgMime, ["default", desktopId, mimeType]);

			return assigned.Succeeded ? new FileAssociationResult(FileAssociationOutcome.Applied) : Failed(XdgMime, assigned);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new FileAssociationResult(FileAssociationOutcome.Failed, exception.Message) { Exception = exception };
		}
	}

	public FileAssociationResult Clear(string extension, string executablePath, string identifier)
	{
		string packagePath = Path.Combine(_packagesFolder, $"{identifier}.xml");
		string desktopPath = Path.Combine(_applicationsFolder, $"{identifier}.desktop");

		try
		{
			// Another program's package may declare the same glob, so only the files that carry this identifier are ours.
			bool removed = DeleteIfExists(packagePath) | DeleteIfExists(desktopPath);

			if (!removed)
				return new FileAssociationResult(FileAssociationOutcome.Unchanged);

			ProcessRunResult mime = Run(UpdateMimeDatabase, [_mimeFolder]);

			_ = Run(UpdateDesktopDatabase, [_applicationsFolder]);

			return mime.Succeeded ? new FileAssociationResult(FileAssociationOutcome.Applied) : Failed(UpdateMimeDatabase, mime);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new FileAssociationResult(FileAssociationOutcome.Failed, exception.Message) { Exception = exception };
		}
	}

	public string? GetAssociatedExecutablePath(string extension)
	{
		string probeFolder = Path.Combine(Path.GetTempPath(), $"nickelony-association-{Guid.NewGuid():N}");

		try
		{
			Directory.CreateDirectory(probeFolder);
			string probe = Path.Combine(probeFolder, $"probe{extension}");
			File.WriteAllBytes(probe, []);
			ProcessRunResult type = Run(XdgMime, ["query", "filetype", probe]);

			if (!type.Succeeded || type.StandardOutput?.Trim() is not { Length: > 0 } mimeType)
				return null;

			ProcessRunResult application = Run(XdgMime, ["query", "default", mimeType]);

			if (!application.Succeeded || application.StandardOutput?.Trim() is not { Length: > 0 } desktopId)
				return null;

			return FindDesktopEntry(desktopId) is { } entry ? ReadExecutable(entry) : null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
		finally
		{
			DeleteIfPossible(probeFolder);
		}
	}

	/// <summary>
	/// Quotes a program for the <c>Exec</c> key as the desktop entry specification requires,
	/// and doubles its percent signs.
	/// </summary>
	internal static string QuoteExec(string program)
	{
		StringBuilder builder = new StringBuilder(program.Length + 2).Append('"');

		foreach (char character in program)
		{
			if (character is '"' or '`' or '$' or '\\')
				builder.Append('\\');

			builder.Append(character);

			if (character == '%')
				builder.Append('%');
		}

		return builder.Append('"').ToString();
	}

	private static string MimeTypeOf(string identifier) => $"application/x-{identifier.ToLowerInvariant()}";

	/// <summary>
	/// Escapes a value of a desktop entry key: a backslash, and the characters that would end the line.
	/// </summary>
	internal static string EscapeValue(string value)
	{
		return value
			.Replace("\\", "\\\\", StringComparison.Ordinal)
			.Replace("\n", "\\n", StringComparison.Ordinal)
			.Replace("\r", "\\r", StringComparison.Ordinal)
			.Replace("\t", "\\t", StringComparison.Ordinal);
	}

	private static string BuildDesktopEntry(FileAssociationRequest request, string mimeType)
	{
		StringBuilder builder = new StringBuilder()
			.Append("[Desktop Entry]\n")
			.Append("Type=Application\n")
			.Append("Name=")
			.Append(EscapeValue(Path.GetFileNameWithoutExtension(request.ExecutablePath)))
			.Append('\n')
			.Append("Exec=")
			.Append(EscapeValue(QuoteExec(request.ExecutablePath)))
			.Append(" %f\n")
			.Append("MimeType=")
			.Append(mimeType)
			.Append(";\n")
			.Append("NoDisplay=true\n")
			.Append("Terminal=false\n");

		if (request.IconName is { } iconName)
			builder.Append("Icon=").Append(iconName).Append('\n');
		else if (request.IconPath is { } iconPath)
			builder.Append("Icon=").Append(EscapeValue(iconPath)).Append('\n');

		return builder.ToString();
	}

	private static string BuildMimePackage(FileAssociationRequest request, string mimeType)
	{
		XNamespace ns = MimeNamespace;

		var document = new XElement(
			ns + "mime-info",

			new XElement(
				ns + "mime-type",
				new XAttribute("type", mimeType),
				new XElement(ns + "comment", request.Description),
				new XElement(ns + "glob", new XAttribute("pattern", $"*{request.Extension}"))
			)
		);

		return $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n{document}\n";
	}

	private static string[] DefaultSystemDataDirectories()
	{
		return Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } configured
			? [.. configured.Split(':', StringSplitOptions.RemoveEmptyEntries)]
			: ["/usr/local/share", "/usr/share"];
	}

	private static bool DeleteIfExists(string path)
	{
		if (!File.Exists(path))
			return false;

		File.Delete(path);

		return true;
	}

	private static bool WriteIfDifferent(string path, string content)
	{
		if (File.Exists(path) && File.ReadAllText(path) == content)
			return false;

		if (Path.GetDirectoryName(path) is { } directory)
			_ = Directory.CreateDirectory(directory);

		File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

		return true;
	}

	private static string? ReadExecutable(string desktopEntryPath)
	{
		bool inEntry = false;

		foreach (string line in File.ReadLines(desktopEntryPath))
		{
			string trimmed = line.Trim();

			if (trimmed.StartsWith('['))
				inEntry = trimmed == "[Desktop Entry]";
			else if (inEntry && trimmed.StartsWith("Exec=", StringComparison.Ordinal))
				return ReadProgram(trimmed["Exec=".Length..].Replace("\\\\", "\\", StringComparison.Ordinal));
		}

		return null;
	}

	/// <summary>
	/// Takes the program out of an unescaped <c>Exec</c> value, where a quoted program escapes <c>"</c>, <c>`</c>,
	/// <c>$</c> and <c>\</c>.
	/// </summary>
	private static string? ReadProgram(string exec)
	{
		string text = exec.TrimStart();
		var program = new StringBuilder();

		if (text.StartsWith('"'))
		{
			for (int i = 1; i < text.Length && text[i] != '"'; i++)
			{
				if (text[i] == '\\' && i + 1 < text.Length)
					i++;

				program.Append(text[i]);
			}
		}
		else
		{
			program.Append(text.Split(' ', 2)[0]);
		}

		return program.Length == 0 ? null : program.ToString();
	}

	private static void DeleteIfPossible(string folderPath)
	{
		try
		{
			Directory.Delete(folderPath, recursive: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The probe lives in the temporary folder, which the system cleans.
		}
	}

	private static FileAssociationResult Failed(string tool, ProcessRunResult run)
	{
		if (run.Exception is { } exception)
			return new FileAssociationResult(FileAssociationOutcome.Failed, $"{tool} could not start: {exception.Message}") { Exception = exception };

		string detail = $"{tool} ended with {run.Outcome}";

		if (run.ExitCode is { } code)
			detail += $" and exit code {code}";

		if (!string.IsNullOrWhiteSpace(run.StandardError))
			detail += $": {run.StandardError.Trim()}";

		return new FileAssociationResult(FileAssociationOutcome.Failed, detail);
	}

	private string? FindDesktopEntry(string desktopId)
	{
		foreach (string directory in (string[])[_applicationsFolder, .. _systemApplicationFolders])
		{
			string candidate = Path.Combine(directory, desktopId);

			if (File.Exists(candidate))
				return candidate;
		}

		return null;
	}

	private ProcessRunResult Run(string tool, IReadOnlyList<string> arguments)
	{
		return _runner.Run(
			new ProcessRunRequest
			{
				FileName = tool,
				ArgumentList = arguments,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true,
				CloseStandardInput = true,
				Timeout = s_toolTimeout,
			}
		);
	}
}
