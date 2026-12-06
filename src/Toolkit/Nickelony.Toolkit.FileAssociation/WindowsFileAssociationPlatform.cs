namespace Nickelony.Toolkit.FileAssociation;

/// <summary>
/// Writes the association below <c>HKEY_CURRENT_USER\Software\Classes</c>: the extension names
/// a programmatic identifier, and the identifier holds the description, the icon and the command that opens a file.
/// </summary>
internal sealed class WindowsFileAssociationPlatform(IFileClassStore registry) : IFileAssociationPlatform
{
	private const string OpenCommandPath = @"shell\open\command";
	private const string IconPath = "DefaultIcon";

	public bool CanApplyAtRunTime => true;

	public FileAssociationResult Set(FileAssociationRequest request)
	{
		string identifier = request.ResolveIdentifier();
		string command = $"\"{request.ExecutablePath}\" \"%1\"";
		string icon = request.IconPath is { } iconPath ? $"\"{iconPath}\"" : $"\"{request.ExecutablePath}\",0";
		string commandPath = $@"{identifier}\{OpenCommandPath}";
		string iconKey = $@"{identifier}\{IconPath}";

		try
		{
			string? choice = registry.GetUserChoice(request.Extension);
			bool choiceNamesOther = choice is not null && !string.Equals(choice, identifier, StringComparison.OrdinalIgnoreCase);

			bool registered =
				registry.GetValue(request.Extension, string.Empty) == identifier
				&& registry.GetValue(identifier, string.Empty) == request.Description
				&& registry.GetValue(iconKey, string.Empty) == icon
				&& registry.GetValue(commandPath, string.Empty) == command;

			if (registered && !choiceNamesOther)
				return new FileAssociationResult(FileAssociationOutcome.Unchanged);

			if (registered && !request.ReplaceUserChoice)
				return UserChoiceWins(choice);

			if (!registered)
			{
				registry.SetValue(commandPath, string.Empty, command);
				registry.SetValue(iconKey, string.Empty, icon);
				registry.SetValue(identifier, string.Empty, request.Description);
				registry.SetValue(request.Extension, string.Empty, identifier);
			}

			// The choice of the user overrides every registration, so the association takes effect only once the choice goes.
			bool replaceChoice = choiceNamesOther && request.ReplaceUserChoice;

			if (replaceChoice)
				registry.DeleteUserChoice(request.Extension);

			registry.NotifyAssociationChanged();

			return choiceNamesOther && !replaceChoice ? UserChoiceWins(choice) : new FileAssociationResult(FileAssociationOutcome.Applied);
		}
		catch (Exception exception) when (IsRegistryFailure(exception))
		{
			return new FileAssociationResult(FileAssociationOutcome.Failed, exception.Message) { Exception = exception };
		}
	}

	public FileAssociationResult Clear(string extension, string executablePath, string identifier)
	{
		try
		{
			// Another copy of the executable, such as a portable one, resolves the same identifier and registers its own command.
			if (!OpensWith(identifier, executablePath))
				return new FileAssociationResult(FileAssociationOutcome.Unchanged);

			bool removed = false;

			// The default of the extension may name another program's identifier, which this application never registered.
			if (string.Equals(registry.GetValue(extension, string.Empty), identifier, StringComparison.OrdinalIgnoreCase))
				removed |= registry.DeleteValue(extension, string.Empty);

			removed |= registry.DeleteTree(identifier);

			// A choice that names the association removed here would point at nothing, and a choice that names another program is the user's.
			if (string.Equals(registry.GetUserChoice(extension), identifier, StringComparison.OrdinalIgnoreCase))
				removed |= registry.DeleteUserChoice(extension);

			if (!removed)
				return new FileAssociationResult(FileAssociationOutcome.Unchanged);

			registry.NotifyAssociationChanged();

			return new FileAssociationResult(FileAssociationOutcome.Applied);
		}
		catch (Exception exception) when (IsRegistryFailure(exception))
		{
			return new FileAssociationResult(FileAssociationOutcome.Failed, exception.Message) { Exception = exception };
		}
	}

	public string? GetAssociatedExecutablePath(string extension)
	{
		try
		{
			string? identifier = registry.GetUserChoice(extension);

			if (string.IsNullOrEmpty(identifier))
				identifier = registry.GetValue(extension, string.Empty);

			if (string.IsNullOrEmpty(identifier))
				return null;

			return registry.GetValue($@"{identifier}\{OpenCommandPath}", string.Empty) is { Length: > 0 } command
				? ExecutableCommandLine.ExtractExecutable(command)
				: null;
		}
		catch (Exception exception) when (IsRegistryFailure(exception))
		{
			// A registry that cannot be read holds no association for this caller, as a key that is not there does.
			return null;
		}
	}

	// The association is registered, and the choice of the user names the program that wins, which the message says.
	private static FileAssociationResult UserChoiceWins(string? choice)
	{
		return new FileAssociationResult(
			FileAssociationOutcome.OverriddenByUserChoice,
			$"The user chose another program ('{choice}') in the Windows settings, and that choice wins."
		)
		{
			UserChoiceIdentifier = choice,
		};
	}

	// Whether the registration of an identifier opens files with the executable, which is how this application tells its own from another's.
	private bool OpensWith(string identifier, string executablePath)
	{
		if (registry.GetValue($@"{identifier}\{OpenCommandPath}", string.Empty) is not { } command)
			return false;

		return ExecutableCommandLine.ExtractExecutable(command) is { } executable
			&& string.Equals(executable, executablePath, StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsRegistryFailure(Exception exception) =>
		exception is UnauthorizedAccessException or System.Security.SecurityException or IOException;
}
