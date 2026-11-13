#if AVALONIAEDIT
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;
using ResourceKey = string;
#else
using System.Windows;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
using ResourceKey = System.Windows.ComponentResourceKey;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia;

#else

namespace Nickelony.CodeKit.Editor.Wpf;

#endif // AVALONIAEDIT

/// <summary>The resource keys of the editor look, which a host overrides in the resources of the editor or of an ancestor.</summary>
/// <remarks>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named exactly as its key string.
/// A value that no resource defines falls back to the default that the property documents.
/// </remarks>
public static class EditorResourceKeys
{
	/// <summary>
	/// The opacity of the text that a diagnostic tags as unnecessary; a number from <c>0</c> to <c>1</c> that defaults to <c>0.5</c>.
	/// </summary>
	public static ResourceKey DiagnosticTagColorizerUnnecessaryOpacity { get; } =
		Create(typeof(DiagnosticTagColorizer), nameof(DiagnosticTagColorizerUnnecessaryOpacity));

	/// <summary>
	/// The brush of the line through the text that a diagnostic tags as deprecated; the line takes the color of the text when no resource defines it.
	/// </summary>
	public static ResourceKey DiagnosticTagColorizerDeprecatedStrikeBrush { get; } =
		Create(typeof(DiagnosticTagColorizer), nameof(DiagnosticTagColorizerDeprecatedStrikeBrush));

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself.
	private static ResourceKey Create(Type owner, string id)
	{
		if (!id.StartsWith(owner.Name, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{owner.Name}'.", nameof(id));

#if AVALONIAEDIT
		return id;
#else
		return new ComponentResourceKey(owner, id);
#endif // AVALONIAEDIT
	}
}
