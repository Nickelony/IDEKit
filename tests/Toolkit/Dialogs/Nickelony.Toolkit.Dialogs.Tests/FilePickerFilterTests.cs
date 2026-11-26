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
	public void Parse_ReturnsNoFilterForAMissingOrBlankString(string? text) => Assert.IsEmpty(FilePickerFilter.Parse(text));

	[TestMethod]
	[DataRow("Images|*.png|Orphan")]
	[DataRow("Images")]
	[DataRow("Images|*.png|")]
	[DataRow("Images|*.png|All files|*.*|")]
	public void Parse_RefusesASegmentThatHasNoPartner_ForAnOddCountAndATrailingSeparator(string text)
	{
		var exception = Assert.ThrowsExactly<ArgumentException>(() => FilePickerFilter.Parse(text));

		Assert.AreEqual("nativeFilter", exception.ParamName);
	}

	[TestMethod]
	[DataRow("|*.png")]
	[DataRow("   |*.png")]
	[DataRow("Images|")]
	[DataRow("Images|;")]
	[DataRow("Images|*.png||*.jpg")]
	[DataRow("Images|*.png|All files|")]
	public void Parse_RefusesAnEntryWithABlankNameOrNoPattern(string text)
	{
		var exception = Assert.ThrowsExactly<ArgumentException>(() => FilePickerFilter.Parse(text));

		Assert.AreEqual("nativeFilter", exception.ParamName);
		Assert.IsInstanceOfType<ArgumentException>(exception.InnerException);
	}

	[TestMethod]
	public void Parse_TrimsTheNameAndTheSpacesAroundEachPattern()
	{
		IReadOnlyList<FilePickerFilter> filters = FilePickerFilter.Parse(" Sound | *.wav ; *.mp3 ;");

		Assert.AreEqual("Sound", filters[0].Name);
		CollectionAssert.AreEqual(new[] { "*.wav", "*.mp3" }, filters[0].Patterns.ToArray());
	}

	[TestMethod]
	public void TheConstructor_RefusesANameThatIsBlankOrHoldsAVerticalBar()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new FilePickerFilter(null!, ["*.png"]));
		Assert.ThrowsExactly<ArgumentException>(() => new FilePickerFilter(string.Empty, ["*.png"]));
		Assert.ThrowsExactly<ArgumentException>(() => new FilePickerFilter("   ", ["*.png"]));

		var exception = Assert.ThrowsExactly<ArgumentException>(() => new FilePickerFilter("Images|Pictures", ["*.png"]));

		Assert.AreEqual("name", exception.ParamName);
	}

	[TestMethod]
	public void TheConstructor_RefusesNoPatternAndAPatternTheNativeFilterCannotCarry()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new FilePickerFilter("Images", null!));
		Assert.ThrowsExactly<ArgumentException>(() => new FilePickerFilter("Images", []));
		Assert.ThrowsExactly<ArgumentException>(() => new FilePickerFilter("Images", [" "]));
		Assert.ThrowsExactly<ArgumentException>(() => new FilePickerFilter("Images", ["*.png|*.jpg"]));

		var exception = Assert.ThrowsExactly<ArgumentException>(() => new FilePickerFilter("Images", ["*.png;*.jpg"]));

		Assert.AreEqual("patterns", exception.ParamName);
	}

	[TestMethod]
	public void TheFilter_KeepsTheValidatedPatterns_WhenTheCallerChangesItsList()
	{
		List<string> patterns = ["*.png"];
		var filter = new FilePickerFilter("Images", patterns);

		patterns.Add("a|b");
		patterns.Clear();

		CollectionAssert.AreEqual(new[] { "*.png" }, filter.Patterns.ToArray());
		Assert.AreEqual("Images|*.png", filter.ToNativeFilter());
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
