namespace Nickelony.Toolkit.FileOperations;

/// <summary>What one step of a file operation does.</summary>
public enum FileOperationStepKind
{
	/// <summary>Creates a folder.</summary>
	CreateFolder = 0,

	/// <summary>Creates an empty file.</summary>
	CreateFile = 1,

	/// <summary>Moves or renames a file or a folder.</summary>
	Move = 2,

	/// <summary>Copies a file or a folder.</summary>
	Copy = 3,

	/// <summary>Deletes a file or a folder, for good or into the trash.</summary>
	Delete = 4,

	/// <summary>Puts a file or a folder back from the trash.</summary>
	Restore = 5,
}
