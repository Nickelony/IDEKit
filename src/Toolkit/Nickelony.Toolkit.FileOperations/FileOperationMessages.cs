using System.Globalization;

namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// The texts that the file operations and the file tree show, which a host replaces to translate them.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned, and a composite format also rejects a string that is no format. A format
/// formats its numbers and names with the current culture, except the names of a copy, which use the invariant culture.
/// The labels of the plans are the titles that the undo history shows, so a host that changes the language assigns the
/// record before it plans.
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
	private string _copyItemsLabelFormat = "Copy {0} items";
	private string _moveItemsLabelFormat = "Move {0} items";
	private string _deleteItemLabelFormat = "Delete {0}";
	private string _deleteItemsLabelFormat = "Delete {0} items";
	private string _undoLabelFormat = "Undo {0}";
	private string _itemGoneFormat = "\"{0}\" is gone.";
	private string _alreadyExistsFormat = "\"{0}\" already exists.";
	private string _copyUnverifiableFormat = "\"{0}\" cannot be checked for changes since it was copied.";
	private string _copyChangedFormat = "\"{0}\" changed after it was copied.";
	private string _goneFromTrashFormat = "\"{0}\" is gone from the trash.";
	private string _folderGoneFormat = "The folder \"{0}\" is gone.";
	private string _operationFailedFormat = "{0} failed.";
	private string _folderNotEmptyFormat = "The folder \"{0}\" is not empty.";
	private string _fileNotEmptyFormat = "The file \"{0}\" is not empty.";
	private string _folderNotPutBackFormat = "The folder \"{0}\" could not be put back; its content is in \"{1}\".";
	private string _sourceNotRemovedFormat = "The folder \"{0}\" was copied to \"{1}\", but the original could not be removed: {2}";
	private string _folderHoldsLinkFormat = "The folder \"{0}\" holds the link \"{1}\", which does not move to another volume.";
	private string _dropIntoItself = "A folder cannot be dropped into itself.";
	private string _dropIntoSameFolder = "The items are in this folder already.";
	private string _copyHintFormat = "Copy {0} to {1}";
	private string _moveHintFormat = "Move {0} to {1}";
	private string _itemCountFormat = "{0} items";
	private string _operationIncomplete = "The operation did not complete.";
	private string _transferPartial = "Some items were not transferred.";

	/// <summary>The English texts.</summary>
	public static FileOperationMessages Default { get; } = new();

	/// <summary>
	/// The reason for a name that is empty or only white space; the default is "A name must contain a character other than
	/// a space.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string BlankName
	{
		get => _blankName;
		init => _blankName = value ?? throw new ArgumentNullException(nameof(BlankName));
	}

	/// <summary>
	/// The composite format of the reason for the names <c>.</c> and <c>..</c>; the default is ""{0}" is not a valid
	/// name.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name.</remarks>
	public string InvalidNameFormat
	{
		get => _invalidNameFormat;
		init => _invalidNameFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(InvalidNameFormat)), nameof(InvalidNameFormat));
	}

	/// <summary>
	/// The reason for a name with a NUL character; the default is "A name cannot contain a NUL character.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NulCharacter
	{
		get => _nulCharacter;
		init => _nulCharacter = value ?? throw new ArgumentNullException(nameof(NulCharacter));
	}

	/// <summary>The reason for a name with a slash; the default is "A name cannot contain a slash.".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SlashInName
	{
		get => _slashInName;
		init => _slashInName = value ?? throw new ArgumentNullException(nameof(SlashInName));
	}

	/// <summary>
	/// The reason for a name with an unpaired UTF-16 surrogate; the default is "A name cannot contain an unpaired
	/// surrogate.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UnpairedSurrogate
	{
		get => _unpairedSurrogate;
		init => _unpairedSurrogate = value ?? throw new ArgumentNullException(nameof(UnpairedSurrogate));
	}

	/// <summary>
	/// The composite format of the reason for a name with a character that Windows forbids; the default is "A name cannot
	/// contain "{0}".".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the character.</remarks>
	public string ForbiddenCharacterFormat
	{
		get => _forbiddenCharacterFormat;
		init => _forbiddenCharacterFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(ForbiddenCharacterFormat)), nameof(ForbiddenCharacterFormat));
	}

	/// <summary>
	/// The reason for a name with a control character where the style forbids it; the default is "A name cannot contain a
	/// control character.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ControlCharacter
	{
		get => _controlCharacter;
		init => _controlCharacter = value ?? throw new ArgumentNullException(nameof(ControlCharacter));
	}

	/// <summary>
	/// The warning for a name with a control character where the style allows it; the default is "This name contains a
	/// control character.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ControlCharacterWarning
	{
		get => _controlCharacterWarning;
		init => _controlCharacterWarning = value ?? throw new ArgumentNullException(nameof(ControlCharacterWarning));
	}

	/// <summary>
	/// The reason for a name that ends with a dot or a space on Windows; the default is "A name cannot end with a dot or a
	/// space.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NameEndsWithDotOrSpace
	{
		get => _nameEndsWithDotOrSpace;
		init => _nameEndsWithDotOrSpace = value ?? throw new ArgumentNullException(nameof(NameEndsWithDotOrSpace));
	}

	/// <summary>
	/// The reason for a name that starts with a space on Windows; the default is "A name cannot start with a space.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NameStartsWithSpace
	{
		get => _nameStartsWithSpace;
		init => _nameStartsWithSpace = value ?? throw new ArgumentNullException(nameof(NameStartsWithSpace));
	}

	/// <summary>
	/// The composite format of the reason for a name that Windows reserves for a device; the default is ""{0}" is a
	/// reserved device name.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name.</remarks>
	public string ReservedDeviceNameFormat
	{
		get => _reservedDeviceNameFormat;
		init => _reservedDeviceNameFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(ReservedDeviceNameFormat)), nameof(ReservedDeviceNameFormat));
	}

	/// <summary>
	/// The composite format of the reason for a name past the length limit in characters; the default is "A name is
	/// limited to {0} characters.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the limit.</remarks>
	public string NameTooLongFormat
	{
		get => _nameTooLongFormat;
		init => _nameTooLongFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(NameTooLongFormat)), nameof(NameTooLongFormat));
	}

	/// <summary>
	/// The composite format of the reason for a name past the length limit in UTF-8 bytes; the default is "A name is
	/// limited to {0} bytes in UTF-8.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the limit.</remarks>
	public string NameTooLongInBytesFormat
	{
		get => _nameTooLongInBytesFormat;
		init => _nameTooLongInBytesFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(NameTooLongInBytesFormat)), nameof(NameTooLongInBytesFormat));
	}

	/// <summary>
	/// The warning for a name with a colon on macOS; the default is "The colon of this name shows as a slash in Finder.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ColonWarning
	{
		get => _colonWarning;
		init => _colonWarning = value ?? throw new ArgumentNullException(nameof(ColonWarning));
	}

	/// <summary>
	/// The warning for a name that starts with a dot on macOS and Linux; the default is "A name that starts with a dot
	/// hides the item.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string LeadingDotWarning
	{
		get => _leadingDotWarning;
		init => _leadingDotWarning = value ?? throw new ArgumentNullException(nameof(LeadingDotWarning));
	}

	/// <summary>
	/// The composite format of the name of the first copy of an item, which a file manager shows; the default is "{0}
	/// copy{1}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the name without its extension, and <c>{1}</c> is the extension with its dot, or empty.
	/// </remarks>
	public string CopyNameFormat
	{
		get => _copyNameFormat;
		init => _copyNameFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(CopyNameFormat)), nameof(CopyNameFormat));
	}

	/// <summary>The composite format of the name of a later copy of an item; the default is "{0} copy {1}{2}".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the name without its extension, <c>{1}</c> is the number of the copy, starting at 2, and <c>{2}</c>
	/// is the extension with its dot, or empty.
	/// </remarks>
	public string CopyNumberedNameFormat
	{
		get => _copyNumberedNameFormat;
		init => _copyNumberedNameFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(CopyNumberedNameFormat)), nameof(CopyNumberedNameFormat));
	}

	/// <summary>
	/// The reason for a name to create that starts with a slash; the default is "A name cannot start with a slash; type a
	/// path relative to the folder.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string LeadingSlash
	{
		get => _leadingSlash;
		init => _leadingSlash = value ?? throw new ArgumentNullException(nameof(LeadingSlash));
	}

	/// <summary>The reason for a name to create that holds no segment; the default is "Type a name.".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NameRequired
	{
		get => _nameRequired;
		init => _nameRequired = value ?? throw new ArgumentNullException(nameof(NameRequired));
	}

	/// <summary>
	/// The composite format of the reason for a name that the folder already holds; the default is ""{0}" already exists
	/// in this folder.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name.</remarks>
	public string AlreadyExistsInFolderFormat
	{
		get => _alreadyExistsInFolderFormat;
		init => _alreadyExistsInFolderFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(AlreadyExistsInFolderFormat)), nameof(AlreadyExistsInFolderFormat));
	}

	/// <summary>
	/// The composite format of the reason for a path that goes through a file; the default is ""{0}" is a file, so it
	/// cannot hold "{1}".".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the file, and <c>{1}</c> is the segment below it.</remarks>
	public string FileCannotHoldFormat
	{
		get => _fileCannotHoldFormat;
		init => _fileCannotHoldFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(FileCannotHoldFormat)), nameof(FileCannotHoldFormat));
	}

	/// <summary>The reason for the rename of a root; the default is "A root cannot be renamed.".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string RootCannotBeRenamed
	{
		get => _rootCannotBeRenamed;
		init => _rootCannotBeRenamed = value ?? throw new ArgumentNullException(nameof(RootCannotBeRenamed));
	}

	/// <summary>
	/// The reason for a rename whose new name holds a slash; the default is "A name cannot contain a slash. Move the item
	/// to put it in another folder.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SlashInRename
	{
		get => _slashInRename;
		init => _slashInRename = value ?? throw new ArgumentNullException(nameof(SlashInRename));
	}

	/// <summary>
	/// The composite format of the reason for a move or copy into a folder that does not exist; the default is "The folder
	/// "{0}" does not exist.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string FolderMissingFormat
	{
		get => _folderMissingFormat;
		init => _folderMissingFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(FolderMissingFormat)), nameof(FolderMissingFormat));
	}

	/// <summary>
	/// The composite format of the reason for the copy of a folder into itself; the default is "The folder "{0}" cannot be
	/// copied into itself.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string CopyIntoItselfFormat
	{
		get => _copyIntoItselfFormat;
		init => _copyIntoItselfFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(CopyIntoItselfFormat)), nameof(CopyIntoItselfFormat));
	}

	/// <summary>
	/// The composite format of the reason for the move of a folder into itself; the default is "The folder "{0}" cannot be
	/// moved into itself.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string MoveIntoItselfFormat
	{
		get => _moveIntoItselfFormat;
		init => _moveIntoItselfFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(MoveIntoItselfFormat)), nameof(MoveIntoItselfFormat));
	}

	/// <summary>
	/// The reason for an operation that the caller or a conflict answer canceled; the default is "The operation was
	/// canceled.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string OperationCanceled
	{
		get => _operationCanceled;
		init => _operationCanceled = value ?? throw new ArgumentNullException(nameof(OperationCanceled));
	}

	/// <summary>
	/// The composite format of the reason for a file that would replace a folder or the other way round; the default is
	/// ""{0}" cannot replace an item of another kind.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name.</remarks>
	public string CannotReplaceOtherKindFormat
	{
		get => _cannotReplaceOtherKindFormat;
		init => _cannotReplaceOtherKindFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(CannotReplaceOtherKindFormat)), nameof(CannotReplaceOtherKindFormat));
	}

	/// <summary>
	/// The composite format of the warning for a nested file whose new name is invalid; the default is ""{0}" keeps its
	/// name: {1}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the nested file, and <c>{1}</c> is the reason that the new name is invalid.</remarks>
	public string KeepsNameInvalidFormat
	{
		get => _keepsNameInvalidFormat;
		init => _keepsNameInvalidFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(KeepsNameInvalidFormat)), nameof(KeepsNameInvalidFormat));
	}

	/// <summary>
	/// The composite format of the warning for a nested file whose new name is taken; the default is ""{0}" keeps its
	/// name, because "{1}" exists.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the nested file, and <c>{1}</c> is the new name.</remarks>
	public string KeepsNameTakenFormat
	{
		get => _keepsNameTakenFormat;
		init => _keepsNameTakenFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(KeepsNameTakenFormat)), nameof(KeepsNameTakenFormat));
	}

	/// <summary>The label of a refused plan to create an item; the default is "Create".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CreateLabel
	{
		get => _createLabel;
		init => _createLabel = value ?? throw new ArgumentNullException(nameof(CreateLabel));
	}

	/// <summary>The label of a refused plan to rename an item; the default is "Rename".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string RenameLabel
	{
		get => _renameLabel;
		init => _renameLabel = value ?? throw new ArgumentNullException(nameof(RenameLabel));
	}

	/// <summary>The label of a refused plan to copy items; the default is "Copy".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CopyLabel
	{
		get => _copyLabel;
		init => _copyLabel = value ?? throw new ArgumentNullException(nameof(CopyLabel));
	}

	/// <summary>The label of a refused plan to move items; the default is "Move".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MoveLabel
	{
		get => _moveLabel;
		init => _moveLabel = value ?? throw new ArgumentNullException(nameof(MoveLabel));
	}

	/// <summary>The composite format of the label of a plan to create an item; the default is "Create {0}".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string CreateItemLabelFormat
	{
		get => _createItemLabelFormat;
		init => _createItemLabelFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(CreateItemLabelFormat)), nameof(CreateItemLabelFormat));
	}

	/// <summary>The composite format of the label of a rename that changes nothing; the default is "Rename {0}".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string RenameItemLabelFormat
	{
		get => _renameItemLabelFormat;
		init => _renameItemLabelFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(RenameItemLabelFormat)), nameof(RenameItemLabelFormat));
	}

	/// <summary>The composite format of the label of a rename; the default is "Rename {0} to {1}".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the old name, and <c>{1}</c> is the new name.</remarks>
	public string RenameToLabelFormat
	{
		get => _renameToLabelFormat;
		init => _renameToLabelFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(RenameToLabelFormat)), nameof(RenameToLabelFormat));
	}

	/// <summary>The composite format of the label of the copy of one item; the default is "Copy {0}".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string CopyItemLabelFormat
	{
		get => _copyItemLabelFormat;
		init => _copyItemLabelFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(CopyItemLabelFormat)), nameof(CopyItemLabelFormat));
	}

	/// <summary>The composite format of the label of the move of one item; the default is "Move {0}".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string MoveItemLabelFormat
	{
		get => _moveItemLabelFormat;
		init => _moveItemLabelFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(MoveItemLabelFormat)), nameof(MoveItemLabelFormat));
	}

	/// <summary>The composite format of the label of the copy of several items; the default is "Copy {0} items".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the number of items.</remarks>
	public string CopyItemsLabelFormat
	{
		get => _copyItemsLabelFormat;
		init => _copyItemsLabelFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(CopyItemsLabelFormat)), nameof(CopyItemsLabelFormat));
	}

	/// <summary>The composite format of the label of the move of several items; the default is "Move {0} items".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the number of items.</remarks>
	public string MoveItemsLabelFormat
	{
		get => _moveItemsLabelFormat;
		init => _moveItemsLabelFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(MoveItemsLabelFormat)), nameof(MoveItemsLabelFormat));
	}

	/// <summary>The composite format of the label of the delete of one item; the default is "Delete {0}".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string DeleteItemLabelFormat
	{
		get => _deleteItemLabelFormat;
		init => _deleteItemLabelFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(DeleteItemLabelFormat)), nameof(DeleteItemLabelFormat));
	}

	/// <summary>
	/// The composite format of the label of the delete of several items; the default is "Delete {0} items".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the number of items.</remarks>
	public string DeleteItemsLabelFormat
	{
		get => _deleteItemsLabelFormat;
		init => _deleteItemsLabelFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(DeleteItemsLabelFormat)), nameof(DeleteItemsLabelFormat));
	}

	/// <summary>
	/// The composite format of the label of the plan that undoes an operation; the default is "Undo {0}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the label of the operation.</remarks>
	public string UndoLabelFormat
	{
		get => _undoLabelFormat;
		init => _undoLabelFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(UndoLabelFormat)), nameof(UndoLabelFormat));
	}

	/// <summary>
	/// The composite format of the reason that an undo finds an item missing; the default is ""{0}" is gone.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string ItemGoneFormat
	{
		get => _itemGoneFormat;
		init => _itemGoneFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(ItemGoneFormat)), nameof(ItemGoneFormat));
	}

	/// <summary>
	/// The composite format of the reason that an undo or a copy finds an item in the way; the default is ""{0}" already
	/// exists.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the item, or its path where a file system reports it.</remarks>
	public string AlreadyExistsFormat
	{
		get => _alreadyExistsFormat;
		init => _alreadyExistsFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(AlreadyExistsFormat)), nameof(AlreadyExistsFormat));
	}

	/// <summary>
	/// The composite format of the reason that the undo of a copy cannot tell whether the copy changed; the default is
	/// ""{0}" cannot be checked for changes since it was copied.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the copy.</remarks>
	public string CopyUnverifiableFormat
	{
		get => _copyUnverifiableFormat;
		init => _copyUnverifiableFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(CopyUnverifiableFormat)), nameof(CopyUnverifiableFormat));
	}

	/// <summary>
	/// The composite format of the reason that the undo of a copy is blocked by an edit of the copy; the default is ""{0}"
	/// changed after it was copied.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the copy.</remarks>
	public string CopyChangedFormat
	{
		get => _copyChangedFormat;
		init => _copyChangedFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(CopyChangedFormat)), nameof(CopyChangedFormat));
	}

	/// <summary>
	/// The composite format of the reason that an undo finds an item lost from the trash; the default is ""{0}" is gone
	/// from the trash.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the item.</remarks>
	public string GoneFromTrashFormat
	{
		get => _goneFromTrashFormat;
		init => _goneFromTrashFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(GoneFromTrashFormat)), nameof(GoneFromTrashFormat));
	}

	/// <summary>
	/// The composite format of the reason that an undo finds the folder of an item missing; the default is "The folder
	/// "{0}" is gone.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the name of the folder.</remarks>
	public string FolderGoneFormat
	{
		get => _folderGoneFormat;
		init => _folderGoneFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(FolderGoneFormat)), nameof(FolderGoneFormat));
	}

	/// <summary>
	/// The composite format of the reason for an undo or a redo that failed without a message; the default is "{0}
	/// failed.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the label of the operation.</remarks>
	public string OperationFailedFormat
	{
		get => _operationFailedFormat;
		init => _operationFailedFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(OperationFailedFormat)), nameof(OperationFailedFormat));
	}

	/// <summary>
	/// The composite format of the failure of a delete that may remove only an empty folder; the default is "The folder
	/// "{0}" is not empty.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the path of the folder.</remarks>
	public string FolderNotEmptyFormat
	{
		get => _folderNotEmptyFormat;
		init => _folderNotEmptyFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(FolderNotEmptyFormat)), nameof(FolderNotEmptyFormat));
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
	/// The composite format of the failure of a replacing copy that could not restore the old folder; the default is "The
	/// folder "{0}" could not be put back; its content is in "{1}".".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the path of the folder, and <c>{1}</c> is the path that holds its old content.</remarks>
	public string FolderNotPutBackFormat
	{
		get => _folderNotPutBackFormat;
		init => _folderNotPutBackFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(FolderNotPutBackFormat)), nameof(FolderNotPutBackFormat));
	}

	/// <summary>
	/// The composite format of the failure of a move to another volume that could not remove the original; the default is
	/// "The folder "{0}" was copied to "{1}", but the original could not be removed: {2}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the source folder, <c>{1}</c> is the copy, and <c>{2}</c> is the message of the system.
	/// </remarks>
	public string SourceNotRemovedFormat
	{
		get => _sourceNotRemovedFormat;
		init => _sourceNotRemovedFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(SourceNotRemovedFormat)), nameof(SourceNotRemovedFormat));
	}

	/// <summary>
	/// The composite format of the failure of a move to another volume of a folder with a link; the default is "The folder
	/// "{0}" holds the link "{1}", which does not move to another volume.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the path of the folder, and <c>{1}</c> is the path of the link.</remarks>
	public string FolderHoldsLinkFormat
	{
		get => _folderHoldsLinkFormat;
		init => _folderHoldsLinkFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(FolderHoldsLinkFormat)), nameof(FolderHoldsLinkFormat));
	}

	/// <summary>
	/// The reason that a file tree refuses the drop of a folder into itself; the default is "A folder cannot be dropped
	/// into itself.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string DropIntoItself
	{
		get => _dropIntoItself;
		init => _dropIntoItself = value ?? throw new ArgumentNullException(nameof(DropIntoItself));
	}

	/// <summary>
	/// The reason that a file tree refuses the move of items into the folder that holds them; the default is "The items
	/// are in this folder already.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string DropIntoSameFolder
	{
		get => _dropIntoSameFolder;
		init => _dropIntoSameFolder = value ?? throw new ArgumentNullException(nameof(DropIntoSameFolder));
	}

	/// <summary>
	/// The composite format of the hint over a folder that a drop would copy into; the default is "Copy {0} to {1}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the item, or the number of items as <see cref="ItemCountFormat"/> words it, and <c>{1}</c> is the
	/// folder.
	/// </remarks>
	public string CopyHintFormat
	{
		get => _copyHintFormat;
		init => _copyHintFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(CopyHintFormat)), nameof(CopyHintFormat));
	}

	/// <summary>
	/// The composite format of the hint over a folder that a drop would move into; the default is "Move {0} to {1}".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the item, or the number of items as <see cref="ItemCountFormat"/> words it, and <c>{1}</c> is the
	/// folder.
	/// </remarks>
	public string MoveHintFormat
	{
		get => _moveHintFormat;
		init => _moveHintFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(MoveHintFormat)), nameof(MoveHintFormat));
	}

	/// <summary>The composite format of the count of dropped items in a hint; the default is "{0} items".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the number of items.</remarks>
	public string ItemCountFormat
	{
		get => _itemCountFormat;
		init => _itemCountFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(ItemCountFormat)), nameof(ItemCountFormat));
	}

	/// <summary>
	/// The reason that a file tree shows for an operation that gave no message; the default is "The operation did not
	/// complete.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string OperationIncomplete
	{
		get => _operationIncomplete;
		init => _operationIncomplete = value ?? throw new ArgumentNullException(nameof(OperationIncomplete));
	}

	/// <summary>
	/// The reason that a file tree shows for a drop that moved only some items; the default is "Some items were not
	/// transferred.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string TransferPartial
	{
		get => _transferPartial;
		init => _transferPartial = value ?? throw new ArgumentNullException(nameof(TransferPartial));
	}

	/// <summary>Formats a text with the current culture, as a message reads to the user.</summary>
	internal static string Format(string format, params object[] arguments) => string.Format(CultureInfo.CurrentCulture, format, arguments);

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
