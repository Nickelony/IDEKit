using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the layout source that a host creates before its window: US QWERTY until a source is attached, the events
/// of the attached source forwarded, and the handle that detaches it.
/// </summary>
[TestClass]
public sealed class DeferredKeyLayoutSourceTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void Current_BeforeASourceIsAttached_IsUsQwerty() => Assert.AreSame(KeyLayout.UsQwerty, new DeferredKeyLayoutSource().Current);

	[TestMethod]
	public void Attach_ASource_ReportsItsLayoutAndRaisesChangedOnce()
	{
		var deferred = new DeferredKeyLayoutSource();
		var keyboard = new FakeKeyboard(TestKeyLayouts.Azerty);

		int raised = 0;

		deferred.Changed += (_, _) => raised++;

		using IDisposable attachment = deferred.Attach(keyboard);

		Assert.AreSame(TestKeyLayouts.Azerty, deferred.Current);
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void Changed_OfTheAttachedSource_IsForwardedAndCurrentFollowsIt()
	{
		var deferred = new DeferredKeyLayoutSource();
		var keyboard = new FakeKeyboard(TestKeyLayouts.Qwerty);
		var seen = new List<KeyLayout>();

		using IDisposable attachment = deferred.Attach(keyboard);

		deferred.Changed += (_, _) => seen.Add(deferred.Current);

		keyboard.Switch(TestKeyLayouts.Azerty);

		Assert.AreSequenceEqual([TestKeyLayouts.Azerty], seen);
	}

	[TestMethod]
	public void Dispose_OfTheHandle_DetachesTheSourceAndRaisesChangedOnce()
	{
		var deferred = new DeferredKeyLayoutSource();
		var keyboard = new FakeKeyboard(TestKeyLayouts.Azerty);

		int raised = 0;

		IDisposable attachment = deferred.Attach(keyboard);

		deferred.Changed += (_, _) => raised++;

		attachment.Dispose();
		attachment.Dispose();

		Assert.AreSame(KeyLayout.UsQwerty, deferred.Current);
		Assert.AreEqual(1, raised, "The second disposal does nothing.");
		Assert.AreEqual(0, keyboard.SubscriberCount, "The detached source is no longer observed.");

		keyboard.Switch(TestKeyLayouts.Qwerty);

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void Attach_AnotherSource_ReplacesTheFirstAndTheHandleOfTheFirstDetachesNothing()
	{
		var deferred = new DeferredKeyLayoutSource();
		var first = new FakeKeyboard(TestKeyLayouts.Azerty);
		var second = new FakeKeyboard(TestKeyLayouts.Qwertz);

		int raised = 0;

		IDisposable firstAttachment = deferred.Attach(first);
		using IDisposable secondAttachment = deferred.Attach(second);

		deferred.Changed += (_, _) => raised++;

		Assert.AreEqual(0, first.SubscriberCount);
		Assert.AreSame(TestKeyLayouts.Qwertz, deferred.Current);

		firstAttachment.Dispose();
		first.Switch(TestKeyLayouts.Qwerty);

		Assert.AreSame(TestKeyLayouts.Qwertz, deferred.Current);
		Assert.AreEqual(0, raised, "The replaced source raises nothing and its handle detaches nothing.");

		second.Switch(TestKeyLayouts.Azerty);

		Assert.AreEqual(1, raised);
		Assert.AreSame(TestKeyLayouts.Azerty, deferred.Current);
	}

	[TestMethod]
	public void Attach_ANullSource_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new DeferredKeyLayoutSource().Attach(null!));

	[TestMethod]
	public async Task Service_CreatedBeforeTheSourceExists_BuildsItsShortcutTextAgainWhenTheSourceIsAttached()
	{
		var catalog = new KeyBindingCatalog([new KeyBindingDescriptor("Undo", KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.W, KeyModifiers.Control, KeyStrokeKind.Position))]);
		var deferred = new DeferredKeyLayoutSource();

		KeyBindingService service = KeyBindingService.Create(
			catalog,
			overridesStore: new RecordingOverrideStore(),
			initialOverrides: new KeyBindingOverrides(),
			options: new KeyBindingServiceOptions { LayoutSource = deferred }
		);

		var changed = new TaskCompletionSource<BindingsChangedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);

		service.BindingsChanged += (_, args) => changed.TrySetResult(args);

		Assert.AreEqual("Control+W", service.GetShortcutText("Undo"));

		using IDisposable attachment = deferred.Attach(new FakeKeyboard(TestKeyLayouts.Azerty));

		BindingsChangedEventArgs args = await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

		Assert.IsTrue(args.AffectsAllCommands);
		Assert.AreEqual("Control+Z", service.GetShortcutText("Undo"));
	}
}
