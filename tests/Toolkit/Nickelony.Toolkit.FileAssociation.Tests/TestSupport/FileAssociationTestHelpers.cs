namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>
/// Builds the requests and the paths the suites share, with paths that are fully qualified on every platform.
/// </summary>
internal static class FileAssociationTestHelpers
{
	internal static string Executable => Path.Combine(Path.GetTempPath(), "apps", "Tomb Editor.exe");

	internal static string Icon => Path.Combine(Path.GetTempPath(), "apps", "te_file.ico");

	internal static FileAssociationRequest Request(
		string extension = ".prj2",
		string? executable = null,
		string description = "TombEditor Project File",
		bool withIcon = true,
		bool replaceUserChoice = false
	)
	{
		return new()
		{
			Extension = extension,
			ExecutablePath = executable ?? Executable,
			Description = description,
			IconPath = withIcon ? Icon : null,
			ReplaceUserChoice = replaceUserChoice,
		};
	}
}
