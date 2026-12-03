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
			using var host = new ChordTestHost();

			Assert.IsTrue(host.Dispatcher.HasPendingChord);

			host.Outside.Focus();

			Assert.IsFalse(host.Dispatcher.HasPendingChord);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_FocusMovesWithinTheScope_KeepsThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var host = new ChordTestHost();

			host.AlsoInside.Focus();

			Assert.IsTrue(host.Dispatcher.HasPendingChord);

			Assert.AreEqual(
				KeyStrokeDispatchOutcome.Dispatched,
				host.Dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.F, AvaloniaKeyModifiers.Control), null)
			);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_FocusMovesIntoAContextMenuOfTheScope_KeepsThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var host = new ChordTestHost();

			var item = new MenuItem { Header = "Item" };
			var menu = new ContextMenu { Items = { item } };

			menu.Open(host.Inside);
			Dispatcher.UIThread.RunJobs();

			try
			{
				item.Focus();

				Assert.AreSame(item, TopLevel.GetTopLevel(host.Window)?.FocusManager?.GetFocusedElement());
				Assert.IsTrue(host.Dispatcher.HasPendingChord);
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
			using var host = new ChordTestHost();

			var content = new TextBox();
			var flyout = new Flyout { Content = content };

			flyout.ShowAt(host.Inside);
			Dispatcher.UIThread.RunJobs();

			try
			{
				content.Focus();

				Assert.AreSame(content, TopLevel.GetTopLevel(host.Window)?.FocusManager?.GetFocusedElement());
				Assert.IsTrue(host.Dispatcher.HasPendingChord);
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
			using var host = new ChordTestHost();

			var item = new MenuItem { Header = "Item" };
			var menu = new ContextMenu { Items = { item } };

			menu.Open(host.Outside);
			Dispatcher.UIThread.RunJobs();

			try
			{
				item.Focus();
				Assert.IsFalse(host.Dispatcher.HasPendingChord);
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
			using var host = new ChordTestHost();

			TestWindows.Deactivate(host.Window);

			Assert.IsFalse(host.Dispatcher.HasPendingChord);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_ScopeLeavesTheVisualTree_DiscardsThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var host = new ChordTestHost();

			((StackPanel)host.Window.Content!).Children.Remove(host.Scope);
			Dispatcher.UIThread.RunJobs();

			Assert.IsFalse(host.Dispatcher.HasPendingChord);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_AfterTheDisposal_LeavesThePendingChord()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var host = new ChordTestHost();

			host.Subscription.Dispose();
			host.Outside.Focus();
			TestWindows.Deactivate(host.Window);

			Assert.IsTrue(host.Dispatcher.HasPendingChord);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_OnAChain_DiscardsThePendingChordOfTheDispatcherThatHoldsIt()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var host = new ChordTestHost(asChain: true);

			Assert.IsTrue(host.Chain!.HasPendingChord);

			host.Outside.Focus();

			Assert.IsFalse(host.Chain.HasPendingChord);
		});
	}

	[TestMethod]
	public void CancelPendingChordOnFocusLoss_NullArgument_Throws()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var host = new ChordTestHost();

			Assert.ThrowsExactly<ArgumentNullException>(() => host.Dispatcher.CancelPendingChordOnFocusLoss(null!));
			Assert.ThrowsExactly<ArgumentNullException>(() => ((IKeyBindingDispatcher)null!).CancelPendingChordOnFocusLoss(host.Scope));
		});
	}

	private sealed class ChordTestHost : IDisposable
	{
		internal ChordTestHost(bool asChain = false)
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
