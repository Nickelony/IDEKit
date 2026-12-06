using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text.Validation;
#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using System.Windows.Controls.Primitives;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>Groups the popup options and the settings that configure a <see cref="CompletionPresenter"/>.</summary>
/// <remarks>
/// <para>
/// Grouping them gives the presenter's constructor one presentation argument instead of one adjacent
/// argument per option. The popup options reject <see langword="null"/> and validate their own values
/// when they are assigned, and the tooltip delay and offset reject a negative or non-finite value, so a presentation
/// that exists is valid on its own. The presenter still rejects popup options whose maximum width cannot hold
/// the minimum content width plus the chrome, because only the constructor sees those members together.
/// </para>
/// <para>
/// The look of the popup and of the tooltip is a set of keys, which
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingEditorKeysGuide.md">the editor and drawn-surface keys guide</see>
/// describes.
/// </para>
/// </remarks>
public sealed record CompletionPresentationOptions
{
	private readonly CompletionPopupOptions _popupOptions = CompletionPopupOptions.Default;

	private readonly TimeSpan _commitResolveTimeout = TimeSpan.FromMilliseconds(250.0);
	private readonly TimeSpan _tooltipResolveDebounceDelay = TimeSpan.FromMilliseconds(120.0);

	private readonly double _tooltipHorizontalOffset = 10.0;

	/// <summary>The presentation with the default popup options and tooltip settings.</summary>
	public static CompletionPresentationOptions Default { get; } = new();

	/// <summary>
	/// The completion popup's sizing and behavior options; defaults to <see cref="CompletionPopupOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public CompletionPopupOptions PopupOptions
	{
		get => _popupOptions;
		init => _popupOptions = value ?? throw new ArgumentNullException(nameof(PopupOptions));
	}

	/// <summary>
	/// The side of the item list the tooltip is placed on; defaults to the right of the list, aligned with its top.
	/// </summary>
	/// <remarks>
	/// The presenter
	/// anchors the tooltip to the item list, not to the completion popup, and applies the placement unconditionally.
	/// <see cref="CompletionPresenterHooks.ConfigureTooltip"/> runs after it and can override the value.
	/// </remarks>
	public PlacementMode TooltipPlacement { get; init; } =
#if AVALONIA
		PlacementMode.RightEdgeAlignedTop;
#else
		PlacementMode.Right;
#endif // AVALONIA

	/// <summary>
	/// The horizontal offset between the item list and the tooltip, in device-independent pixels; defaults to 10.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not finite.</exception>
	public double TooltipHorizontalOffset
	{
		get => _tooltipHorizontalOffset;
		init => _tooltipHorizontalOffset = NumericValidation.ValidateFinite(value, nameof(TooltipHorizontalOffset));
	}

	/// <summary>The delay before the tooltip of the selected item is updated; defaults to 120 milliseconds.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// The delay debounces the description resolve after each selection change, so moving through the list quickly
	/// resolves only the item it stops on.
	/// </remarks>
	public TimeSpan TooltipResolveDebounceDelay
	{
		get => _tooltipResolveDebounceDelay;
		init => _tooltipResolveDebounceDelay = NumericValidation.ValidateNonNegative(value, nameof(TooltipResolveDebounceDelay));
	}

	/// <summary>
	/// Whether the engine narrows the list of the popup against the typed word, <see langword="true"/> by default.
	/// </summary>
	/// <remarks>
	/// The engine hides an item whose text its own match rejects, after the session
	/// kernel filtered the items. A host that keeps items the engine would reject, such as the subsequence
	/// matches of <see cref="CompletionFilter.FilterByFuzzyWord"/>, sets this option to <see langword="false"/>,
	/// so the list shows every item the kernel kept in the kernel's order. The engine selects its best match,
	/// and the first item when its match rejects every item.
	/// </remarks>
	public bool FilterList { get; init; } = true;

	/// <summary>
	/// Whether a character that the selected item declares as a commit character accepts the item
	/// while the character is typed; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// The presenter consults the selected item through <see cref="ICompletionCommitCharacters"/>:
	/// when the typed character is one of the item's declared characters, the item is committed
	/// and the character is typed in the same input step. Items that declare no characters, and hosts whose item
	/// mapping does not implement the interface, are unaffected; a host that wants the editor to never accept an item
	/// on a typed character sets this option to <see langword="false"/>.
	/// </remarks>
	public bool AcceptOnCommitCharacters { get; init; } = true;

	/// <summary>
	/// Whether a row of an item with no description shows the kind of the item at its right edge,
	/// <see langword="false"/> by default.
	/// </summary>
	/// <remarks>
	/// The kind shows in words, such as "enum member",
	/// in the place of the description that <see cref="CompletionItem.LabelDetails"/> would give, and an item
	/// of kind <see cref="CompletionItemKind.Generic"/> shows none. The setting applies to the rows that the default
	/// item mapping builds; an item factory of the host builds its own. The name that assistive technology announces
	/// carries the kind whether or not the row shows it.
	/// </remarks>
	public bool ShowKind { get; init; }

	/// <summary>
	/// The words that name the kind of an item in its row and in the name that assistive technology announces,
	/// or <see langword="null"/> for the English words of the kind, such as "enum member".
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host that shows its interface in another language assigns a function that returns the translated words. The
	/// function runs on the text area's thread, whenever a row or its name is read, and it returns non-blank text;
	/// <see langword="null"/> or blank text falls back to the English words. It receives every kind except
	/// <see cref="CompletionItemKind.Generic"/>, which neither the row nor the announced name puts in words.
	/// </para>
	/// <para>
	/// The setting applies to the rows that the default item mapping builds; an item factory of the host builds its own.
	/// </para>
	/// </remarks>
	public Func<CompletionItemKind, string>? DescribeKind { get; init; }

	/// <summary>
	/// Whether a single click on an item inserts it, <see langword="false"/> by default, where a double click
	/// inserts it.
	/// </summary>
	/// <remarks>
	/// A click selects the item whichever way the option is set, and the list never takes the keyboard focus
	/// from the editor. Enter, Tab and the commit characters insert the selected item either way.
	/// </remarks>
	public bool AcceptOnSingleClick { get; init; }

	/// <summary>
	/// How long a commit by Enter or Tab waits for the resolve of an item that needs one; defaults to 250 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Only an item
	/// with <see cref="CompletionItem.ResolveBeforeCommit"/> waits. When the bound passes first, the commit inserts
	/// the item as listed and the late resolve changes nothing. A value of <see cref="TimeSpan.Zero"/> never waits,
	/// as VS Code never does: it inserts the listed item at once.
	/// </remarks>
	public TimeSpan CommitResolveTimeout
	{
		get => _commitResolveTimeout;
		init => _commitResolveTimeout = NumericValidation.ValidateNonNegative(value, nameof(CommitResolveTimeout));
	}
}
