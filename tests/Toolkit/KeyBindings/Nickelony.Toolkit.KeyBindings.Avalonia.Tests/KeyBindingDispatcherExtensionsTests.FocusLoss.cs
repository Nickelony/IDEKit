using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

public sealed partial class KeyBindingDispatcherExtensionsTests
{
	[TestMethod]
	public void CancelPendingChordOnFocusLoss_FocusLeavesTheScope_DiscardsThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new ChordRig();

			Assert.IsTrue(rig.Dispatcher.HasPendingChord);

			rig.Outside.Focus();

			Assert.IsFalse(rig.Dispatcher.HasPendingChord);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_FocusMovesWithinTheScope_KeepsThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new ChordRig();

			rig.AlsoInside.Focus();

			Assert.IsTrue(rig.Dispatcher.HasPendingChord);

			Assert.AreEqual(
				KeyStrokeDispatchOutcome.Dispatched,
				rig.Dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.F, AvaloniaKeyModifiers.Control), null)
			);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_FocusMovesIntoAContextMenuOfTheScope_KeepsThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new ChordRig();

			var item = new MenuItem { Header = "Item" };
			var menu = new ContextMenu { Items = { item } };

			menu.Open(rig.Inside);
			Dispatcher.UIThread.RunJobs();

			try
			{
				item.Focus();

				Assert.AreSame(item, TopLevel.GetTopLevel(rig.Window)?.FocusManager?.GetFocusedElement());
				Assert.IsTrue(rig.Dispatcher.HasPendingChord);
			}
			finally
			{
				menu.Close();
			}
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_FocusMovesIntoAFlyoutOfTheScope_KeepsThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new ChordRig();

			var content = new TextBox();
			var flyout = new Flyout { Content = content };

			flyout.ShowAt(rig.Inside);
			Dispatcher.UIThread.RunJobs();

			try
			{
				content.Focus();

				Assert.AreSame(content, TopLevel.GetTopLevel(rig.Window)?.FocusManager?.GetFocusedElement());
				Assert.IsTrue(rig.Dispatcher.HasPendingChord);
			}
			finally
			{
				flyout.Hide();
			}
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_FocusMovesIntoAContextMenuOfAStranger_DiscardsThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new ChordRig();

			var item = new MenuItem { Header = "Item" };
			var menu = new ContextMenu { Items = { item } };

			menu.Open(rig.Outside);
			Dispatcher.UIThread.RunJobs();

			try
			{
				item.Focus();
				Assert.IsFalse(rig.Dispatcher.HasPendingChord);
			}
			finally
			{
				menu.Close();
			}
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_WindowIsDeactivated_DiscardsThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new ChordRig();

			TestWindows.Deactivate(rig.Window);

			Assert.IsFalse(rig.Dispatcher.HasPendingChord);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_ScopeLeavesTheVisualTree_DiscardsThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new ChordRig();

			((StackPanel)rig.Window.Content!).Children.Remove(rig.Scope);
			Dispatcher.UIThread.RunJobs();

			Assert.IsFalse(rig.Dispatcher.HasPendingChord);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_AfterTheDisposal_LeavesThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new ChordRig();

			rig.Subscription.Dispose();
			rig.Outside.Focus();
			TestWindows.Deactivate(rig.Window);

			Assert.IsTrue(rig.Dispatcher.HasPendingChord);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_OnAChain_DiscardsThePendingChordOfTheDispatcherThatHoldsIt()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new ChordRig(asChain: true);

			Assert.IsTrue(rig.Chain!.HasPendingChord);

			rig.Outside.Focus();

			Assert.IsFalse(rig.Chain.HasPendingChord);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_NullArgument_Throws()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new ChordRig();

			Assert.ThrowsExactly<ArgumentNullException>(() => rig.Dispatcher.CancelPendingChordOnFocusLoss(null!));
			Assert.ThrowsExactly<ArgumentNullException>(() => ((IKeyBindingDispatcher)null!).CancelPendingChordOnFocusLoss(rig.Scope));
		});
	}

	private sealed class ChordRig : IDisposable
	{
		internal ChordRig(bool asChain = false)
		{
			Inside = new TextBox();
			AlsoInside = new TextBox();
			Outside = new TextBox();
			Scope = new StackPanel { Children = { Inside, AlsoInside } };
			Window = new Window { Content = new StackPanel { Children = { Scope, Outside } } };

			Window.Show();
			Inside.Focus();

			(KeyBindingDispatcher dispatcher, List<string> _, List<string> _) = CreateDispatcher(CreateChordService());

			Dispatcher = dispatcher;
			Chain = asChain ? new KeyBindingDispatcherChain([dispatcher]) : null;
			Subscription = ((IKeyBindingDispatcher?)Chain ?? dispatcher).CancelPendingChordOnFocusLoss(Scope);

			// The first stroke of the Control+K chords arms a chord.
			Assert.AreEqual(
				KeyStrokeDispatchOutcome.Pending,
				((IKeyBindingDispatcher?)Chain ?? dispatcher).HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control), null)
			);
		}

		internal Window Window { get; }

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
			Window.Close();
		}
	}
}
