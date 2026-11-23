using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using ResourceDictionary = Avalonia.Controls.IResourceDictionary;
using ScopeElement = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.Editor.Avalonia.Themes;

#else
using System.IO;
using System.Windows;
using Nickelony.CodeKit.Editor.Wpf.Media;
using ScopeElement = System.Windows.FrameworkElement;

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
/// The method writes only the keys that the map holds, and the map
/// of an imported theme holds the keys beside the editor (the breadcrumb bar, the sticky scroll strip, the popups,
/// the inline decorations and the Markdown renderer) only for the surfaces that the theme describes, so a host
/// that maps the others to its own palette keeps that mapping. The host disposes the handle of the previous theme
/// before it applies the next, which puts its own values back under every key that the next map does not name.
/// </description>
/// </item>
/// <item>
/// <description>
/// The resources of the application color every editor, and the resources of an element color the editors below it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The key holders of the language features and of the Markdown renderer are found by name, because their packages
/// reference this one. Three <see cref="DynamicDependencyAttribute"/> attributes keep the holders and their keys
/// in a trimmed application, which publishes without a trim warning when a package is absent, and a holder
/// whose assembly is present but cannot load is left out once, with a trace warning, instead of failing every call.
/// </description>
/// </item>
/// <item>
/// <description>A resource dictionary belongs to the thread of the UI, so the method runs there.</description>
/// </item>
/// </list>
/// </remarks>
public static class EditorThemeColorApplier
{
#if AVALONIA
	private const string Engine = "Avalonia";
#else
	private const string Engine = "Wpf";
#endif // AVALONIA

	private const string LanguageFeaturesAssembly = "Nickelony.CodeKit.LanguageFeatures." + Engine;
	private const string MarkdownAssembly = "Nickelony.CodeKit.Markdown." + Engine;
	private const string LanguageFeaturesHolder = LanguageFeaturesAssembly + ".LanguageFeaturesResourceKeys";
	private const string MarkdownHolder = MarkdownAssembly + ".MarkdownResourceKeys";

	private static readonly (string Assembly, string Holder)[] s_siblingHolders =
	[
		(LanguageFeaturesAssembly, "LanguageFeaturesResourceKeys"),
		(MarkdownAssembly, "MarkdownResourceKeys"),
	];

	// A holder that cannot be found or loaded is left out once, so the list is the same for every call.
	private static readonly Lazy<List<Type>> s_holders = new(() => FindHolders(ResolveType));

	private static readonly ConditionalWeakTable<object, Dictionary<object, List<WriteState>>> s_states = [];

	/// <summary>Writes each color of the map as a brush under its key.</summary>
	/// <param name="resources">The resources that receive the brushes.</param>
	/// <param name="colors">
	/// The colors keyed by the name of a key of <see cref="EditorResourceKeys"/>,
	/// of <c>LanguageFeaturesResourceKeys</c> or of <c>MarkdownResourceKeys</c>.
	/// </param>
	/// <returns>
	/// A handle that puts back what the write replaced in the dictionary itself and removes every other key it wrote,
	/// for each key that still holds the brush of this write; disposing it twice does nothing.
	/// </returns>
	/// <remarks>
	/// Handles of one dictionary can be disposed in any order. A handle that is disposed while a later one holds the
	/// key hands what it would put back to that later handle, and a value that the host writes under a key
	/// after the write stays.
	/// </remarks>
	public static IDisposable Apply(ResourceDictionary resources, IReadOnlyDictionary<string, ArgbColor> colors)
	{
		ArgumentNullException.ThrowIfNull(resources);
		ArgumentNullException.ThrowIfNull(colors);

		List<WriteState> states = [];

		foreach ((string name, ArgbColor color) in colors)
		{
			if (FindKey(name) is not { } key)
				continue;

			WriteState state = new(key, color.ToBrush(), HoldsOwn(resources, key, out object? previous), previous);

			StatesOf(resources, key).Add(state);
			resources[key] = state.Brush;
			states.Add(state);
		}

		return new Lease(resources, states);
	}

	/// <summary>
	/// Gives an element the current value of one theme key under the name of another key, so the content that the element
	/// shows reads the key of its own surface where it reads the other one.
	/// </summary>
	/// <param name="scope">The element whose resources receive the values, which has to be placed where its surface is drawn.</param>
	/// <param name="aliases">
	/// The name of each key to read from another key, mapped to the name of the key it takes its value from, as the names of the
	/// holders that <see cref="Apply"/> reads.
	/// </param>
	/// <remarks>
	/// <para>
	/// A key that the element cannot resolve is removed from its resources, so the content falls back to the key that
	/// the application gives it. A pair with a name that no holder carries is skipped.
	/// </para>
	/// <para>
	/// The value is a copy, which the call takes where the element is, so call it again after the element moves or the theme
	/// of the application changes. The content refreshes when its key is replaced.
	/// </para>
	/// </remarks>
	public static void AliasKeys(ScopeElement scope, IReadOnlyDictionary<string, string> aliases)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(aliases);

