using System.Windows;

namespace Nickelony.Toolkit.Theming.Wpf;

/// <summary>
/// Resolves a theme resource for an object that draws and is no element, caches the value, and raises one event
/// when it changes.
/// </summary>
/// <typeparam name="T">The type of the resource, such as a brush or a <see cref="double"/>.</typeparam>
/// <remarks>
/// <para>
/// A renderer, a colorizer, a generator or a margin paints from fields, so it reads <see cref="Value"/> in its draw
/// call and invalidates its layer when <see cref="Changed"/> is raised. The source resolves the key through an element
/// of the tree, so a switch of the theme variant, an override in the resources of an ancestor and an override
/// in the resources of the application all reach it, and no draw call looks a resource up.
/// </para>
/// <para>
/// <see cref="Value"/> is the fallback while no resource answers the key or the resource has another type,
/// which is how a host that never merged a theme still sees the surface. The element holds the source weakly,
/// so a source that nothing references is collected and needs no cleanup. The source must be used on the thread
/// of its owner.
/// </para>
/// </remarks>
public sealed class ThemeResourceSource<T> : IResourceObserver
{
	private readonly T _fallback;

	/// <summary>Creates a source that reads one key through an element.</summary>
	/// <param name="owner">The element of the tree whose resources, ancestors and application resolve the key.</param>
	/// <param name="key">
	/// The resource key, which is a <see cref="ComponentResourceKey"/> for a key of a theme dictionary.
	/// </param>
	/// <param name="fallback">The value while no resource of type <typeparamref name="T"/> answers the key.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="owner"/>, <paramref name="key"/> or <paramref name="fallback"/> is <see langword="null"/>.
	/// </exception>
	public ThemeResourceSource(FrameworkElement owner, object key, T fallback)
	{
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(key);

		if (fallback is null)
			throw new ArgumentNullException(nameof(fallback));

		_fallback = fallback;
		Value = fallback;
		ResourceTracker.Subscribe(owner, key, this);
	}

	/// <summary>
	/// Raised after <see cref="Value"/> changed, which a switch of the theme variant or an override causes.
	/// </summary>
	public event EventHandler? Changed;

	/// <summary>The resolved resource, or the fallback while no resource answers.</summary>
	public T Value { get; private set; }

	void IResourceObserver.Accept(object? resolved)
	{
		T value = resolved is T typed ? typed : _fallback;

		if (EqualityComparer<T>.Default.Equals(value, Value))
			return;

		Value = value;
		Changed?.Invoke(this, EventArgs.Empty);
	}
}
