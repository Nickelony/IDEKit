namespace Nickelony.Toolkit.FileAssociation;

/// <summary>
/// Writes the association below <c>HKEY_CURRENT_USER\Software\Classes</c>: the extension names a programmatic identifier, and the identifier
/// holds the description, the icon and the command that opens a file.
/// </summary>
internal sealed class WindowsFileAssociationPlatform(IFileClassStore registry) : IFileAssociationPlatform
{
	private const string OpenCommandPath = @"shell\open\command";
	private const string IconPath = "DefaultIcon";

	public bool CanApplyAtRunTime => true;

	public FileAssociationResult Set(FileAssociationRequest request)
	{
		string identifier = request.ResolveIdentifier();
		string command = $"\"{request.OpenWith}\" \"%1\"";
		string icon = request.IconPath is { } iconPath ? $"\"{iconPath}\"" : $"\"{request.OpenWith}\",0";
		string commandPath = $@"{identifier}\{OpenCommandPath}";
		string iconKey = $@"{identifier}\{IconPath}";

		try
		{
			string? choice = registry.GetUserChoice(request.Extension);

			bool inEffect =
				(choice is null || string.Equals(choice, identifier, StringComparison.OrdinalIgnoreCase))
				&& registry.GetValue(request.Extension, string.Empty) == identifier
				&& registry.GetValue(identifier, string.Empty) == request.Description
				&& registry.GetValue(iconKey, string.Empty) == icon
				&& registry.GetValue(commandPath, string.Empty) == command;

			if (inEffect)
				return new FileAssociationResult(FileAssociationOutcome.Unchanged);

			registry.SetValue(commandPath, string.Empty, command);
			registry.SetValue(iconKey, string.Empty, icon);
			registry.SetValue(identifier, string.Empty, request.Description);
			registry.SetValue(request.Extension, string.Empty, identifier);

			registry.DeleteUserChoice(request.Extension);
			registry.NotifyAssociationChanged();

			return new FileAssociationResult(FileAssociationOutcome.Applied);
		}
		catch (Exception exception) when (IsRegistryFailure(exception))
		{
			return new FileAssociationResult(FileAssociationOutcome.Failed, exception.Message);
		}
	}

	public FileAssociationResult Clear(string extension)
	{
		try
		{
			string? identifier = registry.GetValue(extension, string.Empty);

			bool removed = registry.DeleteTree(extension);

			if (!string.IsNullOrEmpty(identifier))
				removed |= registry.DeleteTree(identifier);

			removed |= registry.DeleteUserChoice(extension);

			if (!removed)
				return new FileAssociationResult(FileAssociationOutcome.Unchanged);

			registry.NotifyAssociationChanged();

			return new FileAssociationResult(FileAssociationOutcome.Applied);
		}
		catch (Exception exception) when (IsRegistryFailure(exception))
		{
			return new FileAssociationResult(FileAssociationOutcome.Failed, exception.Message);
		}
	}

	public string? GetAssociatedExecutable(string extension)
	{
		string? identifier = registry.GetUserChoice(extension);

		if (string.IsNullOrEmpty(identifier))
			identifier = registry.GetValue(extension, string.Empty);

		if (string.IsNullOrEmpty(identifier))
			return null;

		return registry.GetValue($@"{identifier}\{OpenCommandPath}", string.Empty) is { Length: > 0 } command ? ExecutableCommandLine.ExtractExecutable(command) : null;
	}

	private static bool IsRegistryFailure(Exception exception) =>
		exception is UnauthorizedAccessException or System.Security.SecurityException or IOException;
}
