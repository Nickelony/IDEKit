#if AVALONIA
using Avalonia;
using AvaloniaEdit;

namespace Nickelony.CodeKit.Editor.Avalonia.Themes;

#else
using System.Windows;
using ICSharpCode.AvalonEdit;

namespace Nickelony.CodeKit.Editor.Wpf.Themes;

#endif // AVALONIA

/// <summary>
/// Gives a text editor the look of the editor theme: its background, text, selection, line numbers,
/// current line and links.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The engine colors its editor from the colors of the system, and a theme style that ships in another assembly reaches
/// an engine type only when the code that creates the editor applies it.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="ApplyStyle"/> does that for the editor, its text area and its text view, so the keys
/// of <see cref="EditorResourceKeys"/> that start with the name of this class reach the editor and follow a switch
/// of the theme variant.
/// </description>
/// </item>
/// <item>
/// <description>
/// A property that the host sets on the editor, its text area or its text view outranks the style.
/// </description>
/// </item>
/// <item>
/// <description>
/// The border of the current line is the one part that a style cannot build, because a pen needs two keys
/// that follow a variant. <see cref="ApplyStyle"/> keeps it in step with the keys of the text view, and leaves a border
/// that the host assigned alone.
/// </description>
/// </item>
/// <item>
/// <description>
/// The height of a line is a property of the editor and no key, because the engine reads it for layout.
/// <see cref="GetLineHeightRatio"/> and <see cref="SetLineHeightRatio"/> read and set it.
/// </description>
/// </item>
/// </list>
/// </remarks>
public static class EditorSurface
{
#if AVALONIA
	/// <summary>Identifies the <c>LineHeightRatio</c> attached property.</summary>
	public static readonly AttachedProperty<double> LineHeightRatioProperty = AvaloniaProperty.RegisterAttached<TextEditor, double>(
		name: "LineHeightRatio",
		ownerType: typeof(EditorSurface),
		defaultValue: 0.0,
		validate: IsValidLineHeightRatio
	);

	static EditorSurface() => LineHeightRatioProperty.Changed.AddClassHandler<TextEditor>((editor, _) => ApplyLineHeightRatio(editor));
#else
	/// <summary>Identifies the <c>LineHeightRatio</c> attached property.</summary>
	public static readonly DependencyProperty LineHeightRatioProperty = DependencyProperty.RegisterAttached(
		name: "LineHeightRatio",
		propertyType: typeof(double),
		ownerType: typeof(EditorSurface),

		defaultMetadata: new PropertyMetadata(
			defaultValue: 0.0,

			(element, _) =>
			{
				if (element is TextEditor editor)
					ApplyLineHeightRatio(editor);
			}
		),

		validateValueCallback: value => IsValidLineHeightRatio((double)value)
	);
#endif // AVALONIA

	/// <summary>Applies the style of the editor theme to an editor, its text area and its text view.</summary>
	/// <param name="editor">The editor to style; the call has no effect on an editor that was styled already.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public static void ApplyStyle(TextEditor editor)
	{
		ArgumentNullException.ThrowIfNull(editor);

#if AVALONIA
		AddStyleClass(editor);
		AddStyleClass(editor.TextArea);
		AddStyleClass(editor.TextArea.TextView);
#else
		editor.SetResourceReference(FrameworkElement.StyleProperty, EditorResourceKeys.EditorSurfaceStyle);
		editor.TextArea.SetResourceReference(FrameworkElement.StyleProperty, EditorResourceKeys.EditorSurfaceTextAreaStyle);
		editor.TextArea.TextView.SetResourceReference(FrameworkElement.StyleProperty, EditorResourceKeys.EditorSurfaceTextViewStyle);
#endif // AVALONIA

		CurrentLineBorderFollower.Follow(editor.TextArea.TextView);

#if AVALONIA
		ScrollBarResourceFollower.Follow(editor);
#endif // AVALONIA
	}

#if AVALONIA
	private static void AddStyleClass(StyledElement element)
	{
		if (!element.Classes.Contains(EditorResourceKeys.EditorSurfaceStyleClass))
			element.Classes.Add(EditorResourceKeys.EditorSurfaceStyleClass);
	}
#endif // AVALONIA

	/// <summary>
	/// Returns the least height of a line of the editor as a multiple of its font size,
	/// or <c>0</c> while the engine decides.
	/// </summary>
	/// <param name="editor">The editor to read.</param>
	/// <returns>
	/// The ratio that was set; <c>0</c>, the default, leaves the height the font of the editor gives.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public static double GetLineHeightRatio(TextEditor editor)
	{
		ArgumentNullException.ThrowIfNull(editor);
		return (double)editor.GetValue(LineHeightRatioProperty);
	}

	/// <summary>Sets the least height of a line of the editor as a multiple of its font size.</summary>
	/// <param name="editor">The editor whose lines get the height.</param>
	/// <param name="value">The ratio, such as <c>1.35</c>; <c>0</c> gives the height back to the engine.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="value"/> is negative or is not a finite number.</exception>
	/// <remarks>
	/// A line is at least <paramref name="value"/> times the font size tall, so a font whose own line
	/// height is taller keeps it. The height follows a later change of the editor's font family, which a host makes
	/// when its settings change, and the font family of the editor stays what the host set.
	/// </remarks>
	public static void SetLineHeightRatio(TextEditor editor, double value)
	{
		ArgumentNullException.ThrowIfNull(editor);
		editor.SetValue(LineHeightRatioProperty, value);
	}

	private static bool IsValidLineHeightRatio(double value) => double.IsFinite(value) && value >= 0.0;

	private static void ApplyLineHeightRatio(TextEditor editor) => LineHeightSeam.Apply(editor, GetLineHeightRatio(editor));
}
