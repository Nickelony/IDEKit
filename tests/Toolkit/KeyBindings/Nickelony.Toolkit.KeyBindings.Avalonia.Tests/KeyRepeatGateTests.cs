using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

[TestClass]
public sealed class KeyRepeatGateTests
{
	[TestMethod]
	public void Admit_TheFirstPressOfAKey_IsAdmitted()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Admit_ARepeatedPressOfAHeldKey_IsIgnored()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			Assert.IsFalse(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			Assert.IsFalse(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void HandleKeyDown_HeldKeyOfARepeatingChordWithAGate_WaitsForASecondPress()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

			Assert.AreEqual(
				KeyStrokeDispatchOutcome.Pending,
				dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control), null, rig.Gate)
			);

			// The gate drops the repeats of the held key, which report the pending press and leave the buffered stroke waiting.
			Assert.AreEqual(
				KeyStrokeDispatchOutcome.Pending,
				dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control), null, rig.Gate)
			);

			Assert.IsTrue(dispatcher.HasPendingChord);
			Assert.IsEmpty(ran);

			rig.Release(Key.K);

			Assert.AreEqual(
				KeyStrokeDispatchOutcome.Dispatched,
				dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control), null, rig.Gate)
			);

			Assert.AreSequenceEqual([TestCommand.Find], ran);
		});
	}

	[TestMethod]
	public void Admit_APressAfterTheRelease_IsAdmitted()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			rig.Release(Key.A);

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Admit_TwoHeldKeys_AreTrackedApart()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.B)));

			rig.Release(Key.A);

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			Assert.IsFalse(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.B)));
		});
	}

	[TestMethod]
	public void Admit_AReleaseThatAnotherHandlerMarkedHandled_StillForgetsTheKey()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			// The window sits outside the scope, so its tunnel handler marks the release handled before the scope sees it.
			rig.Window.AddHandler(InputElement.KeyUpEvent, (_, e) => e.Handled = true, RoutingStrategies.Tunnel);

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			rig.Release(Key.A);

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Admit_AfterTheFocusLeavesTheScope_AdmitsTheHeldKeyAgain()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));

			rig.Outside.Focus();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Admit_AfterTheFocusMovesWithinTheScope_KeepsTheKeyHeld()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));

			rig.AlsoInside.Focus();

			Assert.IsFalse(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Admit_AReleaseThatGoesToAnotherWindowWhileTheFocusIsOutsideTheScope_ForgetsTheKey()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			var input = new TextBox();
			var popup = new Window { Content = input };

			// The focus is outside the scope when its command opens the popup, so the focus entering the popup is no focus loss of the scope.
			rig.Outside.Focus();
			popup.Show();
			input.Focus();

			try
			{
				Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));

				// The release goes to the popup, because it holds the focus.
				popup.KeyRelease(key: Key.A, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.None, keySymbol: null);

				Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			}
			finally
			{
				popup.Close();
			}
		});
	}

	[TestMethod]
	public void Admit_AReleaseInsideAContextMenuOfTheScope_ForgetsTheKey()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			var item = new MenuItem { Header = "Item" };
			var menu = new ContextMenu { Items = { item } };

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));

			menu.Open(rig.Inside);
			Dispatcher.UIThread.RunJobs();

			try
			{
				item.Focus();
				rig.Release(Key.A);
			}
			finally
			{
				menu.Close();
			}

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Admit_AReleaseInsideAFlyoutOfTheWindowScope_ForgetsTheKey()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			using var windowGate = new KeyRepeatGate(rig.Window);

			var content = new TextBox();
			var flyout = new Flyout { Content = content };

			Assert.IsTrue(windowGate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));

			flyout.ShowAt(rig.Inside);
			Dispatcher.UIThread.RunJobs();

			try
			{
				content.Focus();
				rig.Release(Key.A);
			}
			finally
			{
				flyout.Hide();
			}

			Assert.IsTrue(windowGate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Admit_AfterTheWindowIsDeactivated_AdmitsTheHeldKeyAgain()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));

			TestWindows.Deactivate(rig.Window);

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Admit_AfterTheScopeLeavesTheVisualTree_AdmitsTheHeldKeyAgain()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			// The focus is outside the scope, so the focus loss is not what forgets the key.
			rig.Outside.Focus();
			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));

			((StackPanel)rig.Window.Content!).Children.Remove(rig.Scope);
			Dispatcher.UIThread.RunJobs();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Admit_AfterTheScopeMovesToAnotherWindow_ResetsOnlyOnTheDeactivationOfThatWindow()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			var other = new Window();

			other.Show();

			((StackPanel)rig.Window.Content!).Children.Remove(rig.Scope);
			Dispatcher.UIThread.RunJobs();
			other.Content = rig.Scope;
			Dispatcher.UIThread.RunJobs();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));

			TestWindows.Deactivate(rig.Window);
			Assert.IsFalse(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)), "The first window no longer contains the scope.");

			TestWindows.Deactivate(other);
			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)), "The window that contains the scope was deactivated.");

			other.Content = null;
			other.Close();
		});
	}

	[TestMethod]
	public void Reset_ForgetsEveryHeldKey()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.B)));

			rig.Gate.Reset();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.B)));
		});
	}

	[TestMethod]
	public void Admit_AReleaseDeliveredAfterTheReset_LeavesTheOtherHeldKeysHeld()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			TestWindows.Deactivate(rig.Window);

			// B goes down after the reset, then the release of A that the focus loss delayed arrives.
			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.B)));
			rig.Release(Key.A);

			Assert.IsFalse(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.B)));
			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Admit_APressAfterTheReset_IsAdmittedOnceAndThenTreatedAsHeld()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			rig.Gate.Reset();

			Assert.IsTrue(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
			Assert.IsFalse(rig.Gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Dispose_DetachesEveryHandler_SoTheScopeAndTheWindowDoNotKeepTheGateAlive()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			WeakReference gate = CreateAndDisposeGate(rig.Scope);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.IsFalse(gate.IsAlive);
		});
	}

	[TestMethod]
	public void Admit_AfterTheDisposal_Throws()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			var gate = new KeyRepeatGate(rig.Scope);

			gate.Dispose();

			Assert.ThrowsExactly<ObjectDisposedException>(() => gate.Admit(TestKeyEvents.CreateKeyDown(Key.A)));
		});
	}

	[TestMethod]
	public void Dispose_Twice_DoesNotThrow()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			var gate = new KeyRepeatGate(rig.Scope);

			gate.Dispose();
			gate.Dispose();
		});
	}

	[TestMethod]
	public void Constructor_NullScope_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new KeyRepeatGate(null!));

	[TestMethod]
	public void Admit_NullEvent_Throws()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			Assert.ThrowsExactly<ArgumentNullException>(() => rig.Gate.Admit(null!));
		});
	}

	[TestMethod]
	public void HandleKeyDown_WithTheGate_DispatchesAHeldKeyOnce()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));

			// The repeats report the outcome of the press they repeat, so a host marks them handled, and the command does not run again.
			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));
			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));
			Assert.HasCount(1, ran);

			rig.Release(Key.S);

			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));
			Assert.HasCount(2, ran);
		});
	}

	[TestMethod]
	public void HandleKeyDown_RepeatOfAnUnboundKeyWithAGate_ReportsNotHandled()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

			static KeyEventArgs UnboundKeyDown() => TestKeyEvents.CreateKeyDown(Key.Q, AvaloniaKeyModifiers.Control);

			Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(UnboundKeyDown(), null, rig.Gate));
			Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(UnboundKeyDown(), null, rig.Gate));
			Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(UnboundKeyDown(), null, rig.Gate));
			Assert.IsEmpty(ran);
		});
	}

	[TestMethod]
	public void HandleKeyDown_RepeatWithTheOptionOff_ReportsNotHandled()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();
			var options = new KeyDownHandlingOptions { ConsumeRepeatOfConsumedPress = false };

			Assert.AreEqual(
				KeyStrokeDispatchOutcome.Dispatched,
				dispatcher.HandleKeyDown(e: SaveKeyDown(), context: null, repeatGate: rig.Gate, options)
			);

			Assert.AreEqual(
				KeyStrokeDispatchOutcome.NotHandled,
				dispatcher.HandleKeyDown(e: SaveKeyDown(), context: null, repeatGate: rig.Gate, options)
			);

			Assert.HasCount(1, ran);
		});
	}

	[TestMethod]
	public void HandleKeyDown_RepeatWhoseStrokeDiffersFromTheConsumedPress_ReportsNotHandled()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));

			// Control was released while S stayed down, so the repeat types an S instead of repeating the binding.
			Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(TestKeyEvents.CreateKeyDown(Key.S), null, rig.Gate));
			Assert.HasCount(1, ran);
		});
	}

	[TestMethod]
	public void HandleKeyDown_RepeatAfterTheReleaseOfAConsumedPress_IsANewPress()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));
			rig.Release(Key.S);

			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));
			Assert.HasCount(2, ran);
		});
	}

	[TestMethod]
	public void HandleKeyDown_RepeatOfAnUnconsumedPressAfterAConsumedOne_ReportsNotHandled()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));
			rig.Release(Key.S);

			// The same key without the binding's modifier is a new, unbound press whose repeats must reach the focused control.
			static KeyEventArgs Plain() => TestKeyEvents.CreateKeyDown(Key.S);

			Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Plain(), null, rig.Gate));
			Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(Plain(), null, rig.Gate));
			Assert.HasCount(1, ran);
		});
	}

	[TestMethod]
	public void HandleKeyDown_RepeatOfTheCompletingStrokeOfAChordWithAGate_ReportsDispatchedWithoutRunningTheCommandAgain()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();
			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher(CreateRepeatedStrokeService());

			static KeyEventArgs Stroke() => TestKeyEvents.CreateKeyDown(Key.K, AvaloniaKeyModifiers.Control);

			Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(Stroke(), null, rig.Gate));
			Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.HandleKeyDown(Stroke(), null, rig.Gate));

			rig.Release(Key.K);

			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Stroke(), null, rig.Gate));
			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(Stroke(), null, rig.Gate));
			Assert.AreSequenceEqual([TestCommand.Find], ran);
		});
	}

	[TestMethod]
	public void HandleKeyDown_ACommandThatResetsTheGate_LeavesTheNextPressOfTheKeyAdmitted()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			// The command moves the focus out of the scope, which resets the gate while the dispatcher is still running it.
			int runs = 0;

			(KeyBindingDispatcher dispatcher, List<string> _, List<string> _) = CreateDispatcher(run: _ =>
			{
				runs++;
				rig.Gate.Reset();
			});

			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));

			// The key was never released, but the reset forgot it, so this press is new and runs the command again.
			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));
			Assert.AreEqual(2, runs);
		});
	}

	[TestMethod]
	public void HandleKeyDown_WithoutAGate_DispatchesEveryPress()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();

		_ = dispatcher.HandleKeyDown(SaveKeyDown(), null);
		_ = dispatcher.HandleKeyDown(SaveKeyDown(), null, repeatGate: null);

		Assert.HasCount(2, ran);
	}

	[TestMethod]
	public void HandleKeyDown_AHandledEvent_DoesNotRecordTheKey()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			using var rig = new GateRig();

			(KeyBindingDispatcher dispatcher, List<string> ran, List<string> _) = CreateDispatcher();
			KeyEventArgs handled = SaveKeyDown();

			handled.Handled = true;

			Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.HandleKeyDown(handled, null, rig.Gate));
			Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.HandleKeyDown(SaveKeyDown(), null, rig.Gate));
			Assert.HasCount(1, ran);
		});
	}

	private static KeyEventArgs SaveKeyDown() => TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control);

	/// <summary>
	/// Creates a gate over the scope and disposes it, in a frame of its own so that no local keeps the gate reachable.
	/// </summary>
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference CreateAndDisposeGate(Control scope)
	{
		var gate = new KeyRepeatGate(scope);
		var reference = new WeakReference(gate);

		gate.Dispose();

		return reference;
	}

	/// <summary>
	/// A shown window whose content holds a scope of two text boxes and a text box outside the scope, and a gate
	/// over the scope.
	/// </summary>
	private sealed class GateRig : IDisposable
	{
		internal GateRig()
		{
			Inside = new TextBox();
			AlsoInside = new TextBox();
			Outside = new TextBox();
			Scope = new StackPanel { Children = { Inside, AlsoInside } };
			Window = new Window { Content = new StackPanel { Children = { Scope, Outside } } };

			Window.Show();
			Inside.Focus();
			Gate = new KeyRepeatGate(Scope);
		}

		internal Window Window { get; }

		internal StackPanel Scope { get; }

		internal TextBox Inside { get; }

		internal TextBox AlsoInside { get; }

		internal TextBox Outside { get; }

		internal KeyRepeatGate Gate { get; }

		/// <summary>Delivers the release of a key to the focused element of the window, as the platform does.</summary>
		internal void Release(Key key) => Window.KeyRelease(key, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.None, keySymbol: null);

		public void Dispose()
		{
			Gate.Dispose();
			Window.Close();
		}
	}
}
