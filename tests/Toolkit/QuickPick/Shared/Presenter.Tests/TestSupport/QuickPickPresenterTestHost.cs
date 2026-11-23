#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.QuickPick.Avalonia.Tests;

#else
using System.Windows.Controls;

namespace Nickelony.Toolkit.QuickPick.Wpf.Tests;

#endif

/// <summary>
/// Shows a host element and a second focusable control in a window, and builds a quick-pick controller and presenter
/// over a stub provider, so the presenter tests share one setup.
/// </summary>
/// <remarks>
/// The window is active, because the presenter closes its popup when the host window is inactive. The controller waits
/// a millisecond before it queries typed text, so a test that types pumps the dispatcher until the rows arrive.
/// A wait that times out names what it waited for and the state it found, including the stack of the call that closed
/// the session.
/// </remarks>
internal sealed class QuickPickPresenterTestHost : IDisposable
{
	/// <summary>
	/// The options of most tests: the defaults with a one-millisecond query delay and a short busy delay.
	/// </summary>
	internal static readonly QuickPickControllerOptions s_fastOptions = QuickPickControllerOptions.Default with
	{
		QueryDebounceDelay = TimeSpan.FromMilliseconds(1.0),
		BusyDelay = TimeSpan.FromMilliseconds(5.0),
	};

	private bool _wasOpen;
	private string? _lastClose;

	/// <param name="provider">The provider of the only mode.</param>
	/// <param name="configure">
	/// Sets the properties of the box before the session opens, or <see langword="null"/> to keep the theme defaults.
	/// </param>
	/// <param name="hooks">The hooks of the presenter, or <see langword="null"/> for none.</param>
	internal QuickPickPresenterTestHost(
		ScriptedQuickPickProvider provider,
		Action<QuickPickBox>? configure = null,
		QuickPickPresenterHooks? hooks = null
	)
	{
		Provider = provider;
		Host = new Border { Height = 300.0 };
		Other = new TextBox();
		Window = TestHost.ShowInHostWindow(CreateContent(Host, Other));

		TestWindowActivation.Activate(Window);

		TestHost.EnsureUiContext();

		Controller = new QuickPickController([new QuickPickMode(provider)], options: s_fastOptions);
		Controller.Changed += RecordClose;

		Presenter = new QuickPickPresenter(Host, Controller, hooks);

		configure?.Invoke(Presenter.Box);
	}

	internal ScriptedQuickPickProvider Provider { get; }

	/// <summary>The element the presenter places its popup against.</summary>
	internal Border Host { get; }

	/// <summary>A control that takes the keyboard focus away from the popup.</summary>
	internal TextBox Other { get; }

	internal HostWindow Window { get; }

	internal QuickPickController Controller { get; }

	internal QuickPickPresenter Presenter { get; }

	/// <summary>
	/// Opens a session and runs the dispatcher work that follows, such as the request for the keyboard focus.
	/// </summary>
	/// <param name="text">The text of the input.</param>
	internal void Open(string text = "")
	{
		Controller.Open(text);
		DispatcherTestHelpers.PumpUntilIdle();
	}

	/// <summary>Types a text into the input and pumps the dispatcher until the controller answered it.</summary>
	/// <param name="text">The new text of the input.</param>
	internal void Type(string text)
	{
		Presenter.Input.Text = text;

		PumpUntil($"the provider to receive the query '{text}'", () => Provider.Requests.Count > 0 && Provider.Requests[^1].Query == text);
		DispatcherTestHelpers.PumpUntilIdle();
	}

	/// <summary>
	/// Pumps the dispatcher until the condition holds, and when the wait times out, fails with what it waited
	/// for and the state it found.
	/// </summary>
	/// <param name="what">What the wait is for, in words that finish the sentence "Timed out waiting for".</param>
	/// <param name="condition">The condition to wait for.</param>
	/// <param name="timeout">The time to wait, or <see langword="null"/> for the default of the pump.</param>
	internal void PumpUntil(string what, Func<bool> condition, TimeSpan? timeout = null)
	{
		try
		{
			DispatcherTestHelpers.PumpUntil(condition, timeout);
		}
		catch (AssertFailedException exception)
		{
			throw new AssertFailedException($"Timed out waiting for {what}. {DescribeState()}", exception);
		}
	}

	/// <summary>
	/// Describes the session and the provider: whether the session is open, the last query that the provider received,
	/// and the stack of the call that closed the session last.
	/// </summary>
	internal string DescribeState()
	{
		string lastQuery = Provider.Requests.Count > 0 ? $"'{Provider.Requests[^1].Query}'" : "none";

		return $"The session is {(Controller.State.IsOpen ? "open" : "closed")}, the provider received {Provider.Requests.Count} queries "
			+ $"and the last one was {lastQuery}, and the last close came from: {_lastClose ?? "no close"}.";
	}

	/// <summary>
	/// Gives the labels of the rows the controller published, a separator shown as its text between dashes.
	/// </summary>
	internal IReadOnlyList<string> RowTexts =>
		[.. Controller.State.Rows.Select(row => row.Item is null ? $"--{row.SeparatorLabel}--" : row.Item.Label)];

	public void Dispose()
	{
		Presenter.Dispose();
		Controller.Changed -= RecordClose;
		Controller.Dispose();
		Window.Dispose();
	}

	// A session that closes by itself shows nothing by its effect alone, so the stack of the call that closed it is kept for the next failure.
	private void RecordClose(object? sender, EventArgs e)
	{
		bool isOpen = Controller.State.IsOpen;

		if (_wasOpen && !isOpen)
			_lastClose = $"{DateTime.UtcNow:HH:mm:ss.fff} UTC{Environment.NewLine}{Environment.StackTrace}";

		_wasOpen = isOpen;
	}

	private static StackPanel CreateContent(Border host, TextBox other)
	{
		var panel = new StackPanel();

		panel.Children.Add(host);
		panel.Children.Add(other);

		return panel;
	}
}
