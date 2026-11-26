using Microsoft.Win32;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

/// <summary>Verifies how the options of the pickers configure the Windows dialogs, which a test cannot show.</summary>
[STATestClass]
public sealed class DialogPickerTests
{
	[TestMethod]
	public void TheOpenDialog_TakesTheTitleTheFolderTheNameTheModeAndTheFileTypesFromTheOptions()
	{
		OpenFilePickerOptions options = OpenFilePickerOptions.Default with
		{
			Title = "Choose samples",
			InitialFolderPath = "C:\\Samples",
			InitialFileName = "a.wav",
			AllowMultiple = true,
			CheckFileExists = false,
			Filters = [new FilePickerFilter("Audio", ["*.wav", "*.ogg"]), new FilePickerFilter("All files", ["*.*"])],
		};

		OpenFileDialog dialog = DialogService.CreateOpenDialog(options);

		Assert.AreEqual("Choose samples", dialog.Title);
		Assert.AreEqual("C:\\Samples", dialog.InitialDirectory);
		Assert.AreEqual("a.wav", dialog.FileName);
		Assert.IsTrue(dialog.Multiselect);
		Assert.IsFalse(dialog.CheckFileExists);
		Assert.AreEqual("Audio|*.wav;*.ogg|All files|*.*", dialog.Filter);
	}

	[TestMethod]
	public void TheOpenDialog_OfTheDefaultOptions_LeavesTheFilterAndTheTitleToTheSystem()
	{
		OpenFileDialog dialog = DialogService.CreateOpenDialog(OpenFilePickerOptions.Default);

		Assert.AreEqual(string.Empty, dialog.Title);
		Assert.IsFalse(dialog.Multiselect);
		Assert.IsTrue(dialog.CheckFileExists);
		Assert.AreEqual(string.Empty, dialog.Filter);
	}

	[TestMethod]
	public void TheSaveDialog_AddsTheDefaultExtensionWithoutItsDot_AndAsksBeforeOverwritingUnlessToldNotTo()
	{
		SaveFileDialog dialog = DialogService.CreateSaveDialog(
			SaveFilePickerOptions.Default with
			{
				Title = "Save the catalog",
				InitialFileName = "catalog",
				DefaultExtension = ".xml",
				OverwritePrompt = false,
				Filters = [new FilePickerFilter("XML sound catalog", ["*.xml"])],
			}
		);

		Assert.AreEqual("Save the catalog", dialog.Title);
		Assert.AreEqual("catalog", dialog.FileName);
		Assert.AreEqual("xml", dialog.DefaultExt);
		Assert.IsTrue(dialog.AddExtension);
		Assert.IsFalse(dialog.OverwritePrompt);
		Assert.AreEqual("XML sound catalog|*.xml", dialog.Filter);
	}

	[TestMethod]
	public void TheSaveDialog_OfTheDefaultOptions_AddsNoExtensionAndAsksBeforeOverwriting()
	{
		SaveFileDialog dialog = DialogService.CreateSaveDialog(SaveFilePickerOptions.Default);

		Assert.IsTrue(dialog.OverwritePrompt);
		Assert.AreEqual(string.Empty, dialog.DefaultExt);
	}

	[TestMethod]
	public void TheFolderDialog_TakesTheTitleTheFolderAndTheModeFromTheOptions()
	{
		OpenFolderDialog dialog = DialogService.CreateFolderDialog(
			FolderPickerOptions.Default with
			{
				Title = "Choose the destination",
				InitialFolderPath = "C:\\Samples",
				AllowMultiple = true,
			}
		);

		Assert.AreEqual("Choose the destination", dialog.Title);
		Assert.AreEqual("C:\\Samples", dialog.InitialDirectory);
		Assert.IsTrue(dialog.Multiselect);
	}
}
