using Avalonia;
using AvaloniaEdit;

namespace Nickelony.CodeKit.Editor.Avalonia.Themes;

/// <summary>
/// Gives the text of an editor the line height of its ratio, through the line height factor of its options.
/// </summary>
/// <remarks>
/// The engine multiplies the line height of the font by <c>LineHeightFactor</c>, so the factor that gives a ratio
/// depends on the font. While the ratio is set, the seam recomputes the factor when the font changes or the options
/// object is replaced, and it puts back the factor the options held before the ratio took them over.
/// </remarks>
internal static class LineHeightSeam
{
	private static readonly AttachedProperty<LineHeightState?> s_stateProperty = AvaloniaProperty.RegisterAttached<TextEditor, LineHeightState?>(
		name: "LineHeightState",
		ownerType: typeof(LineHeightSeam),
		defaultValue: null
	);

	/// <summary>
	/// Applies the ratio to the editor, or gives the factor back to the options when the ratio is <c>0</c>.
	/// </summary>
	internal static void Apply(TextEditor editor, double ratio)
	{
		if (ratio > 0.0)
		{
			if (editor.GetValue(s_stateProperty) is null)
			{
				editor.SetValue(s_stateProperty, new LineHeightState());
				editor.PropertyChanged += HandlePropertyChanged;
			}
		}
		else if (editor.GetValue(s_stateProperty) is not null)
		{
			editor.PropertyChanged -= HandlePropertyChanged;
			Release(editor);
			editor.ClearValue(s_stateProperty);

			return;
		}

		Refresh(editor, ratio);
	}

	private static void HandlePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
	{
		if (sender is not TextEditor editor)
			return;

		if (
			e.Property == TextEditor.FontFamilyProperty
			|| e.Property == TextEditor.FontSizeProperty
			|| e.Property == TextEditor.FontStyleProperty
			|| e.Property == TextEditor.FontWeightProperty
			|| e.Property == TextEditor.FontStretchProperty
			|| e.Property == TextEditor.OptionsProperty
		)
		{
			Refresh(editor, EditorSurface.GetLineHeightRatio(editor));
		}
	}

	private static void Refresh(TextEditor editor, double ratio)
	{
		if (ratio <= 0.0 || editor.GetValue(s_stateProperty) is not { } state)
			return;

		TextEditorOptions options = editor.Options;

		// The options object is the host's own, so the factor it holds when the seam first sees it is the one to give back.
		if (!ReferenceEquals(state.Options, options))
		{
			Release(editor);

			state.Options = options;
			state.OriginalFactor = options.LineHeightFactor;
		}

		// The line height of the text view includes the factor now in force, so dividing it out leaves the height the font gives.
		double fontHeight = editor.TextArea.TextView.DefaultLineHeight / options.LineHeightFactor;

		if (fontHeight > 0.0)
			options.LineHeightFactor = Math.Max(state.OriginalFactor, ratio * editor.FontSize / fontHeight);
	}

	private static void Release(TextEditor editor)
	{
		if (editor.GetValue(s_stateProperty) is { Options: { } options } state)
			options.LineHeightFactor = state.OriginalFactor;
	}

	private sealed class LineHeightState
	{
		internal TextEditorOptions? Options { get; set; }
		internal double OriginalFactor { get; set; }
	}
}
