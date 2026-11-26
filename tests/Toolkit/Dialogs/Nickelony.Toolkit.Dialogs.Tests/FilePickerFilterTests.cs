namespace Nickelony.Toolkit.Dialogs.Tests;

[TestClass]
public sealed class FilePickerFilterTests
{
	[TestMethod]
	public void Parse_ReadsEachPairOfANameAndItsPatterns()
	{
		IReadOnlyList<FilePickerFilter> filters = FilePickerFilter.Parse("Images (*.png)|*.png;*.jpg|All files|*.*");

		Assert.HasCount(2, filters);
		Assert.AreEqual("Images (*.png)", filters[0].Name);
		CollectionAssert.AreEqual(new[] { "*.png", "*.jpg" }, filters[0].Patterns.ToArray());
		Assert.AreEqual("All files", filters[1].Name);
		CollectionAssert.AreEqual(new[] { "*.*" }, filters[1].Patterns.ToArray());
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("Images|*.png|Orphan")]
	public void Parse_ReturnsNoFilterForAMissingBlankOrMalformedString(string? text) =>
		Assert.IsEmpty(FilePickerFilter.Parse(text));

	[TestMethod]
	public void Parse_TrimsTheNameAndTheSpacesAroundEachPattern()
	{
		IReadOnlyList<FilePickerFilter> filters = FilePickerFilter.Parse(" Sound | *.wav ; *.mp3 ;");

		Assert.AreEqual("Sound", filters[0].Name);
		CollectionAssert.AreEqual(new[] { "*.wav", "*.mp3" }, filters[0].Patterns.ToArray());
	}

	[TestMethod]
	public void ToNativeFilter_WritesTheFormThatParseReads()
	{
		var filter = new FilePickerFilter("Audio", ["*.wav", "*.ogg"]);

		Assert.AreEqual("Audio|*.wav;*.ogg", filter.ToNativeFilter());

		FilePickerFilter read = FilePickerFilter.Parse(filter.ToNativeFilter()).Single();

		Assert.AreEqual(filter.Name, read.Name);
		CollectionAssert.AreEqual(filter.Patterns.ToArray(), read.Patterns.ToArray());
	}
}
