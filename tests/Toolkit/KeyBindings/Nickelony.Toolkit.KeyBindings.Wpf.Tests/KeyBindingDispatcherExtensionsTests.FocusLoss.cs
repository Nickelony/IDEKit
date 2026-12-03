using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

public sealed partial class KeyBindingDispatcherExtensionsTests
{
	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_FocusLeavesTheScope_DiscardsThePendingChord()
	{
		using var host = new ChordTestHost();

		Assert.IsTrue(host.Dispatcher.HasPendingChord);

		host.Outside.Focus();

		Assert.IsFalse(host.Dispatcher.HasPendingChord);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_FocusMovesWithinTheScope_KeepsThePendingChord()
	{
		using var host = new ChordTestHost();

		host.AlsoInside.Focus();

		Assert.IsTrue(host.Dispatcher.HasPendingChord);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, host.Dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.F, Key.LeftCtrl), null));
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_FocusMovesIntoAContextMenuOfTheScope_KeepsThePendingChord()
	{
		using var host = new ChordTestHost();

		var item = new MenuItem { Header = "Item" };
		var menu = new ContextMenu { Items = { item }, PlacementTarget = host.Inside };

		menu.IsOpen = true;

		WpfToolkitTestHost.PumpDispatcher(host.Window.Dispatcher, System.Windows.Threading.DispatcherPriority.Background);

		try
		{
			Assert.IsTrue(item.Focus());
			Assert.AreSame(item, Keyboard.FocusedElement);
			Assert.IsTrue(host.Dispatcher.HasPendingChord);
		}
		finally
		{
			menu.IsOpen = false;
		}
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_WindowIsDeactivated_DiscardsThePendingChord()
	{
		using var host = new ChordTestHost();

		TestWindowActivation.Deactivate(host.Window);

		Assert.IsFalse(host.Dispatcher.HasPendingChord);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_ScopeIsUnloaded_DiscardsThePendingChord()
	{
		using var host = new ChordTestHost();

		((StackPanel)host.Window.Content).Children.Remove(host.Scope);
		WpfToolkitTestHost.PumpDispatcher(host.Window.Dispatcher, System.Windows.Threading.DispatcherPriority.Background);

		Assert.IsFalse(host.Dispatcher.HasPendingChord);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_AfterTheDisposal_LeavesThePendingChord()
	{
		using var host = new ChordTestHost();

		host.Subscription.Dispose();
		host.Outside.Focus();
		TestWindowActivation.Deactivate(host.Window);

		Assert.IsTrue(host.Dispatcher.HasPendingChord);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_OnAChain_DiscardsThePendingChordOfTheDispatcherThatHoldsIt()
	{
		using var host = new ChordTestHost(asChain: true);

		Assert.IsTrue(host.Chain!.HasPendingChord);

		host.Outside.Focus();

		Assert.IsFalse(host.Chain.HasPendingChord);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_FocusLeavesTheScope_ForgetsTheConsumedPressSoItsRepeatReachesTheControl()
	{
		using var host = new ChordTestHost();

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, host.Dispatcher.HandleKeyDown(CreateRepeat(Key.K, Key.LeftCtrl), null));

		host.Outside.Focus();

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, host.Dispatcher.HandleKeyDown(CreateRepeat(Key.K, Key.LeftCtrl), null));
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_WindowIsDeactivated_ForgetsTheConsumedPress()
	{
		using var host = new ChordTestHost();

		TestWindowActivation.Deactivate(host.Window);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, host.Dispatcher.HandleKeyDown(CreateRepeat(Key.K, Key.LeftCtrl), null));
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_FocusMovesWithinTheScope_StillConsumesTheRepeatOfThePress()
	{
		using var host = new ChordTestHost();

		host.AlsoInside.Focus();

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, host.Dispatcher.HandleKeyDown(CreateRepeat(Key.K, Key.LeftCtrl), null));
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void CancelPendingChordOnFocusLoss_OnAChain_ForgetsTheConsumedPressOfTheChain()
	{
		using var host = new ChordTestHost(asChain: true);

		host.Outside.Focus();

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, host.Chain!.HandleKeyDown(CreateRepeat(Key.K, Key.LeftCtrl), null));
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_NullArgument_Throws()
	{
		(KeyBindingDispatcher dispatcher, List<string> _, List<string> _) = CreateDispatcher();

		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.CancelPendingChordOnFocusLoss(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => ((IKeyBindingDispatcher)null!).CancelPendingChordOnFocusLoss(new Grid()));
	}

	private static KeyEventArgs CreateRepeat(Key key, params Key[] downModifierKeys)
	{
		KeyEventArgs args = TestKeyEvents.CreateKeyDown(key, downModifierKeys);

		WpfInternalsTestHelpers.MarkRepeat(args);

		return args;
	}

	private sealed class ChordTestHost : IDisposable
	{
		internal ChordTestHost(bool asChain = false)
		{
			Inside = new TextBox();
			AlsoInside = new TextBox();
			Outside = new TextBox();
			Scope = new StackPanel { Children = { Inside, AlsoInside } };

			Window = WpfToolkitTestHost.ShowInHostWindow(new StackPanel { Children = { Scope, Outside } });

			TestWindowActivation.Activate(Window);
			Assert.IsTrue(Inside.Focus());

			Assert.AreSame(Inside, Keyboard.FocusedElement);

			(KeyBindingDispatcher dispatcher, List<string> _, List<string> _) = CreateDispatcher(CreateChordService());
			IKeyBindingDispatcher target = asChain ? Chain = new KeyBindingDispatcherChain([dispatcher]) : dispatcher;

			Dispatcher = dispatcher;
			Subscription = target.CancelPendingChordOnFocusLoss(Scope);

			// The first stroke of the Control+K chords arms a chord.
			Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, target.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.K, Key.LeftCtrl), null));
		}

		internal HostWindow Window { get; }

		internal StackPanel Scope { get; }

		internal TextBox Inside { get; }

		internal TextBox AlsoInside { get; }

		internal TextBox Outside { get; }

		internal KeyBindingDispatcher Dispatcher { get; }

		internal KeyBindingDispatcherChain? Chain { get; }

		internal IDisposable Subscription { get; }

		public void Dispose()
		{
			Subscription.Dispose();
			Window.Dispose();
		}
	}
}
