using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.DocumentColors;

/// <summary>Represents one way to write a color in a document, such as a hexadecimal literal or a call that builds the color.</summary>
/// <remarks>
/// The edits address the text of the request, and a host applies <see cref="Edit"/> together with <see cref="AdditionalEdits"/> as one batch.
/// Instances use reference equality.
/// </remarks>
public sealed class ColorPresentation
{
	private readonly IReadOnlyList<TextIncrementalEdit> _additionalEdits = CollectionSnapshots.Empty<TextIncrementalEdit>();

	/// <param name="label">The text the user reads in a list of presentations.</param>
	/// <param name="edit">The edit that writes the color, which replaces the text that stood for it.</param>
	/// <exception cref="ArgumentException"><paramref name="label"/> is empty.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	public ColorPresentation(string label, TextIncrementalEdit edit)
	{
		ArgumentException.ThrowIfNullOrEmpty(label);

		Label = label;
		Edit = edit;
	}

	/// <summary>The text the user reads in a list of presentations.</summary>
	public string Label { get; }

	/// <summary>The edit that writes the color.</summary>
	public TextIncrementalEdit Edit { get; }

	/// <summary>The edits that go with the presentation, such as one that adds an import; empty by default.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public IReadOnlyList<TextIncrementalEdit> AdditionalEdits
	{
		get => _additionalEdits;
		init => _additionalEdits = CollectionSnapshots.Capture(value ?? throw new ArgumentNullException(nameof(value)), "additional edits", nameof(AdditionalEdits));
	}
}
