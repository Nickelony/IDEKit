using System.Globalization;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.Toolkit.Localization;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class ChangeReviewLabelsTests
{
	[TestMethod]
	public void Default_HoldsTheEnglishTextsOfTheChangeReviewPanel()
	{
		ChangeReviewLabels labels = ChangeReviewLabels.Default;

		(string Expected, string Actual)[] texts =
		[
			("Change review", labels.AutomationName),
			("_Accept all", labels.AcceptAllCaption),
			("_Reject all", labels.RejectAllCaption),
			("_Undo accepted", labels.UndoAcceptedCaption),
			("_Undo rejected", labels.UndoRejectedCaption),
			("_Previous change", labels.PreviousChangeCaption),
			("_Next change", labels.NextChangeCaption),
			("No change is left to review.", labels.NoChangeStatus),
			("{0} changes to review", labels.PendingChangesFormat.Other),
			("in {0} files", labels.PendingFilesFormat.Other),
			("{0} {1}.", labels.PendingSummaryFormat),
			("A file changed, so the review was recomputed. {0}", labels.RebasedStatusFormat),
			("A file has edits that are not published yet, so nothing changed. {0}", labels.BlockedStatusFormat),
			("The store refused the change. {0}", labels.FailedStatusFormat),
			("A file was closed, so it left the review. {0}", labels.DocumentClosedStatusFormat),
			("That change was already settled. {0}", labels.HunkNotFoundStatusFormat),
			("The review failed: {0}", labels.ErrorStatusFormat),
		];

		foreach ((string expected, string actual) in texts)
			Assert.AreEqual(expected, actual);
	}

	[TestMethod]
	public void Default_PendingTexts_ComposeTheEnglishStatusSentence()
	{
		ChangeReviewLabels labels = ChangeReviewLabels.Default;

		string changes = labels.PendingChangesFormat.Format(3, CultureInfo.InvariantCulture);
		string files = labels.PendingFilesFormat.Format(2, CultureInfo.InvariantCulture);

		Assert.AreEqual("3 changes to review in 2 files.", string.Format(CultureInfo.InvariantCulture, labels.PendingSummaryFormat, changes, files));
	}

	[TestMethod]
	public void Default_PendingTexts_WordOneAndSeveralInEnglishWhateverTheCultureOfTheHostIs()
	{
		ChangeReviewLabels labels = ChangeReviewLabels.Default;
		CultureInfo russian = CultureInfo.GetCultureInfo("ru-RU");

		Assert.AreEqual("en", labels.PendingChangesFormat.LanguageTag);
		Assert.AreEqual("en", labels.PendingFilesFormat.LanguageTag);
		Assert.AreEqual("1 change to review", labels.PendingChangesFormat.Format(1, russian));
		Assert.AreEqual("in 1 file", labels.PendingFilesFormat.Format(1, russian));
		Assert.AreEqual("21 changes to review", labels.PendingChangesFormat.Format(21, russian));
		Assert.AreEqual("in 21 files", labels.PendingFilesFormat.Format(21, russian));
	}

	[TestMethod]
	public void With_ReplacesOnlyTheTextsItNames()
	{
		ChangeReviewLabels labels = ChangeReviewLabels.Default with { AcceptAllCaption = "_Alle annehmen" };

		Assert.AreEqual("_Alle annehmen", labels.AcceptAllCaption);
		Assert.AreEqual(ChangeReviewLabels.Default.RejectAllCaption, labels.RejectAllCaption);
		Assert.AreEqual("_Accept all", ChangeReviewLabels.Default.AcceptAllCaption);
	}

	[TestMethod]
	public void Texts_AssignedNull_AreRejected()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ChangeReviewLabels.Default with { AutomationName = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ChangeReviewLabels.Default with { NoChangeStatus = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ChangeReviewLabels.Default with { PendingSummaryFormat = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ChangeReviewLabels.Default with { PendingChangesFormat = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ChangeReviewLabels.Default with { PendingFilesFormat = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ChangeReviewLabels.Default with { ErrorStatusFormat = null! });
	}

	[TestMethod]
	public void Formats_ThatAreNoCompositeFormat_AreRejected()
	{
		Assert.ThrowsExactly<ArgumentException>(() => ChangeReviewLabels.Default with { PendingSummaryFormat = "{0} of {5}" });
		Assert.ThrowsExactly<ArgumentException>(() => ChangeReviewLabels.Default with { PendingChangesFormat = new PluralText("de", "{0} Aenderungen") { Few = "{1}" } });
		Assert.ThrowsExactly<ArgumentException>(() => ChangeReviewLabels.Default with { PendingFilesFormat = new PluralText("de", "in {0 Dateien") });
		Assert.ThrowsExactly<ArgumentException>(() => ChangeReviewLabels.Default with { RebasedStatusFormat = "{0" });
		Assert.ThrowsExactly<ArgumentException>(() => ChangeReviewLabels.Default with { ErrorStatusFormat = "{name}" });
		Assert.ThrowsExactly<ArgumentException>(() => ChangeReviewLabels.Default with { ErrorStatusFormat = "Fehler {1}" });
		Assert.ThrowsExactly<ArgumentException>(() => ChangeReviewLabels.Default with { BlockedStatusFormat = "{0} {2}" });
	}
}
