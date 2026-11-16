namespace Nickelony.Toolkit.FileAssociation;

/// <summary>
/// The part of the Windows registry that file associations live in, so the association logic runs against a stand-in
/// on any platform.
/// </summary>
/// <remarks>
/// A path is relative to <c>Software\Classes</c>. Reads see the merged view of the user and the machine,
/// where the user wins, and writes and deletes touch the user's hive alone.
/// </remarks>
internal interface IFileClassStore
{
	/// <summary>Reads a string value; an empty name reads the default value of the key.</summary>
	string? GetValue(string path, string name);

	void SetValue(string path, string name, string value);

	/// <summary>
	/// Deletes a value from the user's hive, and the key too when that leaves it with no value and no subkey;
	/// an empty name deletes the default value.
	/// </summary>
	/// <returns><see langword="true"/> when the value existed.</returns>
	bool DeleteValue(string path, string name);

	/// <summary>Deletes a key with everything below it from the user's hive.</summary>
	/// <returns><see langword="true"/> when the key existed.</returns>
	bool DeleteTree(string path);

	/// <summary>
	/// Reads the programmatic identifier that the user chose in the shell for an extension, or <see langword="null"/>.
	/// </summary>
	string? GetUserChoice(string extension);

	/// <summary>
	/// Deletes the choice of the shell for an extension so that the association written to the classes key
	/// takes effect.
	/// </summary>
	/// <returns><see langword="true"/> when a choice existed.</returns>
	bool DeleteUserChoice(string extension);

	/// <summary>Tells the shell that associations changed, so open windows redraw their icons.</summary>
	void NotifyAssociationChanged();
}
