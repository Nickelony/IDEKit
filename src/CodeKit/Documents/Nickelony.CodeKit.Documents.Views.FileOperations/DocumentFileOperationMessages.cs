using System.Globalization;

namespace Nickelony.CodeKit.Documents.Views.FileOperations;

/// <summary>
/// The texts that the document file system and the participant report, which a host replaces to translate them.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned, and a composite format also rejects a string that is no format. A format
/// formats its numbers and names with the current culture.
/// </remarks>
public sealed record DocumentFileOperationMessages
{
	private string _moveFailedFormat = "\"{0}\" was not moved: {1}.";
	private string _moveReplacesDocumentFormat = "\"{0}\" was not moved: a document shows \"{1}\" or an item below it, which the move would replace.";
	private string _moveLeaseFormat = "\"{0}\" was not moved: a view below it could not enter its lease for the move.";
	private string _deleteFailedFormat = "\"{0}\" was not deleted: {1}.";
	private string _deleteUnpublishedFormat = "\"{0}\" was not deleted: a view of it holds edits that it has not published.";
	private string _deleteFolderUnpublishedFormat = "\"{0}\" was not deleted: a view below it holds edits that it has not published.";
	private string _fileNotEmptyFormat = "The file \"{0}\" is not empty.";
	private string _unsavedFormat = "\"{0}\" has unsaved changes.";
	private string _unsavedManyFormat = "\"{0}\" and {1} more documents have unsaved changes.";

	/// <summary>The English texts.</summary>
	public static DocumentFileOperationMessages Default { get; } = new();

	/// <summary>
	/// The composite format of the failure of a move that the store refused; the default is ""{0}" was not moved: {1}.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the name of the item, and <c>{1}</c> is the reason of the store, or the name of its outcome when it
	/// gave none.
	/// </remarks>
	public string MoveFailedFormat
	{
		get => _moveFailedFormat;
		init => _moveFailedFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(MoveFailedFormat)), nameof(MoveFailedFormat));
	}

	/// <summary>
	/// The composite format of the failure of a replacing move over an item that a document shows; the default is ""{0}"
	/// was not moved: a document shows "{1}" or an item below it, which the move would replace.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the name of the moved item, and <c>{1}</c> is the name of the item it would replace.
	/// </remarks>
	public string MoveReplacesDocumentFormat
	{
		get => _moveReplacesDocumentFormat;
		init => _moveReplacesDocumentFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(MoveReplacesDocumentFormat)), nameof(MoveReplacesDocumentFormat));
	}

	/// <summary>
	/// The composite format of the failure of a move of a folder whose views could not all enter their lease; the default
	/// is ""{0}" was not moved: a view below it could not enter its lease for the move.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string MoveLeaseFormat
	{
		get => _moveLeaseFormat;
		init => _moveLeaseFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(MoveLeaseFormat)), nameof(MoveLeaseFormat));
	}

	/// <summary>
	/// The composite format of the failure of a delete that the store refused; the default is ""{0}" was not deleted:
	/// {1}.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the name of the item, and <c>{1}</c> is the reason of the store, or the name of its outcome when it
	/// gave none.
	/// </remarks>
	public string DeleteFailedFormat
	{
		get => _deleteFailedFormat;
		init => _deleteFailedFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(DeleteFailedFormat)), nameof(DeleteFailedFormat));
	}

	/// <summary>
	/// The composite format of the failure of the delete of a file whose view holds unpublished edits; the default is
	/// ""{0}" was not deleted: a view of it holds edits that it has not published.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the file.</remarks>
	public string DeleteUnpublishedFormat
	{
		get => _deleteUnpublishedFormat;
		init => _deleteUnpublishedFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(DeleteUnpublishedFormat)), nameof(DeleteUnpublishedFormat));
	}

	/// <summary>
	/// The composite format of the failure of the delete of a folder with a view that holds unpublished edits; the default
	/// is ""{0}" was not deleted: a view below it holds edits that it has not published.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string DeleteFolderUnpublishedFormat
	{
		get => _deleteFolderUnpublishedFormat;
		init => _deleteFolderUnpublishedFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(DeleteFolderUnpublishedFormat)), nameof(DeleteFolderUnpublishedFormat));
	}

	/// <summary>
	/// The composite format of the failure of a delete that may remove only an empty file; the default is "The file "{0}"
	/// is not empty.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the path of the file.</remarks>
	public string FileNotEmptyFormat
	{
		get => _fileNotEmptyFormat;
		init => _fileNotEmptyFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(FileNotEmptyFormat)), nameof(FileNotEmptyFormat));
	}

	/// <summary>
	/// The composite format of the refusal of a delete that would lose the changes of one document; the default is ""{0}"
	/// has unsaved changes.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the document.</remarks>
	public string UnsavedFormat
	{
		get => _unsavedFormat;
		init => _unsavedFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(UnsavedFormat)), nameof(UnsavedFormat));
	}

	/// <summary>
	/// The composite format of the refusal of a delete that would lose the changes of several documents; the default is
	/// ""{0}" and {1} more documents have unsaved changes.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the first document, and <c>{1}</c> is the number of the others.</remarks>
	public string UnsavedManyFormat
	{
		get => _unsavedManyFormat;
		init => _unsavedManyFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(UnsavedManyFormat)), nameof(UnsavedManyFormat));
	}

	private static string RequireFormat(string value, string propertyName)
	{
		try
		{
			_ = string.Format(CultureInfo.InvariantCulture, value, 0L, 0L, 0L);
		}
		catch (FormatException exception)
		{
			throw new ArgumentException("The text is no composite format string.", propertyName, exception);
		}

		return value;
	}
}
