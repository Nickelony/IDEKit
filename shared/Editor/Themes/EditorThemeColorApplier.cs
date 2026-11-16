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
/// Each entry of the map names a key of <see cref="EditorResourceKeys"/> and gives its color, which the applier writes
/// as a solid brush under that key.
/// </description>
/// </item>
/// <item>
/// <description>
/// A name that is no key of the holder is skipped, so one map can serve the key holders of several packages.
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
	/// <summary>Writes each color of the map as a brush under its key.</summary>
	/// <param name="resources">The resources that receive the brushes.</param>
	/// <param name="colors">The colors keyed by the name of a key of <see cref="EditorResourceKeys"/>.</param>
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
			if (typeof(EditorResourceKeys).GetProperty(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is not { } key)
				continue;

			overwritten.Add(new OverwrittenEntry(key, Contains(resources, key, out object? previous), previous));
			resources[key] = color.ToBrush();
		}

		return new Lease(resources, overwritten);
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
