using Avalonia;
using Avalonia.Controls;
using Avalonia.Reactive;

namespace Nickelony.Toolkit.Theming.Avalonia;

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
/// which covers the time before the owner is attached to a visual root and a host that never included a theme.
/// The element reaches the source weakly, so a source that nothing references is collected, and its subscription ends
/// at the next change of the resource after that. The source must be used on the UI thread.
/// </para>
/// </remarks>
public sealed class ThemeResourceSource<T>
{
	private readonly T _fallback;

	/// <summary>Creates a source that reads one key through an element.</summary>
	/// <param name="owner">The element of the tree whose resources, ancestors and application resolve the key.</param>
	/// <param name="key">The resource key.</param>
	/// <param name="fallback">The value while no resource of type <typeparamref name="T"/> answers the key.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="owner"/>, <paramref name="key"/> or <paramref name="fallback"/> is <see langword="null"/>.
	/// </exception>
	public ThemeResourceSource(Control owner, string key, T fallback)
		: this(Observe(owner, key), fallback) { }

	// The seam of the constructor: the stream of values that the resource takes, which a test replaces.
	internal ThemeResourceSource(IObservable<object?> resource, T fallback)
	{
		ArgumentNullException.ThrowIfNull(resource);

		if (fallback is null)
			throw new ArgumentNullException(nameof(fallback));

		_fallback = fallback;
		Value = fallback;

		// The observable lives as long as the owner, so the callback reaches the source weakly and a source that nothing references is released.
		var weak = new WeakReference<ThemeResourceSource<T>>(this);

		IDisposable? subscription = null;

		subscription = resource.Subscribe(
			new AnonymousObserver<object?>(value =>
			{
				if (weak.TryGetTarget(out ThemeResourceSource<T>? target))
					target.Accept(value);
				else
					subscription?.Dispose();
			})
		);
	}

	/// <summary>
	/// Raised after <see cref="Value"/> changed, which a switch of the theme variant or an override causes.
	/// </summary>
	public event EventHandler? Changed;

	/// <summary>The resolved resource, or the fallback while no resource answers.</summary>
	public T Value { get; private set; }

	private static IObservable<object?> Observe(Control owner, string key)
	{
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(key);

		return owner.GetResourceObservable(key);
	}

	// Avalonia reports UnsetValue before the owner is attached and the value on attach, so UnsetValue is no answer.
	private void Accept(object? resolved)
	{
		T value = resolved is T typed && resolved != AvaloniaProperty.UnsetValue ? typed : _fallback;

		if (EqualityComparer<T>.Default.Equals(value, Value))
			return;

		Value = value;
		Changed?.Invoke(this, EventArgs.Empty);
	}
}
