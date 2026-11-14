#if AVALONIAEDIT
using Avalonia.Media;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using ResourceKey = string;
#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;
using ResourceKey = System.Windows.ComponentResourceKey;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

#endif // AVALONIAEDIT

/// <summary>The text run style that a generator or a colorizer draws with until a host assigns one, whose foreground is a theme key.</summary>
/// <remarks>
/// The surface reads <see cref="Value"/> while it builds a line and redraws its text view when <see cref="Changed"/> is raised, so no build of a line
/// looks a resource up.
/// </remarks>
internal sealed class ThemedTextRunStyle
{
	private readonly ThemeResourceSource<Brush> _foreground;
	private readonly bool _isItalic;
	private readonly TextDecorationCollection? _decorations;

	/// <param name="owner">The text view whose resources resolve the key.</param>
	/// <param name="foregroundKey">The key of the foreground brush.</param>
	/// <param name="fallbackForeground">The brush while no resource answers the key.</param>
	/// <param name="isItalic">Whether the text is italic.</param>
	/// <param name="decorations">The text decorations of the style, or <see langword="null"/> for none.</param>
	internal ThemedTextRunStyle(TextView owner, ResourceKey foregroundKey, Brush fallbackForeground, bool isItalic, TextDecorationCollection? decorations = null)
	{
		_foreground = new ThemeResourceSource<Brush>(owner, foregroundKey, fallbackForeground);
		_isItalic = isItalic;
		_decorations = decorations;

		Value = Build();

		_foreground.Changed += (_, _) =>
		{
			Value = Build();
			Changed?.Invoke(this, EventArgs.Empty);
		};
	}

	/// <summary>Raised after <see cref="Value"/> changed, which a switch of the theme variant or an override causes.</summary>
	internal event EventHandler? Changed;

	/// <summary>The style for the foreground that the key resolves to now.</summary>
	internal TextRunStyle Value { get; private set; }

	private TextRunStyle Build() => new(Foreground: _foreground.Value, IsBold: false, IsItalic: _isItalic, TextDecorations: _decorations);
}
