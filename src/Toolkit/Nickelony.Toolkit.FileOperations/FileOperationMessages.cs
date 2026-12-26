using System.Globalization;
using Nickelony.Toolkit.Localization;

namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// The texts that the file operations and the file tree show, which a host replaces to translate them.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned, and a composite format also rejects a string that is no composite format
/// or that names an argument past the ones its call supplies. A text that holds a count is a
/// <see cref="PluralText"/>, whose forms are checked the same way and whose plural rule picks the form. A format formats
/// its numbers and names with the current culture, except the names of a copy, which use the invariant culture. The
/// <see cref="FileOperationService"/> and the <see cref="LocalWritableFileTreeFileSystem"/> take the record at
/// construction, and the labels of the plans are the titles that the undo history shows, so a host that changes the
/// language creates a new service and keeps its undo history.
/// </remarks>
public sealed record FileOperationMessages
{
	private string _blankName = "A name must contain a character other than a space.";
	private string _invalidNameFormat = "\"{0}\" is not a valid name.";
	private string _nulCharacter = "A name cannot contain a NUL character.";
	private string _slashInName = "A name cannot contain a slash.";
	private string _unpairedSurrogate = "A name cannot contain an unpaired surrogate.";
	private string _forbiddenCharacterFormat = "A name cannot contain \"{0}\".";
	private string _controlCharacter = "A name cannot contain a control character.";
	private string _controlCharacterWarning = "This name contains a control character.";
	private string _nameEndsWithDotOrSpace = "A name cannot end with a dot or a space.";
	private string _nameStartsWithSpace = "A name cannot start with a space.";
	private string _reservedDeviceNameFormat = "\"{0}\" is a reserved device name.";
	private string _nameTooLongFormat = "A name is limited to {0} characters.";
	private string _nameTooLongInBytesFormat = "A name is limited to {0} bytes in UTF-8.";
	private string _colonWarning = "The colon of this name shows as a slash in Finder.";
	private string _leadingDotWarning = "A name that starts with a dot hides the item.";
	private string _copyNameFormat = "{0} copy{1}";
	private string _copyNumberedNameFormat = "{0} copy {1}{2}";
	private string _leadingSlash = "A name cannot start with a slash; type a path relative to the folder.";
	private string _nameRequired = "Type a name.";
	private string _alreadyExistsInFolderFormat = "\"{0}\" already exists in this folder.";
	private string _fileCannotHoldFormat = "\"{0}\" is a file, so it cannot hold \"{1}\".";
	private string _rootCannotBeRenamed = "A root cannot be renamed.";
	private string _slashInRename = "A name cannot contain a slash. Move the item to put it in another folder.";
	private string _folderMissingFormat = "The folder \"{0}\" does not exist.";
	private string _copyIntoItselfFormat = "The folder \"{0}\" cannot be copied into itself.";
	private string _moveIntoItselfFormat = "The folder \"{0}\" cannot be moved into itself.";
	private string _operationCanceled = "The operation was canceled.";
	private string _cannotReplaceOtherKindFormat = "\"{0}\" cannot replace an item of another kind.";
	private string _keepsNameInvalidFormat = "\"{0}\" keeps its name: {1}";
	private string _keepsNameTakenFormat = "\"{0}\" keeps its name, because \"{1}\" exists.";
	private string _createLabel = "Create";
	private string _renameLabel = "Rename";
	private string _copyLabel = "Copy";
	private string _moveLabel = "Move";
	private string _createItemLabelFormat = "Create {0}";
	private string _renameItemLabelFormat = "Rename {0}";
	private string _renameToLabelFormat = "Rename {0} to {1}";
	private string _copyItemLabelFormat = "Copy {0}";
	private string _moveItemLabelFormat = "Move {0}";
	private PluralText _copyItemsLabelFormat = new("en", "Copy {0} items") { One = "Copy {0} item" };
	private PluralText _moveItemsLabelFormat = new("en", "Move {0} items") { One = "Move {0} item" };
	private string _deleteItemLabelFormat = "Delete {0}";
	private PluralText _deleteItemsLabelFormat = new("en", "Delete {0} items") { One = "Delete {0} item" };
	private string _undoLabelFormat = "Undo {0}";
	private string _itemGoneFormat = "\"{0}\" is gone.";
	private string _itemHeldFormat = "\"{0}\" is in use by another program, or this program may not change it.";
	private string _alreadyExistsFormat = "\"{0}\" already exists.";
	private string _copyChangedFormat = "\"{0}\" changed after it was copied.";
	private string _goneFromTrashFormat = "\"{0}\" is gone from the trash.";
	private string _folderGoneFormat = "The folder \"{0}\" is gone.";
	private string _operationFailedFormat = "{0} failed.";
	private string _folderNotEmptyFormat = "The folder \"{0}\" is not empty.";
	private string _fileNotEmptyFormat = "The file \"{0}\" is not empty.";
	private string _fileOnlyEmptyInDocumentFormat = "The undo would empty \"{0}\" only in its open document, and the file keeps its text. Close the document, then undo again.";
	private string _folderNotPutBackFormat = "The folder \"{0}\" could not be put back; its content is in \"{1}\".";
	private string _sourceNotRemovedFormat = "The folder \"{0}\" was copied to \"{1}\", but the original could not be removed: {2}";
	private string _folderHoldsLinkFormat = "The folder \"{0}\" holds the link \"{1}\", which does not move to another volume.";
	private string _dropIntoItself = "A folder cannot be dropped into itself.";
	private string _dropIntoSameFolder = "The items are in this folder already.";
	private string _copyHintFormat = "Copy {0} to {1}";
	private string _moveHintFormat = "Move {0} to {1}";
	private PluralText _itemCountFormat = new("en", "{0} items") { One = "{0} item" };
	private string _operationIncomplete = "The operation did not complete.";
	private string _transferPartial = "Some items were not transferred.";

