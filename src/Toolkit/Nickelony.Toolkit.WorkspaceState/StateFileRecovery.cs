namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Names the recovery copy of a state file, which keeps the new content when the staged file could not be moved onto the file.</summary>
/// <remarks>
/// <para>
/// A publish that replaces a state file can remove the old file and then fail to move the staged file onto the freed name. The staged file
/// holds the only copy of the new content, so the store moves it beside the state file under the recovery name, and a read that finds the state file
/// missing reads the recovery file instead. The next save therefore starts from the entries that the recovery file holds, and a save that publishes
/// the state file removes the recovery file.
/// </para>
/// <para>
/// The name is the file name plus a fixed suffix, because every process and every version that opens the folder must agree
/// on it without a shared configuration, and a temporary name would be invisible to them. A host cannot name a state file with the suffix.
/// </para>
/// </remarks>
internal static class StateFileRecovery
{
	/// <summary>The suffix that the recovery file of a state file carries.</summary>
	internal const string Suffix = ".recovered";

	/// <summary>Returns the path of the recovery file of a state file.</summary>
	/// <param name="filePath">The normalized path of the state file.</param>
	internal static string PathOf(string filePath) => filePath + Suffix;

	/// <summary>Determines whether a file name is the name of a recovery file, which a host cannot use for a state file.</summary>
	/// <param name="fileName">The name of a file in the state folder.</param>
	internal static bool IsRecoveryName(string fileName) => fileName.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase);
}
