using Nickelony.Toolkit.Localization;

namespace Nickelony.CodeKit.Documents.Views.FileOperations;

/// <summary>
/// The texts that the document file system and the participant report, which a host replaces to translate them.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned, and a composite format also rejects a string that is no composite format
/// or that names an argument past the ones its call supplies. A format formats its numbers and names with the current culture. The inner file system of
/// <see cref="DocumentWritableFileTreeFileSystem"/> reports its own failures in its own words, so a host that translates
/// passes a <c>LocalWritableFileTreeFileSystem</c> built with its file operation messages. The file system takes the
/// record at construction, so a host that changes the language creates it again.
/// </remarks>
public sealed record DocumentFileOperationMessages
{
	private string _moveFailedFormat = "\"{0}\" was not moved: {1}.";
	private string _moveReplacesDocumentFormat = "\"{0}\" was not moved: a document shows \"{1}\" or an item below it, which the move would replace.";
	private string _moveLeaseFormat = "\"{0}\" was not moved: a view below it could not acquire its lease for the move.";
	private string _deleteFailedFormat = "\"{0}\" was not deleted: {1}.";
	private string _deleteChangedFormat = "\"{0}\" was not deleted: it changed in the meantime.";
	private string _deleteUnpublishedFormat = "\"{0}\" was not deleted: a view of it holds edits that it has not published.";
	private string _deleteFolderUnpublishedFormat = "\"{0}\" was not deleted: a view below it holds edits that it has not published.";
	private string _fileNotEmptyFormat = "The file \"{0}\" is not empty.";
	private string _unsavedFormat = "\"{0}\" has unsaved changes.";
	private PluralText _unsavedOthersFormat = new("en", "\"{1}\" and {0} more documents have unsaved changes.")
	{
		One = "\"{1}\" and {0} more document have unsaved changes.",
	};
	private string _noReasonFormat = "The operation did not complete ({0})";

	/// <summary>The English texts.</summary>
	public static DocumentFileOperationMessages Default { get; } = new();

	/// <summary>
	/// The composite format of the failure of a move that the store refused; defaults to <c>"{0}" was not moved: {1}.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the name of the item, and <c>{1}</c> is the reason of the store, or <see cref="NoReasonFormat"/> when it
	/// gave none.
	/// </remarks>
	public string MoveFailedFormat
	{
		get => _moveFailedFormat;
		init => _moveFailedFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(MoveFailedFormat)), nameof(MoveFailedFormat), 2);
	}

	/// <summary>
	/// The composite format of the failure of a replacing move over an item that a document shows; defaults to <c>"{0}"
	/// was not moved: a document shows "{1}" or an item below it, which the move would replace.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the name of the moved item, and <c>{1}</c> is the name of the item it would replace.
	/// </remarks>
	public string MoveReplacesDocumentFormat
	{
		get => _moveReplacesDocumentFormat;
		init => _moveReplacesDocumentFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(MoveReplacesDocumentFormat)), nameof(MoveReplacesDocumentFormat), 2);
	}

	/// <summary>
	/// The composite format of the failure of a move of a folder whose views could not all acquire their lease; defaults to
	/// <c>"{0}" was not moved: a view below it could not acquire its lease for the move.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string MoveLeaseFormat
	{
		get => _moveLeaseFormat;
		init => _moveLeaseFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(MoveLeaseFormat)), nameof(MoveLeaseFormat), 1);
	}

	/// <summary>
	/// The composite format of the failure of a delete that the store refused; defaults to <c>"{0}" was not deleted:
	/// {1}.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the name of the item, and <c>{1}</c> is the reason of the store, or <see cref="NoReasonFormat"/> when it
	/// gave none.
	/// </remarks>
	public string DeleteFailedFormat
	{
		get => _deleteFailedFormat;
		init => _deleteFailedFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(DeleteFailedFormat)), nameof(DeleteFailedFormat), 2);
	}

	/// <summary>
	/// The composite format of the failure of a delete whose file, or a file below whose folder, changed after the delete
	/// was asked for; defaults to <c>"{0}" was not deleted: it changed in the meantime.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string DeleteChangedFormat
	{
		get => _deleteChangedFormat;
		init => _deleteChangedFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(DeleteChangedFormat)), nameof(DeleteChangedFormat), 1);
	}

	/// <summary>
	/// The composite format of the failure of the delete of a file whose view holds unpublished edits; defaults to
	/// <c>"{0}" was not deleted: a view of it holds edits that it has not published.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the file.</remarks>
	public string DeleteUnpublishedFormat
	{
		get => _deleteUnpublishedFormat;
		init => _deleteUnpublishedFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(DeleteUnpublishedFormat)), nameof(DeleteUnpublishedFormat), 1);
	}

	/// <summary>
	/// The composite format of the failure of the delete of a folder with a view that holds unpublished edits; defaults to
	/// <c>"{0}" was not deleted: a view below it holds edits that it has not published.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string DeleteFolderUnpublishedFormat
	{
		get => _deleteFolderUnpublishedFormat;
		init => _deleteFolderUnpublishedFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(DeleteFolderUnpublishedFormat)), nameof(DeleteFolderUnpublishedFormat), 1);
	}

	/// <summary>
	/// The composite format of the failure of a delete that may remove only an empty file; defaults to <c>The file "{0}"
	/// is not empty.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the path of the file.</remarks>
	public string FileNotEmptyFormat
	{
		get => _fileNotEmptyFormat;
		init => _fileNotEmptyFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(FileNotEmptyFormat)), nameof(FileNotEmptyFormat), 1);
	}

	/// <summary>
	/// The composite format of the refusal of a delete that would lose the changes of one document; defaults to <c>"{0}"
	/// has unsaved changes.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the document.</remarks>
	public string UnsavedFormat
	{
		get => _unsavedFormat;
		init => _unsavedFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(UnsavedFormat)), nameof(UnsavedFormat), 1);
	}

	/// <summary>
	/// The plural forms of the refusal of a delete that would lose the changes of several documents; defaults to
	/// <c>"{1}" and {0} more documents have unsaved changes.</c>, and <c>"{1}" and {0} more document have unsaved
	/// changes.</c> for one.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A form of the assigned value is no composite format string, or it names an argument past the ones its call
	/// supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the number of the other documents, which picks the form, and <c>{1}</c> is the name of the first
	/// document.
	/// </remarks>
	public PluralText UnsavedOthersFormat
	{
		get => _unsavedOthersFormat;
		init => _unsavedOthersFormat = CompositeFormatValidation.ValidatePlural(value ?? throw new ArgumentNullException(nameof(UnsavedOthersFormat)), nameof(UnsavedOthersFormat), 2);
	}

	/// <summary>
	/// The composite format of the reason that a failure of a move or a delete reports when the store gave none; defaults to
	/// <c>The operation did not complete ({0})</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, names an argument past the ones its call supplies, or uses a format
	/// specifier that the name of an outcome rejects, such as <c>{0:N0}</c>.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the English name of the outcome that the store reported, such as <c>DestinationExists</c>, which a
	/// translation may leave out.
	/// </remarks>
	public string NoReasonFormat
	{
		get => _noReasonFormat;
		init => _noReasonFormat = CompositeFormatValidation.ValidateWithSamples(value ?? throw new ArgumentNullException(nameof(NoReasonFormat)), nameof(NoReasonFormat), DocumentDeleteOutcome.Deleted);
	}
}
