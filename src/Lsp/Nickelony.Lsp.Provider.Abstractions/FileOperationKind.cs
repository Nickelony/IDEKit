namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Classifies a file operation that a host performs and a language server may want to hear about.</summary>
public enum FileOperationKind
{
	/// <summary>A file or folder is created.</summary>
	Create = 1,

	/// <summary>A file or folder is renamed or moved.</summary>
	Rename = 2,

	/// <summary>A file or folder is deleted.</summary>
	Delete = 3,
}
