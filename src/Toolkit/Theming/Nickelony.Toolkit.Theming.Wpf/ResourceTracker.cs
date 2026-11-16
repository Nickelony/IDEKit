using System.Runtime.CompilerServices;
using System.Windows;

namespace Nickelony.Toolkit.Theming.Wpf;

/// <summary>
/// Holds the attached properties that carry a resource reference for each key, and tells the sources of an element
/// when one changes.
/// </summary>
/// <remarks>
/// WPF re-evaluates a resource reference when a resource dictionary above the element changes,
/// and it never reports that to an object that is no element. An attached property per key holds the reference
/// on the element, and its change callback is the one notification. Every source that reads one key from one element
/// shares the property. The element holds its sources weakly, so a source that nothing else references is collected
/// and needs no cleanup.
/// </remarks>
internal static class ResourceTracker
{
	private static readonly object s_gate = new();
	private static readonly Dictionary<object, DependencyProperty> s_properties = [];

	private static readonly ConditionalWeakTable<
		DependencyObject,
		Dictionary<DependencyProperty, List<WeakReference<IResourceObserver>>>
	> s_observers = [];

	/// <summary>Subscribes an observer to the value of a resource key as an element resolves it.</summary>
	/// <param name="owner">The element whose resources, ancestors and application resolve the key.</param>
	/// <param name="key">The resource key.</param>
	/// <param name="observer">
	/// Told the resolved value, or <see langword="null"/> while no resource answers, now and after each change;
	/// held weakly.
	/// </param>
	internal static void Subscribe(FrameworkElement owner, object key, IResourceObserver observer)
	{
		DependencyProperty property = PropertyFor(key);
		Dictionary<DependencyProperty, List<WeakReference<IResourceObserver>>> byProperty = s_observers.GetOrCreateValue(owner);
		bool isFirst;

		lock (s_gate)
		{
			if (!byProperty.TryGetValue(property, out List<WeakReference<IResourceObserver>>? observers))
				byProperty[property] = observers = [];

			observers.RemoveAll(reference => !reference.TryGetTarget(out _));

			isFirst = observers.Count == 0;
			observers.Add(new WeakReference<IResourceObserver>(observer));
		}

		if (isFirst)
			owner.SetResourceReference(property, key);

		observer.Accept(owner.GetValue(property));
	}

	private static DependencyProperty PropertyFor(object key)
	{
		lock (s_gate)
		{
			if (!s_properties.TryGetValue(key, out DependencyProperty? property))
			{
				property = DependencyProperty.RegisterAttached(
					name: "Resource" + s_properties.Count,
					propertyType: typeof(object),
					ownerType: typeof(ResourceTracker),
					defaultMetadata: new PropertyMetadata(defaultValue: null, HandleValueChanged)
				);

				s_properties[key] = property;
			}

			return property;
		}
	}

	private static void HandleValueChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
	{
		List<IResourceObserver> alive = [];

		lock (s_gate)
		{
			if (
				!s_observers.TryGetValue(element, out Dictionary<DependencyProperty, List<WeakReference<IResourceObserver>>>? byProperty)
				|| !byProperty.TryGetValue(e.Property, out List<WeakReference<IResourceObserver>>? observers)
			)
			{
				return;
			}

			observers.RemoveAll(reference => !reference.TryGetTarget(out _));

			foreach (WeakReference<IResourceObserver> reference in observers)
			{
				if (reference.TryGetTarget(out IResourceObserver? target))
					alive.Add(target);
			}
		}

		foreach (IResourceObserver observer in alive)
			observer.Accept(e.NewValue);
	}
}
