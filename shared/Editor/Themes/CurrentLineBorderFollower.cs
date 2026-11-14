using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Editor.Media;
#if AVALONIAEDIT
using Avalonia.Data;
using Avalonia.Media;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Themes;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Themes;

#endif // AVALONIAEDIT

/// <summary>
/// Keeps the current-line border of a text view in step with the keys of the editor theme, until a host assigns a border of its own.
/// </summary>
/// <remarks>
/// A style cannot build a pen from two keys that follow a switch of the theme variant, so <see cref="EditorSurface.ApplyStyle"/> gives the text
/// view one follower. The follower assigns its pen without taking the place of a host's, because a border that the host sets on the text view
/// outranks it.
/// </remarks>
internal sealed class CurrentLineBorderFollower
{
	private const double FallbackThickness = 1.0;

	private static readonly Brush s_fallbackBrush = new ArgbColor(A: 0xFF, R: 0xEE, G: 0xEE, B: 0xEE).ToBrush();

	private static readonly ConditionalWeakTable<TextView, CurrentLineBorderFollower> s_followers = new();

	private readonly TextView _textView;
	private readonly ThemeResourceSource<Brush> _brushSource;
	private readonly ThemeResourceSource<double> _thicknessSource;

#if !AVALONIAEDIT
	private Pen? _assigned;
#endif // AVALONIAEDIT

	private CurrentLineBorderFollower(TextView textView)
	{
		_textView = textView;

		_brushSource = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.EditorSurfaceCurrentLineOutlineBrush, s_fallbackBrush);
		_thicknessSource = new ThemeResourceSource<double>(textView, EditorResourceKeys.EditorSurfaceCurrentLineOutlineThickness, FallbackThickness);

		_brushSource.Changed += (_, _) => Assign();
		_thicknessSource.Changed += (_, _) => Assign();

		Assign();
	}

	/// <summary>Gives the text view the border of the keys; the text view keeps one follower for as long as it lives.</summary>
	/// <param name="textView">The text view whose current line gets the border.</param>
	internal static void Follow(TextView textView) => s_followers.GetValue(textView, static view => new CurrentLineBorderFollower(view));

	private void Assign()
	{
		// A host that sets a border keeps it, whichever of the two set it first.
		Pen pen = new(_brushSource.Value, Math.Max(0.0, _thicknessSource.Value));

#if AVALONIAEDIT
		_textView.SetValue(TextView.CurrentLineBorderProperty, pen, BindingPriority.Style);
#else
		// SetCurrentValue leaves a value that ReadLocalValue reports, so only a value other than the one assigned here is the host's.
		object local = _textView.ReadLocalValue(TextView.CurrentLineBorderProperty);

		if (local != DependencyProperty.UnsetValue && !ReferenceEquals(local, _assigned))
			return;

		if (pen.CanFreeze)
			pen.Freeze();

		_assigned = pen;
		_textView.SetCurrentValue(TextView.CurrentLineBorderProperty, pen);
#endif // AVALONIAEDIT
	}
}