		foreach ((string name, string sourceName) in aliases)
		{
			if (FindKey(name) is not { } key || FindKey(sourceName) is not { } sourceKey)
				continue;

			object? value = Resolve(scope, sourceKey);

			if (value is null)
			{
				RemoveOwn(scope, key);
				continue;
			}

			if (!HoldsOwn(scope.Resources, key, out object? current) || !ReferenceEquals(current, value))
				scope.Resources[key] = value;
		}
	}

	// The packages of the language features and of the Markdown renderer reference this one, so their key holders are found by name. A
	// package that the application does not ship has no holder, and its names are skipped. The dependencies keep the holders and their
	// keys in a trimmed application, which the string of a name alone would not.
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(EditorResourceKeys))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, LanguageFeaturesHolder, LanguageFeaturesAssembly)]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, MarkdownHolder, MarkdownAssembly)]
	[UnconditionalSuppressMessage(
		"Trimming",
		"IL2035",
		Justification = "A package that the application does not ship has no assembly to resolve, and its keys are then skipped by name."
	)]
	internal static List<Type> FindHolders(Func<string, Type?> resolve)
	{
		List<Type> holders = [typeof(EditorResourceKeys)];

		foreach ((string assembly, string holder) in s_siblingHolders)
		{
			try
			{
				if (resolve($"{assembly}.{holder}, {assembly}") is { } type)
					holders.Add(type);
			}
			catch (Exception exception) when (exception is FileLoadException or BadImageFormatException)
			{
				// An assembly that is present but cannot load leaves its keys out, which the application would also miss without the package.
				Trace.TraceWarning($"The assembly {assembly} could not be loaded, so the colors of its keys are not applied: {exception.Message}");
			}
		}

		return holders;
	}

	[UnconditionalSuppressMessage(
		"Trimming",
		"IL2057",
		Justification = "The two holders that the name can resolve to are kept by the dependencies of FindHolders."
	)]
	private static Type? ResolveType(string assemblyQualifiedName) => Type.GetType(assemblyQualifiedName, throwOnError: false);

	[UnconditionalSuppressMessage(
		"Trimming",
		"IL2075",
		Justification = "Every type of the list is a holder whose public properties the dependencies of FindHolders keep."
	)]
	private static object? FindKey(string name)
	{
		foreach (Type holder in s_holders.Value)
		{
			if (holder.GetProperty(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is { } key)
				return key;
		}

		return null;
	}

#if AVALONIA
	private static object? Resolve(ScopeElement scope, object key) => scope.TryFindResource(key, scope.ActualThemeVariant, out object? value) ? value : null;
#else
	private static object? Resolve(ScopeElement scope, object key) => scope.TryFindResource(key);
#endif // AVALONIA

	private static void RemoveOwn(ScopeElement scope, object key)
	{
		if (!HoldsOwn(scope.Resources, key, out _))
			return;

#if AVALONIA
		_ = scope.Resources.Remove(key);
#else
		scope.Resources.Remove(key);
#endif // AVALONIA
	}

	// Only an entry of the dictionary itself counts, because a key that a merged dictionary supplies belongs to the host's own palette,
	// and a copy of it in this dictionary would hide the next swap of that palette. The Avalonia lookup already reads no merged dictionary.
	private static bool HoldsOwn(ResourceDictionary resources, object key, out object? value)
	{
#if AVALONIA
		return resources.TryGetValue(key, out value);
#else
		if (!resources.Keys.Cast<object>().Contains(key))
		{
			value = null;
			return false;
		}

		value = resources[key];
		return true;
#endif // AVALONIA
	}

	// The writes that are still live under a key, oldest first, so a handle that is disposed out of order can pass on what it would put back.
	private static List<WriteState> StatesOf(ResourceDictionary resources, object key)
	{
		Dictionary<object, List<WriteState>> byKey = s_states.GetOrCreateValue(resources);

		if (!byKey.TryGetValue(key, out List<WriteState>? states))
		{
			states = [];
			byKey[key] = states;
		}

		return states;
	}

	// One write of one key: the brush it wrote, and what the dictionary held under the key before it (Previous, when Existed).
	private sealed class WriteState(object key, object brush, bool existed, object? previous)
	{
		internal object Key { get; } = key;

		internal object Brush { get; } = brush;

		internal bool Existed { get; set; } = existed;

		internal object? Previous { get; set; } = previous;
	}

	private sealed class Lease(ResourceDictionary resources, List<WriteState> states) : IDisposable
	{
		private bool _isDisposed;

		public void Dispose()
		{
			if (_isDisposed)
				return;

			_isDisposed = true;

			for (int index = states.Count - 1; index >= 0; index--)
				Release(states[index]);
		}

		private void Release(WriteState state)
		{
			List<WriteState> live = StatesOf(resources, state.Key);
			int position = live.IndexOf(state);

			if (position < live.Count - 1)
			{
				// A later write holds the key, so what this one would put back is what that one puts back when it is disposed. That holds only
				// when the later write replaced this one's brush: when the host wrote or removed the key in between, the later write recorded
				// the host's value, which stays.
				WriteState next = live[position + 1];

				if (next.Existed && ReferenceEquals(next.Previous, state.Brush))
				{
					next.Existed = state.Existed;
					next.Previous = state.Previous;
				}
			}
			else if (HoldsOwn(resources, state.Key, out object? current) && ReferenceEquals(current, state.Brush))
			{
				if (state.Existed)
					resources[state.Key] = state.Previous;
				else
					resources.Remove(state.Key);
			}

			live.RemoveAt(position);
		}
	}
}
