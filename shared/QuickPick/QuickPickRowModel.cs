using Nickelony.Toolkit.FuzzyMatching;
#if AVALONIA
using IconImage = Avalonia.Media.IImage;

namespace Nickelony.Toolkit.QuickPick.Avalonia;

#else
using IconImage = System.Windows.Media.ImageSource;

namespace Nickelony.Toolkit.QuickPick.Wpf;

#endif // AVALONIA

/// <summary>
/// What the template of a row of a <see cref="QuickPickBox"/> binds to: the text, the highlight runs,
/// the icon and the states of one row.
/// </summary>
/// <remarks>
/// <para>
/// The presenter creates one model for each <see cref="QuickPickRow"/> it shows, and a host that fills
/// a box itself creates them with the constructor. The runs and the icon are computed on first read, so a long
/// list pays only for the rows that the list realizes. A text, a description, a detail or a trailing text that is empty
/// reads as <see langword="null"/>, so a template hides its element with a test for <see langword="null"/>.
/// </para>
/// <para>
/// <see cref="QuickPickRowKind.Separator"/> and <see cref="QuickPickRowKind.Message"/> rows have a <see cref="Text"/>
/// and no item states.
/// </para>
/// </remarks>
public sealed class QuickPickRowModel
{
	private readonly Func<string, IconImage?>? _resolveIcon;

	private IReadOnlyList<(string Text, bool IsBold)>? _textRuns;
	private IReadOnlyList<(string Text, bool IsBold)>? _descriptionRuns;

	private IconImage? _icon;
	private bool _isIconResolved;

	/// <summary>
	/// Creates the model of a row, as the presenter does for each row it shows and as a host does for a box
	/// that no presenter drives, such as a preview or a test.
	/// </summary>
	/// <param name="row">The row to describe.</param>
	/// <param name="resolveIcon">
	/// Returns the image for the <see cref="QuickPickItem.IconKey"/> of an item,
	/// or <see langword="null"/> to resolve no icon. It runs on the UI thread, on the first read of <see cref="Icon"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="row"/> is <see langword="null"/>.</exception>
	public QuickPickRowModel(QuickPickRow row, Func<string, IconImage?>? resolveIcon = null)
	{
		ArgumentNullException.ThrowIfNull(row);

		Row = row;
		_resolveIcon = resolveIcon;
	}

	/// <summary>
	/// The row the model describes, which a template reads for anything the model does not repeat,
	/// such as <see cref="QuickPickItem.Tag"/>.
	/// </summary>
	public QuickPickRow Row { get; }

	/// <summary>What the row shows.</summary>
	public QuickPickRowKind Kind => Row.Kind;

	/// <summary>The label of an item, the text of a separator, or the text of the message.</summary>
	public string Text => Row.Item?.Label ?? Row.Message ?? Row.SeparatorLabel ?? string.Empty;

	/// <summary>
	/// The characters of <see cref="Text"/> cut into plain and bold runs at the highlight ranges of an item,
	/// which together hold the whole text.
	/// </summary>
	public IReadOnlyList<(string Text, bool IsBold)> TextRuns => _textRuns ??= HighlightSplitter.Split(Text, Row.Item?.LabelHighlights ?? []);

	/// <summary>The secondary text of an item, or <see langword="null"/> for none.</summary>
	public string? Description => NullIfEmpty(Row.Item?.Description);

	/// <summary>
	/// The characters of <see cref="Description"/> cut into plain and bold runs at its highlight ranges;
	/// empty for none.
	/// </summary>
	public IReadOnlyList<(string Text, bool IsBold)> DescriptionRuns =>
		_descriptionRuns ??= Description is { } description ? HighlightSplitter.Split(description, Row.Item?.DescriptionHighlights ?? []) : [];

	/// <summary>The line of further text below the label of an item, or <see langword="null"/> for none.</summary>
	public string? Detail => NullIfEmpty(Row.Item?.Detail);

	/// <summary>The text at the right edge of the row of an item, or <see langword="null"/> for none.</summary>
	public string? TrailingText => NullIfEmpty(Row.Item?.TrailingText);

	/// <summary>
	/// The image that the icon hook of the presenter returns for the item, or <see langword="null"/> when the item
	/// has no icon or the hook returns none.
	/// </summary>
	/// <remarks>
	/// The hook runs on the first read, on the UI thread of the host element, and its result is kept for the lifetime
	/// of the model.
	/// </remarks>
	public IconImage? Icon
	{
		get
		{
			if (!_isIconResolved)
			{
				_isIconResolved = true;
				_icon = Row.Item?.IconKey is { } iconKey ? _resolveIcon?.Invoke(iconKey) : null;
			}

			return _icon;
		}
	}

	/// <summary>Whether the label of the item is drawn struck through.</summary>
	public bool IsDeprecated => Row.Item is { IsDeprecated: true };

	/// <summary>Whether the item is disabled, so the row is dimmed as a whole.</summary>
	public bool IsDisabled => Row.Item is { IsEnabled: false };

	/// <summary>The text a screen reader announces for the row.</summary>
	public string AccessibleName => Row.AccessibleName;

	private static string? NullIfEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;
}
