using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DocumentColorTests
{
	[TestMethod]
	public void RgbaColor_StoresTheChannels_AndDefaultsToOpaque()
	{
		var color = new RgbaColor(1.0, 0.5, 0.0);

		Assert.AreEqual(1.0, color.Red);
		Assert.AreEqual(0.5, color.Green);
		Assert.AreEqual(0.0, color.Blue);
		Assert.AreEqual(1.0, color.Alpha);
	}

	[TestMethod]
	[DataRow(-0.01)]
	[DataRow(1.01)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	public void RgbaColor_RejectsAChannelThatIsNotBetweenZeroAndOne(double channel)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new RgbaColor(channel, 0.0, 0.0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new RgbaColor(0.0, channel, 0.0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new RgbaColor(0.0, 0.0, channel));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new RgbaColor(red: 0.0, green: 0.0, blue: 0.0, alpha: channel));
	}

	[TestMethod]
	public void RgbaColor_ConvertsToBytesAndBackWithoutLoss()
	{
		for (int value = 0; value <= byte.MaxValue; value++)
		{
			var color = RgbaColor.FromBytes(red: (byte)value, green: (byte)(255 - value), blue: (byte)value, alpha: (byte)value);

			Assert.AreEqual((byte)value, color.RedByte);
			Assert.AreEqual((byte)(255 - value), color.GreenByte);
			Assert.AreEqual((byte)value, color.BlueByte);
			Assert.AreEqual((byte)value, color.AlphaByte);
		}

		Assert.AreEqual((byte)128, new RgbaColor(0.5, 0.0, 0.0).RedByte);
		Assert.AreEqual(byte.MaxValue, RgbaColor.FromBytes(1, 2, 3).AlphaByte);
	}

	[TestMethod]
	public void RgbaColor_ComparesByChannels() => Assert.AreEqual(RgbaColor.FromBytes(255, 128, 0), RgbaColor.FromBytes(255, 128, 0));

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
		var color = RgbaColor.FromBytes(255, 0, 0);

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
	public void ColorPresentation_StoresTheLabelTheEditAndACopyOfTheAdditionalEdits()
	{
		var edit = new TextIncrementalEdit(new TextRange(1, 2), "#ff0000");
		List<TextIncrementalEdit> additional = [new TextIncrementalEdit(new TextRange(0, 0), "-- \n")];

		var presentation = new ColorPresentation("#ff0000", edit) { AdditionalEdits = additional };

		additional.Clear();

		Assert.AreEqual("#ff0000", presentation.Label);
		Assert.AreEqual(edit, presentation.Edit);
		Assert.HasCount(1, presentation.AdditionalEdits);
		Assert.IsEmpty(new ColorPresentation("x", edit).AdditionalEdits);
	}

	[TestMethod]
	public void ColorPresentation_RejectsAMissingOrEmptyLabelAndMissingAdditionalEdits()
	{
		var edit = new TextIncrementalEdit(new TextRange(0, 0), "x");

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ColorPresentation(null!, edit));
		Assert.ThrowsExactly<ArgumentException>(() => _ = new ColorPresentation(string.Empty, edit));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ColorPresentation("x", edit) { AdditionalEdits = null! });
	}

	[TestMethod]
	public void ColorPresentation_UsesReferenceEquality()
	{
		var edit = new TextIncrementalEdit(new TextRange(0, 0), "x");
		Assert.AreNotEqual(new ColorPresentation("x", edit), new ColorPresentation("x", edit));
	}
}
