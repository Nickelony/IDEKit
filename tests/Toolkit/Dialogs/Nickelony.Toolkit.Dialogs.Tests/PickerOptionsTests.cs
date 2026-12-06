using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.Dialogs.Tests;

[TestClass]
public sealed class PickerOptionsTests
{
	[TestMethod]
	public void TheOpenOptions_StartWithNoTitleNoFolderNoFilterAndASingleExistingFile()
	{
		OpenFilePickerOptions options = OpenFilePickerOptions.Default;

		Assert.IsNull(options.Title);
		Assert.IsNull(options.InitialFolderPath);
		Assert.IsNull(options.InitialFileName);
		Assert.IsEmpty(options.Filters);
		Assert.IsFalse(options.AllowMultiple);
		Assert.IsTrue(options.CheckFileExists);
	}

	[TestMethod]
	public void AWithExpression_ChangesOneOpenOptionAndKeepsTheDefault()
	{
		OpenFilePickerOptions options = OpenFilePickerOptions.Default with
		{
			Title = "Samples",
			AllowMultiple = true,
			Filters = [new FilePickerFilter("Audio", ["*.wav"])],
		};

		Assert.AreEqual("Samples", options.Title);
		Assert.IsTrue(options.AllowMultiple);
		Assert.HasCount(1, options.Filters);
		Assert.IsFalse(OpenFilePickerOptions.Default.AllowMultiple);
	}

	[TestMethod]
	public void TheOpenFilters_RejectNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = OpenFilePickerOptions.Default with { Filters = null! });

	[TestMethod]
	public void TheSaveOptions_AskBeforeOverwritingAndAddNoExtension()
	{
		SaveFilePickerOptions options = SaveFilePickerOptions.Default;

		Assert.IsTrue(options.OverwritePrompt);
		Assert.IsNull(options.DefaultExtension);
		Assert.IsEmpty(options.Filters);
	}

	[TestMethod]
	public void TheSaveFilters_RejectNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = SaveFilePickerOptions.Default with { Filters = null! });

	[TestMethod]
	public void TheFolderOptions_StartWithASingleFolderAndNoTitle()
	{
		FolderPickerOptions options = FolderPickerOptions.Default;

		Assert.IsNull(options.Title);
		Assert.IsNull(options.InitialFolderPath);
		Assert.IsFalse(options.AllowMultiple);
	}

	[TestMethod]
	public void ACanceledResult_HoldsNoPath()
	{
		Assert.IsFalse(PickerResult.Canceled.WasAccepted);
		Assert.IsEmpty(PickerResult.Canceled.Paths);
		Assert.IsNull(PickerResult.Canceled.FirstPath);
	}

	[TestMethod]
	public void AnAcceptedResult_KeepsThePathsInOrder_AndNamesTheFirst()
	{
		var result = new PickerResult(["C:\\a.wav", "C:\\b.wav"]);

		Assert.IsTrue(result.WasAccepted);
		Assert.AreEqual("C:\\a.wav", result.FirstPath);
		CollectionAssert.AreEqual(new[] { "C:\\a.wav", "C:\\b.wav" }, result.Paths.ToArray());
	}

	[TestMethod]
	public void TheDialogOptions_ShowInAWindowOrAnOverlayChosenByTheCaller()
	{
		Assert.AreEqual(ModalPresentationMode.Automatic, DialogOptions.Default.Presentation);
		Assert.IsFalse(DialogOptions.Default.CanResize);
		Assert.AreEqual(0.0, DialogOptions.Default.MinWidth);

		DialogOptions options = DialogOptions.Default with
		{
			Presentation = ModalPresentationMode.Overlay,
			CanResize = true,
			MinWidth = 320.0,
			MinHeight = 200.0,
		};

		Assert.AreEqual(ModalPresentationMode.Overlay, options.Presentation);
		Assert.AreEqual(320.0, options.MinWidth);
		Assert.AreEqual(200.0, options.MinHeight);
	}

	[TestMethod]
	public void TheNativeOwner_NamesNoNativeWindowByDefault_AndFollowsTheOptionThatSetsIt()
	{
		var owner = new NativeWindow(1234, NativeWindowKind.Win32);

		Assert.IsNull(DialogOptions.Default.NativeOwner);
		Assert.AreEqual(owner, (DialogOptions.Default with { NativeOwner = owner }).NativeOwner);
	}

	[TestMethod]
	public void TheDialogPresentation_RejectsAnUndefinedMode() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = DialogOptions.Default with { Presentation = (ModalPresentationMode)99 });

	[TestMethod]
	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	public void TheMinimumSize_RejectsANegativeOrNonFiniteNumber(double size)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = DialogOptions.Default with { MinWidth = size });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = DialogOptions.Default with { MinHeight = size });
	}

	[TestMethod]
	public void TheLabels_AreEnglishAndRejectNull()
	{
		Assert.AreEqual("OK", DialogLabels.Default.Accept);
		Assert.AreEqual("Cancel", DialogLabels.Default.Cancel);

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = DialogLabels.Default with { Accept = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = DialogLabels.Default with { Cancel = null! });
	}
}