	/// <summary>The English texts.</summary>
	public static FileOperationMessages Default { get; } = new();

	/// <summary>
	/// The reason for a name that is empty or only white space; defaults to <c>A name must contain a character other than
	/// a space.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string BlankName
	{
		get => _blankName;
		init => _blankName = value ?? throw new ArgumentNullException(nameof(BlankName));
	}

	/// <summary>
	/// The composite format of the reason for the names <c>.</c> and <c>..</c>; defaults to <c>"{0}" is not a valid
	/// name.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name.</remarks>
	public string InvalidNameFormat
	{
		get => _invalidNameFormat;
		init => _invalidNameFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(InvalidNameFormat)), nameof(InvalidNameFormat), 1);
	}

	/// <summary>
	/// The reason for a name with a NUL character; defaults to <c>A name cannot contain a NUL character.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NulCharacter
	{
		get => _nulCharacter;
		init => _nulCharacter = value ?? throw new ArgumentNullException(nameof(NulCharacter));
	}

	/// <summary>The reason for a name with a slash; defaults to <c>A name cannot contain a slash.</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SlashInName
	{
		get => _slashInName;
		init => _slashInName = value ?? throw new ArgumentNullException(nameof(SlashInName));
	}

	/// <summary>
	/// The reason for a name with an unpaired UTF-16 surrogate; defaults to <c>A name cannot contain an unpaired
	/// surrogate.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UnpairedSurrogate
	{
		get => _unpairedSurrogate;
		init => _unpairedSurrogate = value ?? throw new ArgumentNullException(nameof(UnpairedSurrogate));
	}

	/// <summary>
	/// The composite format of the reason for a name with a character that Windows forbids; defaults to <c>A name cannot
	/// contain "{0}".</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the character.</remarks>
	public string ForbiddenCharacterFormat
	{
		get => _forbiddenCharacterFormat;
		init => _forbiddenCharacterFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(ForbiddenCharacterFormat)), nameof(ForbiddenCharacterFormat), 1);
	}

	/// <summary>
	/// The reason for a name with a control character where the style forbids it; defaults to <c>A name cannot contain a
	/// control character.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ControlCharacter
	{
		get => _controlCharacter;
		init => _controlCharacter = value ?? throw new ArgumentNullException(nameof(ControlCharacter));
	}

	/// <summary>
	/// The warning for a name with a control character where the style allows it; defaults to <c>This name contains a
	/// control character.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ControlCharacterWarning
	{
		get => _controlCharacterWarning;
		init => _controlCharacterWarning = value ?? throw new ArgumentNullException(nameof(ControlCharacterWarning));
	}

	/// <summary>
	/// The reason for a name that ends with a dot or a space on Windows; defaults to <c>A name cannot end with a dot or a
	/// space.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NameEndsWithDotOrSpace
	{
		get => _nameEndsWithDotOrSpace;
		init => _nameEndsWithDotOrSpace = value ?? throw new ArgumentNullException(nameof(NameEndsWithDotOrSpace));
	}

	/// <summary>
	/// The reason for a name that starts with a space on Windows; defaults to <c>A name cannot start with a space.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NameStartsWithSpace
	{
		get => _nameStartsWithSpace;
		init => _nameStartsWithSpace = value ?? throw new ArgumentNullException(nameof(NameStartsWithSpace));
	}

	/// <summary>
	/// The composite format of the reason for a name that Windows reserves for a device; defaults to <c>"{0}" is a
	/// reserved device name.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name.</remarks>
	public string ReservedDeviceNameFormat
	{
		get => _reservedDeviceNameFormat;
		init => _reservedDeviceNameFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(ReservedDeviceNameFormat)), nameof(ReservedDeviceNameFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason for a name past the length limit in characters; defaults to <c>A name is limited
	/// to {0} characters.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the limit.</remarks>
	public string NameTooLongFormat
	{
		get => _nameTooLongFormat;
		init => _nameTooLongFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(NameTooLongFormat)), nameof(NameTooLongFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason for a name past the length limit in UTF-8 bytes; defaults to <c>A name is
	/// limited to {0} bytes in UTF-8.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the limit.</remarks>
	public string NameTooLongInBytesFormat
	{
		get => _nameTooLongInBytesFormat;
		init => _nameTooLongInBytesFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(NameTooLongInBytesFormat)), nameof(NameTooLongInBytesFormat), 1);
	}

	/// <summary>
	/// The warning for a name with a colon on macOS; defaults to <c>The colon of this name shows as a slash in
	/// Finder.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ColonWarning
	{
		get => _colonWarning;
		init => _colonWarning = value ?? throw new ArgumentNullException(nameof(ColonWarning));
	}

	/// <summary>
	/// The warning for a name that starts with a dot on macOS and Linux; defaults to <c>A name that starts with a dot
	/// hides the item.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string LeadingDotWarning
	{
		get => _leadingDotWarning;
		init => _leadingDotWarning = value ?? throw new ArgumentNullException(nameof(LeadingDotWarning));
	}

	/// <summary>
	/// The composite format of the name of the first copy of an item, which a file manager shows; defaults to <c>{0}
	/// copy{1}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the name without its extension, and <c>{1}</c> is the extension with its dot, or empty.
	/// </remarks>
	public string CopyNameFormat
	{
		get => _copyNameFormat;
		init => _copyNameFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(CopyNameFormat)), nameof(CopyNameFormat), 2);
	}

	/// <summary>The composite format of the name of a later copy of an item; defaults to <c>{0} copy {1}{2}</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the name without its extension, <c>{1}</c> is the number of the copy, starting at 2, and <c>{2}</c>
	/// is the extension with its dot, or empty.
	/// </remarks>
	public string CopyNumberedNameFormat
	{
		get => _copyNumberedNameFormat;
		init => _copyNumberedNameFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(CopyNumberedNameFormat)), nameof(CopyNumberedNameFormat), 3);
	}

	/// <summary>
	/// The reason for a name to create that starts with a slash; defaults to <c>A name cannot start with a slash; type a
	/// path relative to the folder.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string LeadingSlash
	{
		get => _leadingSlash;
		init => _leadingSlash = value ?? throw new ArgumentNullException(nameof(LeadingSlash));
	}

	/// <summary>The reason for a name to create that holds no segment; defaults to <c>Type a name.</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NameRequired
	{
		get => _nameRequired;
		init => _nameRequired = value ?? throw new ArgumentNullException(nameof(NameRequired));
	}

	/// <summary>
	/// The composite format of the reason for a name that the folder already holds; defaults to <c>"{0}" already exists in
	/// this folder.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name.</remarks>
	public string AlreadyExistsInFolderFormat
	{
		get => _alreadyExistsInFolderFormat;
		init => _alreadyExistsInFolderFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(AlreadyExistsInFolderFormat)), nameof(AlreadyExistsInFolderFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason for a path that goes through a file; defaults to <c>"{0}" is a file, so it
	/// cannot hold "{1}".</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the file, and <c>{1}</c> is the segment below it.</remarks>
	public string FileCannotHoldFormat
	{
		get => _fileCannotHoldFormat;
		init => _fileCannotHoldFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(FileCannotHoldFormat)), nameof(FileCannotHoldFormat), 2);
	}

	/// <summary>The reason for the rename of a root; defaults to <c>A root cannot be renamed.</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string RootCannotBeRenamed
	{
		get => _rootCannotBeRenamed;
		init => _rootCannotBeRenamed = value ?? throw new ArgumentNullException(nameof(RootCannotBeRenamed));
	}

	/// <summary>
	/// The reason for a rename whose new name holds a slash; defaults to <c>A name cannot contain a slash. Move the item
	/// to put it in another folder.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SlashInRename
	{
		get => _slashInRename;
		init => _slashInRename = value ?? throw new ArgumentNullException(nameof(SlashInRename));
	}

	/// <summary>
	/// The composite format of the reason for a move or copy into a folder that does not exist; defaults to <c>The folder
	/// "{0}" does not exist.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string FolderMissingFormat
	{
		get => _folderMissingFormat;
		init => _folderMissingFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(FolderMissingFormat)), nameof(FolderMissingFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason for the copy of a folder into itself; defaults to <c>The folder "{0}" cannot be
	/// copied into itself.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string CopyIntoItselfFormat
	{
		get => _copyIntoItselfFormat;
		init => _copyIntoItselfFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(CopyIntoItselfFormat)), nameof(CopyIntoItselfFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason for the move of a folder into itself; defaults to <c>The folder "{0}" cannot be
	/// moved into itself.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string MoveIntoItselfFormat
	{
		get => _moveIntoItselfFormat;
		init => _moveIntoItselfFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(MoveIntoItselfFormat)), nameof(MoveIntoItselfFormat), 1);
	}

	/// <summary>
	/// The reason for an operation that the caller or a conflict answer canceled; defaults to <c>The operation was
	/// canceled.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string OperationCanceled
	{
		get => _operationCanceled;
		init => _operationCanceled = value ?? throw new ArgumentNullException(nameof(OperationCanceled));
	}

	/// <summary>
	/// The composite format of the reason for a file that would replace a folder or the other way round; defaults to
	/// <c>"{0}" cannot replace an item of another kind.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name.</remarks>
	public string CannotReplaceOtherKindFormat
	{
		get => _cannotReplaceOtherKindFormat;
		init => _cannotReplaceOtherKindFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(CannotReplaceOtherKindFormat)), nameof(CannotReplaceOtherKindFormat), 1);
	}

	/// <summary>
	/// The composite format of the warning for a nested file whose new name is invalid; defaults to <c>"{0}" keeps its
	/// name: {1}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the nested file, and <c>{1}</c> is the reason that the new name is invalid.</remarks>
	public string KeepsNameInvalidFormat
	{
		get => _keepsNameInvalidFormat;
		init => _keepsNameInvalidFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(KeepsNameInvalidFormat)), nameof(KeepsNameInvalidFormat), 2);
	}

	/// <summary>
	/// The composite format of the warning for a nested file whose new name is taken; defaults to <c>"{0}" keeps its name,
	/// because "{1}" exists.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the nested file, and <c>{1}</c> is the new name.</remarks>
	public string KeepsNameTakenFormat
	{
		get => _keepsNameTakenFormat;
		init => _keepsNameTakenFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(KeepsNameTakenFormat)), nameof(KeepsNameTakenFormat), 2);
	}

	/// <summary>The label of a refused plan to create an item; defaults to <c>Create</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CreateLabel
	{
		get => _createLabel;
		init => _createLabel = value ?? throw new ArgumentNullException(nameof(CreateLabel));
	}

	/// <summary>The label of a refused plan to rename an item; defaults to <c>Rename</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string RenameLabel
	{
		get => _renameLabel;
		init => _renameLabel = value ?? throw new ArgumentNullException(nameof(RenameLabel));
	}

	/// <summary>The label of a refused plan to copy items; defaults to <c>Copy</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CopyLabel
	{
		get => _copyLabel;
		init => _copyLabel = value ?? throw new ArgumentNullException(nameof(CopyLabel));
	}

	/// <summary>The label of a refused plan to move items; defaults to <c>Move</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MoveLabel
	{
		get => _moveLabel;
		init => _moveLabel = value ?? throw new ArgumentNullException(nameof(MoveLabel));
	}

	/// <summary>The composite format of the label of a plan to create an item; defaults to <c>Create {0}</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string CreateItemLabelFormat
	{
		get => _createItemLabelFormat;
		init => _createItemLabelFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(CreateItemLabelFormat)), nameof(CreateItemLabelFormat), 1);
	}

	/// <summary>
	/// The composite format of the label of a rename that changes nothing; defaults to <c>Rename {0}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string RenameItemLabelFormat
	{
		get => _renameItemLabelFormat;
		init => _renameItemLabelFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(RenameItemLabelFormat)), nameof(RenameItemLabelFormat), 1);
	}

	/// <summary>The composite format of the label of a rename; defaults to <c>Rename {0} to {1}</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the old name, and <c>{1}</c> is the new name.</remarks>
	public string RenameToLabelFormat
	{
		get => _renameToLabelFormat;
		init => _renameToLabelFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(RenameToLabelFormat)), nameof(RenameToLabelFormat), 2);
	}

	/// <summary>The composite format of the label of the copy of one item; defaults to <c>Copy {0}</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string CopyItemLabelFormat
	{
		get => _copyItemLabelFormat;
		init => _copyItemLabelFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(CopyItemLabelFormat)), nameof(CopyItemLabelFormat), 1);
	}

	/// <summary>The composite format of the label of the move of one item; defaults to <c>Move {0}</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string MoveItemLabelFormat
	{
		get => _moveItemLabelFormat;
		init => _moveItemLabelFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(MoveItemLabelFormat)), nameof(MoveItemLabelFormat), 1);
	}

	/// <summary>
	/// The plural forms of the label of the copy of several items; defaults to <c>Copy {0} items</c>, and
	/// <c>Copy {0} item</c> for one.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A form of the assigned value is no composite format string, or it names an argument past the ones its call
	/// supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the number of items, which picks the form.</remarks>
	public PluralText CopyItemsLabelFormat
	{
		get => _copyItemsLabelFormat;
		init => _copyItemsLabelFormat = CompositeFormatValidation.ValidatePlural(value ?? throw new ArgumentNullException(nameof(CopyItemsLabelFormat)), nameof(CopyItemsLabelFormat), 1);
	}

	/// <summary>
	/// The plural forms of the label of the move of several items; defaults to <c>Move {0} items</c>, and
	/// <c>Move {0} item</c> for one.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A form of the assigned value is no composite format string, or it names an argument past the ones its call
	/// supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the number of items, which picks the form.</remarks>
	public PluralText MoveItemsLabelFormat
	{
		get => _moveItemsLabelFormat;
		init => _moveItemsLabelFormat = CompositeFormatValidation.ValidatePlural(value ?? throw new ArgumentNullException(nameof(MoveItemsLabelFormat)), nameof(MoveItemsLabelFormat), 1);
	}

	/// <summary>The composite format of the label of the delete of one item; defaults to <c>Delete {0}</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string DeleteItemLabelFormat
	{
		get => _deleteItemLabelFormat;
		init => _deleteItemLabelFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(DeleteItemLabelFormat)), nameof(DeleteItemLabelFormat), 1);
	}

	/// <summary>
	/// The plural forms of the label of the delete of several items; defaults to <c>Delete {0} items</c>, and
	/// <c>Delete {0} item</c> for one.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A form of the assigned value is no composite format string, or it names an argument past the ones its call
	/// supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the number of items, which picks the form.</remarks>
	public PluralText DeleteItemsLabelFormat
	{
		get => _deleteItemsLabelFormat;
		init => _deleteItemsLabelFormat = CompositeFormatValidation.ValidatePlural(value ?? throw new ArgumentNullException(nameof(DeleteItemsLabelFormat)), nameof(DeleteItemsLabelFormat), 1);
	}

	/// <summary>
	/// The composite format of the label of the plan that undoes an operation; defaults to <c>Undo {0}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the label of the operation.</remarks>
	public string UndoLabelFormat
	{
		get => _undoLabelFormat;
		init => _undoLabelFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(UndoLabelFormat)), nameof(UndoLabelFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason that an undo finds an item missing; defaults to <c>"{0}" is gone.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string ItemGoneFormat
	{
		get => _itemGoneFormat;
		init => _itemGoneFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(ItemGoneFormat)), nameof(ItemGoneFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason why an undo or a redo that would move or delete an item waits; defaults to
	/// <c>"{0}" is in use by another program, or this program may not change it.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the item, which can be one below the folder that moves.</remarks>
	public string ItemHeldFormat
	{
		get => _itemHeldFormat;
		init => _itemHeldFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(ItemHeldFormat)), nameof(ItemHeldFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason that an undo or a copy finds an item in the way; defaults to <c>"{0}" already
	/// exists.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the item, or its path where a file system reports it.</remarks>
	public string AlreadyExistsFormat
	{
		get => _alreadyExistsFormat;
		init => _alreadyExistsFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(AlreadyExistsFormat)), nameof(AlreadyExistsFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason that the undo of a copy is blocked by an edit of the copy; defaults to <c>"{0}"
	/// changed after it was copied.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the copy.</remarks>
	public string CopyChangedFormat
	{
		get => _copyChangedFormat;
		init => _copyChangedFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(CopyChangedFormat)), nameof(CopyChangedFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason that an undo finds an item lost from the trash; defaults to <c>"{0}" is gone
	/// from the trash.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string GoneFromTrashFormat
	{
		get => _goneFromTrashFormat;
		init => _goneFromTrashFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(GoneFromTrashFormat)), nameof(GoneFromTrashFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason that an undo finds the folder of an item missing; defaults to <c>The folder
	/// "{0}" is gone.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string FolderGoneFormat
	{
		get => _folderGoneFormat;
		init => _folderGoneFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(FolderGoneFormat)), nameof(FolderGoneFormat), 1);
	}

	/// <summary>
	/// The composite format of the reason for an undo or a redo that failed without a message; defaults to <c>{0}
	/// failed.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the label of the operation.</remarks>
	public string OperationFailedFormat
	{
		get => _operationFailedFormat;
		init => _operationFailedFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(OperationFailedFormat)), nameof(OperationFailedFormat), 1);
	}

	/// <summary>
	/// The composite format of the failure of a delete that may remove only an empty folder; defaults to <c>The folder
	/// "{0}" is not empty.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the path of the folder.</remarks>
	public string FolderNotEmptyFormat
	{
		get => _folderNotEmptyFormat;
		init => _folderNotEmptyFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(FolderNotEmptyFormat)), nameof(FolderNotEmptyFormat), 1);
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
	/// The composite format of the reason that the undo of a creation is blocked while an earlier part of the same undo empties
	/// the file in an open document and does not save it; defaults to <c>The undo would empty "{0}" only in its open document,
	/// and the file keeps its text. Close the document, then undo again.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the name of the file.</remarks>
	public string FileOnlyEmptyInDocumentFormat
	{
		get => _fileOnlyEmptyInDocumentFormat;
		init => _fileOnlyEmptyInDocumentFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(FileOnlyEmptyInDocumentFormat)), nameof(FileOnlyEmptyInDocumentFormat), 1);
	}

	/// <summary>
	/// The composite format of the failure of a replacing copy that could not restore the old folder; defaults to <c>The
	/// folder "{0}" could not be put back; its content is in "{1}".</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the path of the folder, and <c>{1}</c> is the path that holds its old content.</remarks>
	public string FolderNotPutBackFormat
	{
		get => _folderNotPutBackFormat;
		init => _folderNotPutBackFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(FolderNotPutBackFormat)), nameof(FolderNotPutBackFormat), 2);
	}

	/// <summary>
	/// The composite format of the failure of a move to another volume that could not remove the original; defaults to
	/// <c>The folder "{0}" was copied to "{1}", but the original could not be removed: {2}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the source folder, <c>{1}</c> is the copy, and <c>{2}</c> is the message of the system.
	/// </remarks>
	public string SourceNotRemovedFormat
	{
		get => _sourceNotRemovedFormat;
		init => _sourceNotRemovedFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(SourceNotRemovedFormat)), nameof(SourceNotRemovedFormat), 3);
	}

	/// <summary>
	/// The composite format of the failure of a move to another volume of a folder with a link; defaults to <c>The folder
	/// "{0}" holds the link "{1}", which does not move to another volume.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the path of the folder, and <c>{1}</c> is the path of the link.</remarks>
	public string FolderHoldsLinkFormat
	{
		get => _folderHoldsLinkFormat;
		init => _folderHoldsLinkFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(FolderHoldsLinkFormat)), nameof(FolderHoldsLinkFormat), 2);
	}

	/// <summary>
	/// The reason that a file tree refuses the drop of a folder into itself; defaults to <c>A folder cannot be dropped
	/// into itself.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string DropIntoItself
	{
		get => _dropIntoItself;
		init => _dropIntoItself = value ?? throw new ArgumentNullException(nameof(DropIntoItself));
	}

	/// <summary>
	/// The reason that a file tree refuses the move of items into the folder that holds them; defaults to <c>The items are
	/// in this folder already.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string DropIntoSameFolder
	{
		get => _dropIntoSameFolder;
		init => _dropIntoSameFolder = value ?? throw new ArgumentNullException(nameof(DropIntoSameFolder));
	}

	/// <summary>
	/// The composite format of the hint over a folder that a drop would copy into; defaults to <c>Copy {0} to {1}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the item, or the number of items as <see cref="ItemCountFormat"/> words it, and <c>{1}</c> is the
	/// folder.
	/// </remarks>
	public string CopyHintFormat
	{
		get => _copyHintFormat;
		init => _copyHintFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(CopyHintFormat)), nameof(CopyHintFormat), 2);
	}

	/// <summary>
	/// The composite format of the hint over a folder that a drop would move into; defaults to <c>Move {0} to {1}</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the item, or the number of items as <see cref="ItemCountFormat"/> words it, and <c>{1}</c> is the
	/// folder.
	/// </remarks>
	public string MoveHintFormat
	{
		get => _moveHintFormat;
		init => _moveHintFormat = CompositeFormatValidation.Validate(value ?? throw new ArgumentNullException(nameof(MoveHintFormat)), nameof(MoveHintFormat), 2);
	}

	/// <summary>
	/// The plural forms of the count of dropped items in a hint; defaults to <c>{0} items</c>, and <c>{0} item</c> for
	/// one.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A form of the assigned value is no composite format string, or it names an argument past the ones its call
	/// supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the number of items, which picks the form.</remarks>
	public PluralText ItemCountFormat
	{
		get => _itemCountFormat;
		init => _itemCountFormat = CompositeFormatValidation.ValidatePlural(value ?? throw new ArgumentNullException(nameof(ItemCountFormat)), nameof(ItemCountFormat), 1);
	}

	/// <summary>
	/// The reason that a file tree shows for an operation that gave no message; defaults to <c>The operation did not
	/// complete.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string OperationIncomplete
	{
		get => _operationIncomplete;
		init => _operationIncomplete = value ?? throw new ArgumentNullException(nameof(OperationIncomplete));
	}

	/// <summary>
	/// The reason that a file tree shows for a drop that moved only some items; defaults to <c>Some items were not
	/// transferred.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string TransferPartial
	{
		get => _transferPartial;
		init => _transferPartial = value ?? throw new ArgumentNullException(nameof(TransferPartial));
	}

	/// <summary>Formats a text with the current culture, as a message reads to the user.</summary>
	internal static string Format(string format, params object[] arguments) => string.Format(CultureInfo.CurrentCulture, format, arguments);
}
