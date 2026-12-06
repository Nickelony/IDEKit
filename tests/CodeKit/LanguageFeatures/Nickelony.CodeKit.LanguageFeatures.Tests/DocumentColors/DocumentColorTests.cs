using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Testing;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DocumentColorTests
{
	[TestMethod]
	[DataRow(-0.01)]
	[DataRow(1.01)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	public void DocumentColor_RejectsAChannelThatIsNotBetweenZeroAndOne(double channel)
	{
		var range = new TextRange(0, 1);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new DocumentColor(range, new RgbColor(channel, 0.0, 0.0)));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new DocumentColor(range, new RgbColor(0.0, channel, 0.0)));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new DocumentColor(range, new RgbColor(0.0, 0.0, channel)));

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new DocumentColor(range, new RgbColor(Red: 0.0, Green: 0.0, Blue: 0.0, Alpha: channel))
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new DocumentColor(range, default) with { Color = new RgbColor(channel, 0.0, 0.0) }
		);
	}

	[TestMethod]
	public void DocumentColor_AcceptsTheBoundsOfTheRangeAndTheDefaultColor()
	{
		var color = new RgbColor(Red: 1.0, Green: 0.5, Blue: 0.0, Alpha: 0.0);

		Assert.AreEqual(color, new DocumentColor(new TextRange(2, 3), color).Color);
		Assert.AreEqual(default, new DocumentColor(new TextRange(2, 3), default).Color);
		Assert.AreEqual(default, default(DocumentColor).Color);
	}

	[TestMethod]
	public void DocumentColor_ComparesByRangeAndChannels()
	{
		var range = new TextRange(11, 7);

		Assert.AreEqual(
			new DocumentColor(range, RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0))),
			new DocumentColor(range, RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0)))
		);

		Assert.AreNotEqual(
			new DocumentColor(range, RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0))),
			new DocumentColor(range, RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 1)))
		);
	}

	[TestMethod]
	public void DocumentColorRequest_RejectsAMissingArgument()
	{
		DocumentUri documentUri = TestDocumentUris.Of("scripts/main.lua");

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DocumentColorRequest(null!, "text"));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DocumentColorRequest(documentUri, null!));
		Assert.AreEqual(new DocumentColorRequest(documentUri, "text"), new DocumentColorRequest(documentUri, "text"));
	}

	[TestMethod]
	public void ColorPresentationRequest_RejectsAMissingArgumentAndARangeBeyondTheText()
	{
		DocumentUri documentUri = TestDocumentUris.Of("scripts/main.lua");
		var color = RgbColor.FromArgb(ArgbColor.FromRgb(255, 0, 0));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new ColorPresentationRequest(documentUri: null!, documentText: "text", range: new TextRange(0, 1), color)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new ColorPresentationRequest(documentUri, documentText: null!, range: new TextRange(0, 1), color)
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new ColorPresentationRequest(documentUri, documentText: "text", range: new TextRange(2, 5), color)
		);

		var request = new ColorPresentationRequest(documentUri, documentText: "text", range: new TextRange(1, 3), color);

		Assert.AreEqual(new TextRange(1, 3), request.Range);
		Assert.AreEqual(color, request.Color);
		Assert.AreEqual(request, new ColorPresentationRequest(documentUri, documentText: "text", range: new TextRange(1, 3), color));
	}

	[TestMethod]
	[DataRow(-0.01)]
	[DataRow(1.01)]
	[DataRow(double.NaN)]
	public void ColorPresentationRequest_RejectsAChannelThatIsNotBetweenZeroAndOne(double channel)
	{
		DocumentUri documentUri = TestDocumentUris.Of("scripts/main.lua");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new ColorPresentationRequest(documentUri, documentText: "text", range: new TextRange(0, 1), color: new RgbColor(channel, 0.0, 0.0))
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new ColorPresentationRequest(
				documentUri,
				documentText: "text",
				range: new TextRange(0, 1),
				color: new RgbColor(Red: 0.0, Green: 0.0, Blue: 0.0, Alpha: channel)
			)
		);
	}

	[TestMethod]
	public void ColorPresentation_StoresTheLabelTheTextEditAndACopyOfTheAdditionalTextEdits()
	{
		var edit = new TextIncrementalEdit(new TextRange(1, 2), "#ff0000");
		List<TextIncrementalEdit> additional = [new TextIncrementalEdit(new TextRange(0, 0), "-- \n")];

		var presentation = new ColorPresentation("#ff0000", edit) { AdditionalTextEdits = additional };

		additional.Clear();

		Assert.AreEqual("#ff0000", presentation.Label);
		Assert.AreEqual(edit, presentation.TextEdit);
		Assert.HasCount(1, presentation.AdditionalTextEdits);
		Assert.IsEmpty(new ColorPresentation("x", edit).AdditionalTextEdits);
	}

	[TestMethod]
	public void ColorPresentation_RejectsAMissingOrEmptyLabel()
	{
		var edit = new TextIncrementalEdit(new TextRange(0, 0), "x");

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ColorPresentation(null!, edit));
		Assert.ThrowsExactly<ArgumentException>(() => _ = new ColorPresentation(string.Empty, edit));
	}

	[TestMethod]
	public void ColorPresentation_AssigningNullAdditionalTextEditsYieldsAnEmptyList()
	{
		var edit = new TextIncrementalEdit(new TextRange(0, 0), "x");

		// The setter accepts null ([AllowNull]); the ! only keeps the compiler from flagging the read of the property that follows.
		var presentation = new ColorPresentation("x", edit) { AdditionalTextEdits = null! };

		Assert.IsEmpty(presentation.AdditionalTextEdits);
	}

	[TestMethod]
	public void ColorPresentation_UsesReferenceEquality()
	{
		var edit = new TextIncrementalEdit(new TextRange(0, 0), "x");
		Assert.AreNotEqual(new ColorPresentation("x", edit), new ColorPresentation("x", edit));
	}
}
