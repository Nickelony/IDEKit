using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentColors;

/// <summary>
/// Represents one way to write a color in a document, such as a hexadecimal literal or a call that builds the color.
/// </summary>
/// <remarks>
/// The edits address the text of the request, and a host applies <see cref="TextEdit"/> together
/// with <see cref="AdditionalTextEdits"/> as one batch. Instances use reference equality.
/// </remarks>
public sealed class ColorPresentation
{
	private readonly IReadOnlyList<TextIncrementalEdit> _additionalTextEdits = [];

	/// <param name="label">The text the user reads in a list of presentations.</param>
	/// <param name="textEdit">The edit that writes the color, which replaces the text that stood for it.</param>
	/// <exception cref="ArgumentException"><paramref name="label"/> is empty.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	public ColorPresentation(string label, TextIncrementalEdit textEdit)
	{
		ArgumentException.ThrowIfNullOrEmpty(label);

		Label = label;
		TextEdit = textEdit;
	}

	/// <summary>The text the user reads in a list of presentations.</summary>
	public string Label { get; }

	/// <summary>The edit that writes the color.</summary>
	public TextIncrementalEdit TextEdit { get; }

	/// <summary>The edits that go with the presentation, such as one that adds an import; empty by default.</summary>
	/// <remarks>
	/// Assigning <see langword="null"/> yields an empty list, and the stored value is a defensive read-only snapshot.
	/// </remarks>
	[AllowNull]
	public IReadOnlyList<TextIncrementalEdit> AdditionalTextEdits
	{
		get => _additionalTextEdits;
		init => _additionalTextEdits = CollectionSnapshots.Capture(value, "additional text edits", nameof(AdditionalTextEdits));
	}
}
