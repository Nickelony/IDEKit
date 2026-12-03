#if AVALONIA
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Avalonia;
using DialogOwner = Avalonia.Controls.TopLevel;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

#else
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;
using DialogOwner = System.Windows.Window;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

#endif // AVALONIA

/// <summary>Shows owners and dialogs, and reads their frames and buttons, for the shared tests of both toolkits.</summary>
internal static class DialogTestHelpers
{
	/// <summary>Shows an owner window that an overlay can show in; an environment without a window station is inconclusive.</summary>
	internal static Window ShowOwner()
	{
		var owner = new Window { Width = 400, Height = 300 };

#if AVALONIA
		owner.Show();
		Dispatcher.UIThread.RunJobs();
#else
		try
		{
			owner.Show();
			owner.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
		}
		catch (Win32Exception exception)
		{
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIA

		return owner;
	}

	/// <summary>
	/// Creates a value while the context of the UI thread is current, as an application creates a view model in a handler, so
	/// the value can post work back to the UI thread.
	/// </summary>
	internal static T CreateOnUiContext<T>(Func<T> create)
	{
#if AVALONIA
		return create();
#else
		SynchronizationContext? previous = SynchronizationContext.Current;

		SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

		try
		{
			return create();
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
		}
#endif // AVALONIA
	}

	/// <summary>Runs an action on a thread of the pool and waits for it, so a failure of the action fails the test.</summary>
	internal static void RunOnOtherThread(Action action) => Task.Run(action).GetAwaiter().GetResult();

	/// <summary>Creates a service whose owner resolver names the given window for every view model.</summary>
	internal static DialogService CreateService(DialogViewLocator locator, Window owner, DialogServiceOptions? options = null) =>
		new(locator, new FixedOwnerResolver(owner), options);

	/// <summary>Lets the pending work of the dispatcher run, which includes the load of a window that is shown.</summary>
	internal static void Pump(Window window)
	{
#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#else
		window.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
#endif // AVALONIA
	}

	/// <summary>Waits for the task of a dialog that ended, with the dispatcher pumped where the toolkit needs it.</summary>
	internal static T Await<T>(Task<T> task)
	{
#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#else
		Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
#endif // AVALONIA
		Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(5.0)), "The dialog did not end.");

		return task.Result;
	}

	/// <summary>Returns the dialog frames that the window holds, in an overlay or as its own content.</summary>
	internal static IReadOnlyList<DialogFrame> FramesIn(Window window)
	{
#if AVALONIA
		return [.. window.GetVisualDescendants().OfType<DialogFrame>()];
#else
		return [.. Nickelony.Testing.WpfToolkitTestHost.FindVisualDescendants<DialogFrame>(window)];
#endif // AVALONIA
	}

	/// <summary>Returns the overlays that the window holds.</summary>
	internal static IReadOnlyList<ModalOverlay> OverlaysIn(Window window)
	{
#if AVALONIA
		return [.. window.GetVisualDescendants().OfType<ModalOverlay>()];
#else
		return [.. Nickelony.Testing.WpfToolkitTestHost.FindVisualDescendants<ModalOverlay>(window)];
#endif // AVALONIA
	}

	/// <summary>Returns the test views that the window holds, in an overlay or as its own content.</summary>
	internal static IReadOnlyList<TestDialogView> ViewsIn(Window window)
	{
#if AVALONIA
		return [.. window.GetVisualDescendants().OfType<TestDialogView>()];
#else
		return [.. Nickelony.Testing.WpfToolkitTestHost.FindVisualDescendants<TestDialogView>(window)];
#endif // AVALONIA
	}

	/// <summary>Returns the window that holds a view, which is the window of a dialog that shows in a window of its own.</summary>
	internal static Window WindowOfView(TestDialogView view) =>
#if AVALONIA
		(Window)TopLevel.GetTopLevel(view)!;
#else
		Window.GetWindow(view)!;
#endif // AVALONIA

	/// <summary>Reports whether the window is still shown, which a close that a veto refused leaves it.</summary>
	internal static bool IsOpen(Window window) => window.IsVisible;

	/// <summary>
	/// Reports whether an element takes input: a button whose command cannot run is not live, and neither is an element behind
	/// a disabled one.
	/// </summary>
	internal static bool IsLive(Element element) =>
#if AVALONIA
		element.IsEffectivelyEnabled;
#else
		element.IsEnabled;
#endif // AVALONIA

	/// <summary>Returns the button of a frame that carries the roles, which the frame template gives its accept and cancel buttons.</summary>
	internal static Button ButtonOf(DialogFrame frame, ModalButtonRoles roles)
	{
#if AVALONIA
		IEnumerable<Button> buttons = frame.GetVisualDescendants().OfType<Button>();
#else
		IEnumerable<Button> buttons = Nickelony.Testing.WpfToolkitTestHost.FindVisualDescendants<Button>(frame);
#endif // AVALONIA

		return buttons.Single(button => ModalButtonBehavior.GetRoles(button) == roles);
	}

	/// <summary>Presses a button: it raises the click, and then runs the command of the button when the command can run.</summary>
	internal static void Click(Button button)
	{
#if AVALONIA
		button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
#else
		button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
#endif // AVALONIA

		if (button.Command is { } command && command.CanExecute(button.CommandParameter))
			command.Execute(button.CommandParameter);
	}

	/// <summary>
	/// Presses a key at an element the way the keyboard does, so the window or the overlay answers it as it answers a user.
	/// In WPF the element takes the focus first and the key goes through the input manager to the focused element, which
	/// reaches the default and cancel buttons of a window, and Avalonia raises the key at the element.
	/// </summary>
	internal static void PressKey(Element element, Key key)
	{
#if AVALONIA
		element.RaiseEvent(
			new KeyEventArgs
			{
				RoutedEvent = InputElement.KeyDownEvent,
				Key = key,
				Source = element,
			}
		);
#else
		_ = element.Focus();

		var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(element)!, timestamp: 0, key)
		{
			RoutedEvent = Keyboard.PreviewKeyDownEvent,
		};

		InputManager.Current.ProcessInput(args);
#endif // AVALONIA
	}

	/// <summary>Reads the data context of a view.</summary>
	internal static object? DataContextOf(object view) => ((Element)view).DataContext;

	/// <summary>Reports whether a button is shown, which the frame decides by the command of the button.</summary>
	internal static bool IsShown(Button button) =>
#if AVALONIA
		button.IsVisible;
#else
		button.Visibility == Visibility.Visible;
#endif // AVALONIA

	/// <summary>Returns the window of a dialog that the element is in, or <see langword="null"/> for an element of an overlay.</summary>
	internal static Window? DialogWindowOf(Element element) =>
#if AVALONIA
		TopLevel.GetTopLevel(element) as Window is { } window && window.GetType().Name == "ModalWindow" ? window : null;
#else
		Window.GetWindow(element) is { } window && window.GetType().Name == "ModalWindow" ? window : null;
#endif // AVALONIA

	private sealed class FixedOwnerResolver(Window owner) : IDialogOwnerResolver<DialogOwner>
	{
		public DialogOwner? Resolve(INotifyPropertyChanged viewModel) => owner;
	}
}
