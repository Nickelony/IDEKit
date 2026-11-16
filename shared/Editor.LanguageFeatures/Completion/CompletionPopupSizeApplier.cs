using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
#if AVALONIA
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA
/// <summary>Sets the width of a completion popup to what its items need, within the configured limits.</summary>
/// <remarks>
/// The width is measured on every call, because the item template, the font and the chrome of the popup can change
/// between two opens and an in-place refresh replaces the items.
/// </remarks>
internal sealed class CompletionPopupSizeApplier
{
	private readonly TextArea _textArea;
	private readonly Func<ICompletionData, (string Text, string? Detail)>? _getDisplayInfo;
	private readonly CompletionPopupOptions _options;

	/// <param name="textArea">The text area the popup completes in.</param>
	/// <param name="getDisplayInfo">An optional callback that supplies the display text and detail of an item.</param>
	/// <param name="options">The sizing options.</param>
	internal CompletionPopupSizeApplier(
		TextArea textArea,
		Func<ICompletionData, (string Text, string? Detail)>? getDisplayInfo,
		CompletionPopupOptions options
	)
	{
		_textArea = textArea;
		_getDisplayInfo = getDisplayInfo;
		_options = options;
	}

	/// <summary>Sets the width of the popup to the width its items require, within the configured limits.</summary>
	/// <param name="completionPopup">The popup to size.</param>
	/// <param name="completionItems">The items the popup shows.</param>
	internal void Apply(CompletionPopup completionPopup, ICompletionData[] completionItems)
	{
		ICompletionData[] widestItems = CompletionPopupSizing.SelectWidestItems(completionItems, _getDisplayInfo);

		double measuredWidth = CompletionSeam.MeasureRequiredWidth(
			popup: completionPopup,
			textArea: _textArea,
			items: widestItems,
			maxHeight: _options.MaxHeight
		);

		CompletionSeam.SetContentWidth(completionPopup, CompletionPopupSizing.ClampWidth(measuredWidth, _options));
	}
}
