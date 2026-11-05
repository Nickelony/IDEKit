using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
#if AVALONIAEDIT
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;
using CompletionPopup = AvaloniaEdit.CodeCompletion.CompletionWindow;
#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Editing;
#endif
#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif
/// <summary>Sets the width of a completion window to what its items need, within the configured limits.</summary>
/// <remarks>
/// The width is measured on every call, because the item template, the font and the chrome of the window can change between two opens and an in-place
/// refresh replaces the items.
/// </remarks>
internal sealed class CompletionWindowSizeApplier
{
	private readonly TextArea _textArea;
	private readonly Func<ICompletionData, (string Text, string? Detail)>? _getDisplayInfo;
	private readonly CompletionWindowOptions _options;

	/// <param name="textArea">The text area the window completes in.</param>
	/// <param name="getDisplayInfo">An optional callback that supplies the display text and detail of an item.</param>
	/// <param name="options">The sizing options.</param>
	internal CompletionWindowSizeApplier(
		TextArea textArea,
		Func<ICompletionData, (string Text, string? Detail)>? getDisplayInfo,
		CompletionWindowOptions options
	)
	{
		_textArea = textArea;
		_getDisplayInfo = getDisplayInfo;
		_options = options;
	}

	/// <summary>Sets the width of the window to the width its items require, within the configured limits.</summary>
	/// <param name="completionWindow">The window to size.</param>
	/// <param name="completionItems">The items the window shows.</param>
	internal void Apply(CompletionPopup completionWindow, ICompletionData[] completionItems)
	{
		ICompletionData[] widestItems = CompletionWindowSizing.SelectWidestItems(completionItems, _getDisplayInfo);

		double measuredWidth = CompletionSeam.MeasureRequiredWidth(
			window: completionWindow,
			textArea: _textArea,
			items: widestItems,
			maxHeight: _options.MaxHeight
		);

		CompletionSeam.SetContentWidth(completionWindow, CompletionWindowSizing.ClampWidth(measuredWidth, _options));
	}
}
