using System.Runtime.CompilerServices;
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Themes;

/// <summary>
/// Gives the scroll bars inside one editor the size and the colors of the editor theme, and no other scroll bar
/// of the host.
/// </summary>
/// <remarks>
/// The scroll bar of the Fluent theme reads its size and its thumb
/// colors from resources that it names itself, and a resource that a style adds reaches every control of the host.
/// <see cref="EditorSurface.ApplyStyle"/> gives the editor one follower, which keeps those resources in the resources
/// of the editor in step with the keys of the editor theme, so a switch of the theme variant and a key that a host
/// overrides both reach the bars.
/// </remarks>
internal sealed class ScrollBarResourceFollower
{
	private const string SizeKey = "ScrollBarSize";
	private const double FallbackThickness = 14.0;

	private static readonly Brush s_fallbackThumbBrush = new ArgbColor(A: 0x66, R: 0x64, G: 0x64, B: 0x64).ToBrush();
	private static readonly Brush s_fallbackThumbHoverBrush = new ArgbColor(A: 0xB3, R: 0x64, G: 0x64, B: 0x64).ToBrush();
	private static readonly Brush s_fallbackThumbPressedBrush = new ArgbColor(A: 0x99, R: 0x00, G: 0x00, B: 0x00).ToBrush();

	private static readonly ConditionalWeakTable<TextEditor, ScrollBarResourceFollower> s_followers = [];

	private readonly TextEditor _editor;
	private readonly ThemeResourceSource<double> _thicknessSource;

	private readonly ThemeResourceSource<Brush> _thumbSource;
	private readonly ThemeResourceSource<Brush> _thumbHoverSource;
	private readonly ThemeResourceSource<Brush> _thumbPressedSource;

	private ScrollBarResourceFollower(TextEditor editor)
	{
		_editor = editor;

		_thicknessSource = new ThemeResourceSource<double>(editor, EditorResourceKeys.EditorSurfaceScrollBarThickness, FallbackThickness);
		_thumbSource = new ThemeResourceSource<Brush>(editor, EditorResourceKeys.EditorSurfaceScrollBarThumbBackground, s_fallbackThumbBrush);

		_thumbHoverSource = new ThemeResourceSource<Brush>(
			editor,
			EditorResourceKeys.EditorSurfaceScrollBarThumbBackgroundHover,
			s_fallbackThumbHoverBrush
		);

		_thumbPressedSource = new ThemeResourceSource<Brush>(
			editor,
			EditorResourceKeys.EditorSurfaceScrollBarThumbBackgroundPressed,
			s_fallbackThumbPressedBrush
		);

		_thicknessSource.Changed += (_, _) => Assign();
		_thumbSource.Changed += (_, _) => Assign();
		_thumbHoverSource.Changed += (_, _) => Assign();
		_thumbPressedSource.Changed += (_, _) => Assign();

		Assign();
	}

	/// <summary>
	/// Gives the scroll bars inside an editor the keys of the editor theme; the editor keeps one follower for as long
	/// as it lives.
	/// </summary>
	/// <param name="editor">The editor whose scroll bars get the size and the colors.</param>
	internal static void Follow(TextEditor editor) => s_followers.GetValue(editor, static view => new ScrollBarResourceFollower(view));

	private void Assign()
	{
		_editor.Resources[SizeKey] = Math.Max(0.0, _thicknessSource.Value);

		// The bar floats over the text with no track behind its thumb.
		_editor.Resources["ScrollBarTrackFill"] = Brushes.Transparent;
		_editor.Resources["ScrollBarTrackFillPointerOver"] = Brushes.Transparent;

		_editor.Resources["ScrollBarPanningThumbBackground"] = _thumbSource.Value;
		_editor.Resources["ScrollBarThumbBackgroundColor"] = _thumbSource.Value;
		_editor.Resources["ScrollBarThumbFillPointerOver"] = _thumbHoverSource.Value;
		_editor.Resources["ScrollBarThumbFillPressed"] = _thumbPressedSource.Value;
	}
}
