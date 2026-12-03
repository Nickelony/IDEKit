using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Lsp.Protocol;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Lsp.Provider;

internal static class DocumentColorResponseParser
{
	/// <summary>Parses the colors of a <c>textDocument/documentColor</c> response into the shared model.</summary>
	/// <remarks>
	/// An entry without a usable range, or with a color that lacks a channel, is dropped individually.
	/// A channel beyond the range from 0 to 1 is clamped into it.
	/// </remarks>
	internal static IReadOnlyList<DocumentColor> ParseColors(IReadOnlyList<ColorInformationPayload>? response, RequestedDocument document)
	{
		if (response is null || response.Count == 0)
			return [];

		var colors = new List<DocumentColor>(response.Count);

		foreach (ColorInformationPayload payload in response)
		{
			if (
				ProtocolRangeConversion.TryGetOffsetRange(payload.Range, document.LineMap, out TextRange range)
				&& payload.Color is { } color
				&& TryGetColor(color, out RgbColor converted)
			)
			{
				colors.Add(new DocumentColor(range, converted));
			}
		}

		return colors;
	}

	/// <summary>
	/// Parses the presentations of a <c>textDocument/colorPresentation</c> response into the shared model.
	/// </summary>
	/// <param name="response">The presentations the server answered.</param>
	/// <param name="document">The document the request addressed.</param>
	/// <param name="colorRange">
	/// The range of the text that stood for the color, which a presentation without an edit replaces.
	/// </param>
	/// <remarks>
	/// A presentation without a label, or with an edit that has no usable range or text, is dropped individually,
	/// because a half-applied presentation would leave the document in a state the server did not mean.
	/// </remarks>
	internal static IReadOnlyList<ColorPresentation> ParsePresentations(
		IReadOnlyList<ColorPresentationPayload>? response,
		RequestedDocument document,
		TextRange colorRange
	)
	{
		if (response is null || response.Count == 0)
			return [];

		var presentations = new List<ColorPresentation>(response.Count);

		foreach (ColorPresentationPayload payload in response)
		{
			if (payload is not { Label: { Length: > 0 } label })
				continue;

			TextIncrementalEdit edit;

			if (payload.TextEdit is { } textEdit)
			{
				if (!TryGetEdit(textEdit, document, out edit))
					continue;
			}
			else
			{
				edit = new TextIncrementalEdit(colorRange, label);
			}

			if (!TryGetEdits(payload.AdditionalTextEdits, document, out IReadOnlyList<TextIncrementalEdit> additional))
				continue;

			presentations.Add(new ColorPresentation(label, edit) { AdditionalTextEdits = additional });
		}

		return presentations;
	}

	/// <summary>Converts a color to the protocol's color.</summary>
	/// <param name="color">The color to convert.</param>
	/// <returns>The color with its channels as numbers between 0 and 1.</returns>
	internal static ColorPayload ToPayload(RgbColor color) => new(Red: color.Red, Green: color.Green, Blue: color.Blue, Alpha: color.Alpha);

	private static bool TryGetColor(ColorPayload payload, out RgbColor color)
	{
		if (payload is { Red: { } red, Green: { } green, Blue: { } blue, Alpha: { } alpha } && !HasNaN(red, green, blue, alpha))
		{
			color = new RgbColor(Red: Clamp(red), Green: Clamp(green), Blue: Clamp(blue), Alpha: Clamp(alpha));
			return true;
		}

		color = default;
		return false;
	}

	private static bool HasNaN(double red, double green, double blue, double alpha) =>
		double.IsNaN(red) || double.IsNaN(green) || double.IsNaN(blue) || double.IsNaN(alpha);

	private static double Clamp(double channel) => Math.Clamp(channel, 0.0, 1.0);

	private static bool TryGetEdit(TextEditPayload payload, RequestedDocument document, out TextIncrementalEdit edit)
	{
		if (payload.NewText is { } newText && ProtocolRangeConversion.TryGetOffsetRange(payload.Range, document.LineMap, out TextRange range))
		{
			edit = new TextIncrementalEdit(range, newText);
			return true;
		}

		edit = default;
		return false;
	}

	private static bool TryGetEdits(
		IReadOnlyList<TextEditPayload>? payloads,
		RequestedDocument document,
		out IReadOnlyList<TextIncrementalEdit> edits
	)
	{
		if (payloads is null or { Count: 0 })
		{
			edits = [];
			return true;
		}

		var converted = new List<TextIncrementalEdit>(payloads.Count);

		foreach (TextEditPayload payload in payloads)
		{
			if (!TryGetEdit(payload, document, out TextIncrementalEdit edit))
			{
				edits = [];
				return false;
			}

			converted.Add(edit);
		}

		edits = converted;
		return true;
	}
}
