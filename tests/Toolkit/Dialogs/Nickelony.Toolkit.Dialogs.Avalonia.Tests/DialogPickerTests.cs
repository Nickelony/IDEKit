using Avalonia.Platform.Storage;

namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

/// <summary>Verifies how the options of the pickers become the options of the storage provider, which a test cannot show.</summary>
[STATestClass]
public sealed class DialogPickerTests
{
	[TestMethod]
	public void TheOpenOptions_TakeTheTitleTheNameTheModeAndTheFileTypes_AndWriteTheAllFilesPatternAsAStar()
	{
		OpenFilePickerOptions options = OpenFilePickerOptions.Default with
		{
			Title = "Choose samples",
			InitialFileName = "a.wav",
			AllowMultiple = true,
			Filters = [new FilePickerFilter("Audio", ["*.wav", "*.ogg"]), new FilePickerFilter("All files", ["*.*"])],
		};

		FilePickerOpenOptions picker = DialogService.CreateOpenOptions(options, startFolder: null);

		Assert.AreEqual("Choose samples", picker.Title);
		Assert.AreEqual("a.wav", picker.SuggestedFileName);
		Assert.IsTrue(picker.AllowMultiple);
		Assert.IsNull(picker.SuggestedStartLocation);

		IReadOnlyList<FilePickerFileType> types = picker.FileTypeFilter!;

		Assert.HasCount(2, types);
		Assert.AreEqual("Audio", types[0].Name);
		CollectionAssert.AreEqual(new[] { "*.wav", "*.ogg" }, types[0].Patterns!.ToArray());
		CollectionAssert.AreEqual(new[] { "*" }, types[1].Patterns!.ToArray());
	}

	[TestMethod]
	public void TheOpenOptions_OfTheDefaultOptions_ListEveryFile()
	{
		FilePickerOpenOptions picker = DialogService.CreateOpenOptions(OpenFilePickerOptions.Default, startFolder: null);

		Assert.IsNull(picker.FileTypeFilter);
		Assert.IsFalse(picker.AllowMultiple);
	}

	[TestMethod]
	public void TheSaveOptions_TakeTheDefaultExtensionWithoutItsDot_AndTheOverwriteQuestion()
	{
		FilePickerSaveOptions picker = DialogService.CreateSaveOptions(
			SaveFilePickerOptions.Default with
			{
				Title = "Save the catalog",
				InitialFileName = "catalog",
				DefaultExtension = ".xml",
				OverwritePrompt = false,
				Filters = [new FilePickerFilter("XML sound catalog", ["*.xml"])],
			},
			startFolder: null
		);

		Assert.AreEqual("Save the catalog", picker.Title);
		Assert.AreEqual("catalog", picker.SuggestedFileName);
		Assert.AreEqual("xml", picker.DefaultExtension);
		Assert.AreEqual(false, picker.ShowOverwritePrompt);
		Assert.HasCount(1, picker.FileTypeChoices!);
	}

	[TestMethod]
	public void TheFolderOptions_TakeTheTitleAndTheMode()
	{
		FolderPickerOpenOptions picker = DialogService.CreateFolderOptions(
			FolderPickerOptions.Default with { Title = "Choose the destination", AllowMultiple = true },
			startFolder: null
		);

		Assert.AreEqual("Choose the destination", picker.Title);
		Assert.IsTrue(picker.AllowMultiple);
	}

	[TestMethod]
	public async Task APickerOfAnApplicationWithNoWindow_FailsInsteadOfWaitingForOne()
	{
		var service = new DialogService(new DialogViewLocator());

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.PickOpenFilesAsync(owner: null));
		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.PickSaveFileAsync(owner: null));
		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.PickFolderAsync(owner: null));
	}
}
