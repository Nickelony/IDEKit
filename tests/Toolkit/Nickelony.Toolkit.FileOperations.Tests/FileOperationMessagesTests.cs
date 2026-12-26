using System.Globalization;
using System.Reflection;
using Nickelony.Toolkit.Localization;

namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class FileOperationMessagesTests
{
	private static readonly PropertyInfo[] s_texts =
	[
		.. typeof(FileOperationMessages).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.PropertyType == typeof(string)),
	];

	private static readonly PropertyInfo[] s_pluralTexts =
	[
		.. typeof(FileOperationMessages).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.PropertyType == typeof(PluralText)),
	];

	[TestMethod]
	public void Default_HoldsTheEnglishTextsOfEveryMessage()
	{
		(string Name, string Expected)[] expected =
		[
			("BlankName", "A name must contain a character other than a space."),
			("InvalidNameFormat", "\"{0}\" is not a valid name."),
			("NulCharacter", "A name cannot contain a NUL character."),
			("SlashInName", "A name cannot contain a slash."),
			("UnpairedSurrogate", "A name cannot contain an unpaired surrogate."),
			("ForbiddenCharacterFormat", "A name cannot contain \"{0}\"."),
			("ControlCharacter", "A name cannot contain a control character."),
			("ControlCharacterWarning", "This name contains a control character."),
			("NameEndsWithDotOrSpace", "A name cannot end with a dot or a space."),
			("NameStartsWithSpace", "A name cannot start with a space."),
			("ReservedDeviceNameFormat", "\"{0}\" is a reserved device name."),
			("NameTooLongFormat", "A name is limited to {0} characters."),
			("NameTooLongInBytesFormat", "A name is limited to {0} bytes in UTF-8."),
			("ColonWarning", "The colon of this name shows as a slash in Finder."),
			("LeadingDotWarning", "A name that starts with a dot hides the item."),
			("CopyNameFormat", "{0} copy{1}"),
			("CopyNumberedNameFormat", "{0} copy {1}{2}"),
			("LeadingSlash", "A name cannot start with a slash; type a path relative to the folder."),
			("NameRequired", "Type a name."),
			("AlreadyExistsInFolderFormat", "\"{0}\" already exists in this folder."),
			("FileCannotHoldFormat", "\"{0}\" is a file, so it cannot hold \"{1}\"."),
			("RootCannotBeRenamed", "A root cannot be renamed."),
			("SlashInRename", "A name cannot contain a slash. Move the item to put it in another folder."),
			("FolderMissingFormat", "The folder \"{0}\" does not exist."),
			("CopyIntoItselfFormat", "The folder \"{0}\" cannot be copied into itself."),
			("MoveIntoItselfFormat", "The folder \"{0}\" cannot be moved into itself."),
			("OperationCanceled", "The operation was canceled."),
			("CannotReplaceOtherKindFormat", "\"{0}\" cannot replace an item of another kind."),
			("KeepsNameInvalidFormat", "\"{0}\" keeps its name: {1}"),
			("KeepsNameTakenFormat", "\"{0}\" keeps its name, because \"{1}\" exists."),
			("CreateLabel", "Create"),
			("RenameLabel", "Rename"),
			("CopyLabel", "Copy"),
			("MoveLabel", "Move"),
			("CreateItemLabelFormat", "Create {0}"),
			("RenameItemLabelFormat", "Rename {0}"),
			("RenameToLabelFormat", "Rename {0} to {1}"),
			("CopyItemLabelFormat", "Copy {0}"),
			("MoveItemLabelFormat", "Move {0}"),
			("DeleteItemLabelFormat", "Delete {0}"),
			("UndoLabelFormat", "Undo {0}"),
			("ItemGoneFormat", "\"{0}\" is gone."),
			("ItemHeldFormat", "\"{0}\" is in use by another program, or this program may not change it."),
			("AlreadyExistsFormat", "\"{0}\" already exists."),
			("CopyChangedFormat", "\"{0}\" changed after it was copied."),
			("GoneFromTrashFormat", "\"{0}\" is gone from the trash."),
			("FolderGoneFormat", "The folder \"{0}\" is gone."),
			("OperationFailedFormat", "{0} failed."),
			("FolderNotEmptyFormat", "The folder \"{0}\" is not empty."),
			("FileNotEmptyFormat", "The file \"{0}\" is not empty."),
			("FileOnlyEmptyInDocumentFormat", "The undo would empty \"{0}\" only in its open document, and the file keeps its text. Close the document, then undo again."),
			("FolderNotPutBackFormat", "The folder \"{0}\" could not be put back; its content is in \"{1}\"."),
			("SourceNotRemovedFormat", "The folder \"{0}\" was copied to \"{1}\", but the original could not be removed: {2}"),
			("FolderHoldsLinkFormat", "The folder \"{0}\" holds the link \"{1}\", which does not move to another volume."),
			("DropIntoItself", "A folder cannot be dropped into itself."),
			("DropIntoSameFolder", "The items are in this folder already."),
			("CopyHintFormat", "Copy {0} to {1}"),
			("MoveHintFormat", "Move {0} to {1}"),
			("OperationIncomplete", "The operation did not complete."),
			("TransferPartial", "Some items were not transferred."),
		];

		Assert.HasCount(expected.Length, s_texts, "Every text of the record is pinned here, so a new one needs a row.");

		foreach ((string name, string text) in expected)
			Assert.AreEqual(text, (string?)typeof(FileOperationMessages).GetProperty(name)!.GetValue(FileOperationMessages.Default), name);
	}

	[TestMethod]
	public void Default_HoldsTheEnglishFormsOfEveryTextThatCountsItems()
	{
		(string Name, string One, string Other)[] expected =
		[
			("CopyItemsLabelFormat", "Copy 1 item", "Copy 2 items"),
			("MoveItemsLabelFormat", "Move 1 item", "Move 2 items"),
			("DeleteItemsLabelFormat", "Delete 1 item", "Delete 2 items"),
			("ItemCountFormat", "1 item", "2 items"),
		];

		Assert.HasCount(expected.Length, s_pluralTexts, "Every plural text of the record is pinned here, so a new one needs a row.");

		foreach ((string name, string one, string other) in expected)
		{
			var text = (PluralText)typeof(FileOperationMessages).GetProperty(name)!.GetValue(FileOperationMessages.Default)!;

			Assert.AreEqual(one, text.Format(1, CultureInfo.InvariantCulture), name);
			Assert.AreEqual(other, text.Format(2, CultureInfo.InvariantCulture), name);
		}
	}

	[TestMethod]
	public void Default_FormsOfEveryCountText_AreEnglishWhateverTheCultureOfTheHostIs()
	{
		foreach (PropertyInfo property in s_pluralTexts)
		{
			var text = (PluralText)property.GetValue(FileOperationMessages.Default)!;

			Assert.AreEqual("en", text.LanguageTag, property.Name);
			Assert.AreEqual(text.Format(21, CultureInfo.InvariantCulture), text.Format(21, CultureInfo.GetCultureInfo("ru-RU")), property.Name);
			Assert.AreEqual(text.Format(2, CultureInfo.InvariantCulture), text.Format(2, CultureInfo.GetCultureInfo("fil-PH")), property.Name);
			Assert.EndsWith("items", text.Format(21, CultureInfo.GetCultureInfo("ru-RU")), property.Name);
			Assert.EndsWith("items", text.Format(2, CultureInfo.GetCultureInfo("fil-PH")), property.Name);
		}
	}

	[TestMethod]
	public void PluralTexts_AssignedNull_AreRejected()
	{
		foreach (PropertyInfo text in s_pluralTexts)
		{
			Exception? failure = Assert.ThrowsExactly<TargetInvocationException>(() => text.SetValue(CreateInstance(), null)).InnerException;

			Assert.IsInstanceOfType<ArgumentNullException>(failure, text.Name);
		}
	}

	[TestMethod]
	public void PluralTexts_WithAFormThatIsNoCompositeFormat_AreRejected()
	{
		foreach (PropertyInfo text in s_pluralTexts)
		{
			Exception? failure = Assert.ThrowsExactly<TargetInvocationException>(() => text.SetValue(CreateInstance(), new PluralText("de", "{0"))).InnerException;

			Assert.IsInstanceOfType<ArgumentException>(failure, text.Name);
			Assert.IsNotInstanceOfType<ArgumentNullException>(failure, text.Name);

			failure = Assert.ThrowsExactly<TargetInvocationException>(() => text.SetValue(CreateInstance(), new PluralText("de", "{0}") { Many = "{1}" })).InnerException;

			Assert.IsInstanceOfType<ArgumentException>(failure, text.Name);
		}
	}

	[TestMethod]
	public void Texts_AssignedNull_AreRejected()
	{
		foreach (PropertyInfo text in s_texts)
		{
			Exception? failure = Assert.ThrowsExactly<TargetInvocationException>(() => text.SetValue(CreateInstance(), null)).InnerException;

			Assert.IsInstanceOfType<ArgumentNullException>(failure, text.Name);
		}
	}

	[TestMethod]
	public void Formats_ThatAreNoCompositeFormat_AreRejected()
	{
		PropertyInfo[] formats = [.. s_texts.Where(text => text.Name.EndsWith("Format", StringComparison.Ordinal))];

		Assert.IsNotEmpty(formats);

		foreach (PropertyInfo format in formats)
		{
			Exception? failure = Assert.ThrowsExactly<TargetInvocationException>(() => format.SetValue(CreateInstance(), "{0")).InnerException;

			Assert.IsInstanceOfType<ArgumentException>(failure, format.Name);
			Assert.IsNotInstanceOfType<ArgumentNullException>(failure, format.Name);
		}
	}

	[TestMethod]
	public void Formats_ThatNameAnIndexTheirCallDoesNotSupply_AreRejected()
	{
		Assert.ThrowsExactly<ArgumentException>(() => FileOperationMessages.Default with { InvalidNameFormat = "\"{2}\" ungueltig" });
		Assert.ThrowsExactly<ArgumentException>(() => FileOperationMessages.Default with { ItemGoneFormat = "{1} fehlt" });
		Assert.ThrowsExactly<ArgumentException>(() => FileOperationMessages.Default with { CopyNameFormat = "{0} Kopie {2}" });
		Assert.ThrowsExactly<ArgumentException>(() => FileOperationMessages.Default with { SourceNotRemovedFormat = "{0} {3}" });

		FileOperationMessages messages = FileOperationMessages.Default with { CopyNumberedNameFormat = "{2}{0} Kopie {1}" };

		Assert.AreEqual(".txtname Kopie 2", string.Format(CultureInfo.InvariantCulture, messages.CopyNumberedNameFormat, "name", 2, ".txt"));
	}

	[TestMethod]
	public void Validate_WithAFormatThatUsesItsOneArgument_ReportsTheIssueInsteadOfThrowing()
	{
		FileOperationMessages messages = FileOperationMessages.Default with { InvalidNameFormat = "\"{0}\" ist ungueltig" };

		FileOperationIssue? issue = FileNamePolicy.Windows.Validate("..", messages);

		Assert.IsNotNull(issue);
		Assert.AreEqual("\"..\" ist ungueltig", issue.Message);
	}

	[TestMethod]
	public void With_ReplacesOnlyTheTextsItNames()
	{
		FileOperationMessages messages = FileOperationMessages.Default with { BlankName = "Leer", MoveItemsLabelFormat = new PluralText("de", "{0} Elemente verschieben") };

		Assert.AreEqual("Leer", messages.BlankName);
		Assert.AreEqual("{0} Elemente verschieben", messages.MoveItemsLabelFormat.Other);
		Assert.AreEqual(FileOperationMessages.Default.NulCharacter, messages.NulCharacter);
		Assert.AreEqual("A name must contain a character other than a space.", FileOperationMessages.Default.BlankName);
	}

	private static FileOperationMessages CreateInstance() => FileOperationMessages.Default with { };
}
