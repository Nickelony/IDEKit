using System.Globalization;
using System.Reflection;
using Nickelony.Toolkit.Localization;

namespace Nickelony.CodeKit.Documents.Views.FileOperations.Tests;

[TestClass]
public sealed class DocumentFileOperationMessagesTests
{
	private static readonly PropertyInfo[] s_texts =
	[
		.. typeof(DocumentFileOperationMessages)
			.GetProperties(BindingFlags.Public | BindingFlags.Instance)
			.Where(property => property.PropertyType == typeof(string)),
	];

	[TestMethod]
	public void Default_HoldsTheEnglishTextsOfEveryMessage()
	{
		(string Name, string Expected)[] expected =
		[
			("MoveFailedFormat", "\"{0}\" was not moved: {1}."),
			("MoveReplacesDocumentFormat", "\"{0}\" was not moved: a document shows \"{1}\" or an item below it, which the move would replace."),
			("MoveLeaseFormat", "\"{0}\" was not moved: a view below it could not acquire its lease for the move."),
			("DeleteFailedFormat", "\"{0}\" was not deleted: {1}."),
			("DeleteChangedFormat", "\"{0}\" was not deleted: it changed in the meantime."),
			("DeleteUnpublishedFormat", "\"{0}\" was not deleted: a view of it holds edits that it has not published."),
			("DeleteFolderUnpublishedFormat", "\"{0}\" was not deleted: a view below it holds edits that it has not published."),
			("FileNotEmptyFormat", "The file \"{0}\" is not empty."),
			("UnsavedFormat", "\"{0}\" has unsaved changes."),
			("NoReasonFormat", "The operation did not complete ({0})"),
		];

		Assert.HasCount(expected.Length, s_texts, "Every text of the record is pinned here, so a new one needs a row.");

		foreach ((string name, string text) in expected)
			Assert.AreEqual(text, (string?)typeof(DocumentFileOperationMessages).GetProperty(name)!.GetValue(DocumentFileOperationMessages.Default), name);
	}

	[TestMethod]
	public void UnsavedOthersFormat_Default_WordsEveryCountInEnglish()
	{
		PluralText forms = DocumentFileOperationMessages.Default.UnsavedOthersFormat;

		Assert.AreEqual("\"a.txt\" and 1 more document have unsaved changes.", forms.Format(1, CultureInfo.InvariantCulture, "a.txt"));
		Assert.AreEqual("\"a.txt\" and 2 more documents have unsaved changes.", forms.Format(2, CultureInfo.InvariantCulture, "a.txt"));
		Assert.AreEqual("\"a.txt\" and 25 more documents have unsaved changes.", forms.Format(25, CultureInfo.InvariantCulture, "a.txt"));
	}

	[TestMethod]
	public void UnsavedOthersFormat_Default_IsEnglishWhateverTheCultureOfTheHostIs()
	{
		PluralText forms = DocumentFileOperationMessages.Default.UnsavedOthersFormat;

		Assert.AreEqual("en", forms.LanguageTag);
		Assert.AreEqual("\"a.txt\" and 21 more documents have unsaved changes.", forms.Format(21, CultureInfo.GetCultureInfo("ru-RU"), "a.txt"));
		Assert.AreEqual("\"a.txt\" and 2 more documents have unsaved changes.", forms.Format(2, CultureInfo.GetCultureInfo("fil-PH"), "a.txt"));
	}

	[TestMethod]
	public void UnsavedOthersFormat_AFormThatNamesAnIndexTheCallDoesNotSupply_IsRejected()
	{
		PluralText forms = new("en", "{0} und {1}") { One = "{0} und {2}" };

		ArgumentException refusal = Assert.ThrowsExactly<ArgumentException>(() => DocumentFileOperationMessages.Default with { UnsavedOthersFormat = forms });

		Assert.AreEqual(nameof(DocumentFileOperationMessages.UnsavedOthersFormat), refusal.ParamName);
		Assert.Contains("one", refusal.Message);
	}

	[TestMethod]
	public void UnsavedOthersFormat_AssignedNull_IsRejected() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentFileOperationMessages.Default with { UnsavedOthersFormat = null! });

	[TestMethod]
	public void Texts_AssignedNull_AreRejected()
	{
		foreach (PropertyInfo text in s_texts)
		{
			Exception? failure = Assert.ThrowsExactly<TargetInvocationException>(() => text.SetValue(DocumentFileOperationMessages.Default with { }, null)).InnerException;

			Assert.IsInstanceOfType<ArgumentNullException>(failure, text.Name);
		}
	}

	[TestMethod]
	public void Formats_ThatAreNoCompositeFormat_AreRejected()
	{
		foreach (PropertyInfo format in s_texts.Where(text => text.Name.EndsWith("Format", StringComparison.Ordinal)))
		{
			Exception? failure = Assert.ThrowsExactly<TargetInvocationException>(() => format.SetValue(DocumentFileOperationMessages.Default with { }, "{0")).InnerException;

			Assert.IsInstanceOfType<ArgumentException>(failure, format.Name);
			Assert.IsNotInstanceOfType<ArgumentNullException>(failure, format.Name);
		}
	}

	[TestMethod]
	public void Formats_ThatNameAnIndexTheirCallDoesNotSupply_AreRejected()
	{
		Assert.ThrowsExactly<ArgumentException>(() => DocumentFileOperationMessages.Default with { MoveLeaseFormat = "{0} {1}" });
		Assert.ThrowsExactly<ArgumentException>(() => DocumentFileOperationMessages.Default with { UnsavedFormat = "{1} ungespeichert" });
		Assert.ThrowsExactly<ArgumentException>(() => DocumentFileOperationMessages.Default with { NoReasonFormat = "{1}" });
		Assert.AreEqual("{1} von {0}", (DocumentFileOperationMessages.Default with { MoveFailedFormat = "{1} von {0}" }).MoveFailedFormat);
	}

	[TestMethod]
	public void NoReasonFormat_ASpecifierThatAnOutcomeNameRefuses_IsRejected()
	{
		Assert.ThrowsExactly<ArgumentException>(() => DocumentFileOperationMessages.Default with { NoReasonFormat = "{0:N0}" });
		Assert.AreEqual("{0:G}", (DocumentFileOperationMessages.Default with { NoReasonFormat = "{0:G}" }).NoReasonFormat);
	}
}
