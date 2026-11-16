using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nickelony.Toolkit.Theming.Wpf.Tests;

/// <summary>
/// Covers the source that resolves a theme resource for an object that is no element: the fallback, the change event
/// and the overrides of an ancestor.
/// </summary>
[STATestClass]
public sealed class ThemeResourceSourceTests
{
	private const string Key = "ExampleBrush";

	private static readonly Brush s_fallback = new SolidColorBrush(Colors.Gray);

	[TestMethod]
	public void Value_WhenNoResourceAnswersTheKey_IsTheFallback()
	{
		var source = new ThemeResourceSource<Brush>(new Border(), Key, s_fallback);
		Assert.AreSame(s_fallback, source.Value);
	}

	[TestMethod]
	public void Value_WhenTheOwnerResolvesTheKey_IsTheResource()
	{
		Brush resource = new SolidColorBrush(Colors.Red);
		var owner = new Border { Resources = { [Key] = resource } };

		var source = new ThemeResourceSource<Brush>(owner, Key, s_fallback);

		Assert.AreSame(resource, source.Value);
	}

	[TestMethod]
	public void Value_WhenAnAncestorOverridesTheKey_IsTheOverride()
	{
		Brush resource = new SolidColorBrush(Colors.Green);

		var owner = new Border();
		var ancestor = new Border { Child = owner, Resources = { [Key] = resource } };

		var source = new ThemeResourceSource<Brush>(owner, Key, s_fallback);

		Assert.AreSame(resource, source.Value);
		GC.KeepAlive(ancestor);
	}

	[TestMethod]
	public void Changed_WhenTheResourceIsReplaced_IsRaisedOnceWithTheNewValue()
	{
		Brush light = new SolidColorBrush(Colors.White);
		Brush dark = new SolidColorBrush(Colors.Black);

		var owner = new Border { Resources = { [Key] = light } };

		var source = new ThemeResourceSource<Brush>(owner, Key, s_fallback);
		int raised = 0;

		source.Changed += (_, _) => raised++;
		owner.Resources[Key] = dark;

		Assert.AreEqual(1, raised);
		Assert.AreSame(dark, source.Value);
	}

	[TestMethod]
	public void Changed_WhenTheDictionaryOfAnAncestorSwitches_ReachesTheSourceWithoutANewRead()
	{
		Brush light = new SolidColorBrush(Colors.White);
		Brush dark = new SolidColorBrush(Colors.Black);

		var owner = new Border();

		var ancestor = new Border
		{
			Child = owner,
			Resources = new ResourceDictionary { [Key] = light },
		};

		var source = new ThemeResourceSource<Brush>(owner, Key, s_fallback);
		int raised = 0;

		source.Changed += (_, _) => raised++;
		ancestor.Resources = new ResourceDictionary { [Key] = dark };

		Assert.AreEqual(1, raised);
		Assert.AreSame(dark, source.Value);
	}

	[TestMethod]
	public void Value_WhenTheResourceHasAnotherType_IsTheFallback()
	{
		var owner = new Border { Resources = { [Key] = 4.5 } };

		var source = new ThemeResourceSource<Brush>(owner, Key, s_fallback);

		Assert.AreSame(s_fallback, source.Value);
	}

	[TestMethod]
	public void Value_ForANumberKey_IsTheNumber()
	{
		var owner = new Border { Resources = { [Key] = 2.5 } };

		var source = new ThemeResourceSource<double>(owner, Key, fallback: 1.0);

		Assert.AreEqual(2.5, source.Value);
	}

	[TestMethod]
	public void Changed_WhenTheResourceIsRemoved_ReturnsTheValueToTheFallback()
	{
		var owner = new Border { Resources = { [Key] = new SolidColorBrush(Colors.Red) } };

		var source = new ThemeResourceSource<Brush>(owner, Key, s_fallback);

		owner.Resources.Remove(Key);

		Assert.AreSame(s_fallback, source.Value);
	}

	[TestMethod]
	public void TwoSourcesOfOneKeyOnOneElement_BothFollowAChange()
	{
		Brush replacement = new SolidColorBrush(Colors.Blue);
		var owner = new Border { Resources = { [Key] = new SolidColorBrush(Colors.Red) } };

		var first = new ThemeResourceSource<Brush>(owner, Key, s_fallback);
		var second = new ThemeResourceSource<Brush>(owner, Key, s_fallback);

		owner.Resources[Key] = replacement;

		Assert.AreSame(replacement, first.Value);
		Assert.AreSame(replacement, second.Value);
	}

	[TestMethod]
	public void ASourceThatNothingReferences_IsCollected_AndAChangeStillReachesTheOthers()
	{
		Brush replacement = new SolidColorBrush(Colors.Blue);
		var owner = new Border { Resources = { [Key] = new SolidColorBrush(Colors.Red) } };

		var running = new ThemeResourceSource<Brush>(owner, Key, s_fallback);
		WeakReference dropped = CreateDroppedSource(owner);

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		Assert.IsFalse(dropped.IsAlive, "The element must not keep a source alive that nothing else references.");

		owner.Resources[Key] = replacement;

		Assert.AreSame(replacement, running.Value);
	}

	// The source lives only in this frame, so the caller can check that the element did not keep it.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference CreateDroppedSource(Border owner) => new(new ThemeResourceSource<Brush>(owner, Key, s_fallback));

	[TestMethod]
	public void Constructor_WithANullOwnerOrKey_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new ThemeResourceSource<Brush>(null!, Key, s_fallback));
		Assert.ThrowsExactly<ArgumentNullException>(() => new ThemeResourceSource<Brush>(new Border(), null!, s_fallback));
	}
}
