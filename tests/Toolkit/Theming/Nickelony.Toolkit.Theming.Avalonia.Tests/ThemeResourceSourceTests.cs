using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Nickelony.Toolkit.Theming.Avalonia.Tests;

/// <summary>
/// Covers the source that resolves a theme resource for an object that is no element: the fallback, the change event
/// and the theme variants.
/// </summary>
[TestClass]
public sealed class ThemeResourceSourceTests
{
	private const string Key = "ExampleBrush";

	private static readonly IBrush s_fallback = Brushes.Gray;

	[TestMethod]
	public void Value_BeforeTheOwnerIsAttached_IsTheFallbackWhenOnlyTheApplicationHoldsTheKey()
	{
		using var application = new ApplicationResource(Key, Brushes.Red);
		var source = new ThemeResourceSource<IBrush>(new Border(), Key, s_fallback);

		Assert.AreSame(s_fallback, source.Value);
	}

	[TestMethod]
	public void Value_AfterTheOwnerIsAttached_IsTheResourceOfTheApplication()
	{
		using var application = new ApplicationResource(Key, Brushes.Red);

		var owner = new Border();
		var source = new ThemeResourceSource<IBrush>(owner, Key, s_fallback);

		using (AvaloniaToolkitTestHost.ShowInHostWindow(owner))
			Assert.AreSame(Brushes.Red, source.Value);
	}

	[TestMethod]
	public void Changed_WhenTheOwnerIsAttached_IsRaisedOnce()
	{
		using var application = new ApplicationResource(Key, Brushes.Red);

		var owner = new Border();
		var source = new ThemeResourceSource<IBrush>(owner, Key, s_fallback);

		int raised = 0;

		source.Changed += (_, _) => raised++;

		using (AvaloniaToolkitTestHost.ShowInHostWindow(owner))
			Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void Value_WhenTheOwnerHoldsTheKey_IsTheResourceAtOnce()
	{
		var source = new ThemeResourceSource<IBrush>(new Border { Resources = { [Key] = Brushes.Red } }, Key, s_fallback);
		Assert.AreSame(Brushes.Red, source.Value);
	}

	[TestMethod]
	public void Changed_WhenTheThemeVariantSwitches_ReachesTheSourceWithoutANewRead()
	{
		var owner = new Border
		{
			Resources =
			{
				ThemeDictionaries =
				{
					[ThemeVariant.Light] = new ResourceDictionary { [Key] = Brushes.White },
					[ThemeVariant.Dark] = new ResourceDictionary { [Key] = Brushes.Black },
				},
			},
		};

		var scope = new ThemeVariantScope { RequestedThemeVariant = ThemeVariant.Light, Child = owner };

		var source = new ThemeResourceSource<IBrush>(owner, Key, s_fallback);

		using (AvaloniaToolkitTestHost.ShowInHostWindow(scope))
		{
			Assert.AreSame(Brushes.White, source.Value);

			scope.RequestedThemeVariant = ThemeVariant.Dark;
			AvaloniaToolkitTestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);

			Assert.AreSame(Brushes.Black, source.Value);
		}
	}

	[TestMethod]
	public void Value_WhenTheResourceHasAnotherType_IsTheFallback()
	{
		var owner = new Border { Resources = { [Key] = 4.5 } };
		var source = new ThemeResourceSource<IBrush>(owner, Key, s_fallback);

		using (AvaloniaToolkitTestHost.ShowInHostWindow(owner))
			Assert.AreSame(s_fallback, source.Value);
	}

	[TestMethod]
	public void ASourceThatNothingReferences_IsCollected_AndTheOwnerStillAttaches()
	{
		using var application = new ApplicationResource(Key, Brushes.Red);

		var owner = new Border();
		WeakReference dropped = CreateDroppedSource(owner);

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		Assert.IsFalse(dropped.IsAlive, "The element must not keep a source alive that nothing else references.");

		using (AvaloniaToolkitTestHost.ShowInHostWindow(owner))
			Assert.IsNotNull(TopLevel.GetTopLevel(owner));
	}

	// The source lives only in this frame, so the caller can check that the element did not keep it.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference CreateDroppedSource(Border owner) => new(new ThemeResourceSource<IBrush>(owner, Key, s_fallback));

	[TestMethod]
	public void TheSubscription_AfterTheSourceWasCollected_EndsAtTheNextChangeOfTheResource()
	{
		var resource = new RecordingObservable();

		WeakReference dropped = CreateDroppedSource(resource);

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		Assert.IsFalse(dropped.IsAlive);
		Assert.IsFalse(resource.IsDisposed, "Nothing has told the subscription that the source is gone.");

		resource.Push(Brushes.Blue);

		Assert.IsTrue(resource.IsDisposed, "The change that finds no source ends the subscription.");
	}

	[TestMethod]
	public void TheSubscription_WhileTheSourceLives_StaysAndDeliversTheChange()
	{
		var resource = new RecordingObservable();
		var source = new ThemeResourceSource<IBrush>(resource, s_fallback);

		resource.Push(Brushes.Blue);

		Assert.AreSame(Brushes.Blue, source.Value);
		Assert.IsFalse(resource.IsDisposed);

		GC.KeepAlive(source);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference CreateDroppedSource(RecordingObservable resource) => new(new ThemeResourceSource<IBrush>(resource, s_fallback));

	[TestMethod]
	public void Constructor_WithANullOwnerOrKey_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new ThemeResourceSource<IBrush>(null!, Key, s_fallback));
		Assert.ThrowsExactly<ArgumentNullException>(() => new ThemeResourceSource<IBrush>(new Border(), null!, s_fallback));
	}

	// Stands for the resource of an element: it records the observer of the source and whether the subscription ended.
	private sealed class RecordingObservable : IObservable<object?>
	{
		private IObserver<object?>? _observer;

		public bool IsDisposed { get; private set; }

		public void Push(object? value) => _observer!.OnNext(value);

		public IDisposable Subscribe(IObserver<object?> observer)
		{
			_observer = observer;
			return new Subscription(this);
		}

		private sealed class Subscription(RecordingObservable owner) : IDisposable
		{
			public void Dispose() => owner.IsDisposed = true;
		}
	}

	// Puts one key in the resources of the application, as a host's override does, and removes it again.
	private sealed class ApplicationResource : IDisposable
	{
		private readonly string _key;

		public ApplicationResource(string key, IBrush value)
		{
			_key = key;
			Application.Current!.Resources[key] = value;
		}

		public void Dispose() => Application.Current!.Resources.Remove(_key);
	}
}
