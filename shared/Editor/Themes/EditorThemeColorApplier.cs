using System.Reflection;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Nickelony.CodeKit.Editor.Avalonia.Media;
using ResourceDictionary = Avalonia.Controls.IResourceDictionary;

namespace Nickelony.CodeKit.Editor.Avalonia.Themes;

#else
using System.Windows;
using Nickelony.CodeKit.Editor.Wpf.Media;

namespace Nickelony.CodeKit.Editor.Wpf.Themes;

#endif // AVALONIA

/// <summary>
/// Writes a map of colors into the resources that the editor surfaces read, so an imported theme colors every editor
/// below them.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Each entry of the map names a key of one of the holders below and gives its color, which the applier writes
/// as a solid brush under that key.
/// </description>
/// </item>
/// <item>
/// <description>
/// A name that is no key of a holder is skipped.
/// The holders are <see cref="EditorResourceKeys"/> and, when the application ships the package,
/// the key holder of the language features and the one of the Markdown renderer, so one map colors the breadcrumb bar,
/// the sticky scroll strip, the hover, the completion popup and the rendered Markdown as well as the editor.
/// </description>
/// </item>
/// <item>
/// <description>
/// The drawn surfaces and the styles read the keys through the resources, so a surface follows the write
/// without a redraw by the host.
/// </description>
/// </item>
/// <item>
/// <description>
/// A write is an override of the theme files, as the theming guide describes, so it outranks the Light and Dark values
/// until the returned handle is disposed.
/// </description>
/// </item>
/// <item>
/// <description>
/// The method writes only the keys that the map holds, and the map of an imported theme holds the keys beside the editor
/// (the breadcrumb bar, the sticky scroll strip, the popups, the inline decorations and the Markdown renderer) only for the
/// surfaces that the theme describes, so a host that maps the others to its own palette keeps that mapping. The host disposes the handle of the previous theme before it applies the next,
/// which puts its own values back under every key that the next map does not name.
/// </description>
/// </item>
/// <item>
/// <description>
/// The resources of the application color every editor, and the resources of an element color the editors below it.
/// </description>
/// </item>
/// <item>
/// <description>A resource dictionary belongs to the thread of the UI, so the method runs there.</description>
/// </item>
/// </list>
/// </remarks>
public static class EditorThemeColorApplier
{
	private static readonly (string Package, string Holder)[] s_siblingHolders =
	[
		("LanguageFeatures", "LanguageFeaturesResourceKeys"),
		("Markdown", "MarkdownResourceKeys"),
	];

	private static readonly Lazy<List<Type>> s_holders = new(FindHolders);

	/// <summary>Writes each color of the map as a brush under its key.</summary>
	/// <param name="resources">The resources that receive the brushes.</param>
	/// <param name="colors">
	/// The colors keyed by the name of a key of <see cref="EditorResourceKeys"/>,
	/// of <c>LanguageFeaturesResourceKeys</c> or of <c>MarkdownResourceKeys</c>.
	/// </param>
	/// <returns>
	/// A handle that puts back what the write replaced and removes what it added; disposing it twice does nothing.
	/// </returns>
	public static IDisposable Apply(ResourceDictionary resources, IReadOnlyDictionary<string, ArgbColor> colors)
	{
		ArgumentNullException.ThrowIfNull(resources);
		ArgumentNullException.ThrowIfNull(colors);

		List<OverwrittenEntry> overwritten = [];

		foreach ((string name, ArgbColor color) in colors)
		{
			if (FindKey(name) is not { } key)
				continue;

			overwritten.Add(new OverwrittenEntry(key, Contains(resources, key, out object? previous), previous));
			resources[key] = color.ToBrush();
		}

		return new Lease(resources, overwritten);
	}

	// The packages of the language features and of the Markdown renderer reference this one, so their key holders are found by name. A
	// package that the application does not ship has no holder, and its names are skipped.
	private static List<Type> FindHolders()
	{
#if AVALONIA
		const string Engine = "Avalonia";
#else
		const string Engine = "Wpf";
#endif // AVALONIA

		List<Type> holders = [typeof(EditorResourceKeys)];

		foreach ((string package, string holder) in s_siblingHolders)
		{
			string assembly = $"Nickelony.CodeKit.{package}.{Engine}";

			if (Type.GetType($"{assembly}.{holder}, {assembly}", throwOnError: false) is { } type)
				holders.Add(type);
		}

		return holders;
	}

	private static object? FindKey(string name)
	{
		foreach (Type holder in s_holders.Value)
		{
			if (holder.GetProperty(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is { } key)
				return key;
		}

		return null;
	}

	private static bool Contains(ResourceDictionary resources, object key, out object? value)
	{
#if AVALONIA
		return resources.TryGetValue(key, out value);
#else
		value = resources.Contains(key) ? resources[key] : null;
		return resources.Contains(key);
#endif // AVALONIA
	}

	private readonly record struct OverwrittenEntry(object Key, bool Existed, object? Previous);

	private sealed class Lease(ResourceDictionary resources, List<OverwrittenEntry> overwritten) : IDisposable
	{
		private bool _isDisposed;

		public void Dispose()
		{
			if (_isDisposed)
				return;

			_isDisposed = true;

			for (int index = overwritten.Count - 1; index >= 0; index--)
			{
				OverwrittenEntry entry = overwritten[index];

				if (entry.Existed)
					resources[entry.Key] = entry.Previous;
				else
					resources.Remove(entry.Key);
			}
		}
	}
}
