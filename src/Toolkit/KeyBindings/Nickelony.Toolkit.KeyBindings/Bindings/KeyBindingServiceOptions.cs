using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Optional configuration for <see cref="KeyBindingService"/>.</summary>
public sealed record KeyBindingServiceOptions
{
	private IKeyDisplayTextFormatter _displayTextFormatter = KeyDisplayTextFormatter.Default;

	/// <summary>The formatter that renders key strokes and chords as display text.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// Defaults to <see cref="KeyDisplayTextFormatter.Default"/>, which renders the canonical <see cref="KeyCode"/>
	/// and <see cref="KeyModifiers"/> names and carries no desktop conventions. A host supplies desktop-convention text
	/// (for example <see cref="DesktopKeyDisplayTextFormatter"/>, WPF gesture text, or its own formatter) here.
	/// </remarks>
	public IKeyDisplayTextFormatter DisplayTextFormatter
	{
		get => _displayTextFormatter;
		init => _displayTextFormatter = value ?? throw new ArgumentNullException(nameof(DisplayTextFormatter));
	}

	/// <summary>
	/// Whether <see cref="IKeyBindingService.ApplyAsync"/> skips the store and the notification for a set that changes
	/// no binding.
	/// </summary>
	/// <remarks>
	/// Defaults to <see langword="false"/>: every successful apply writes an override
	/// entry and raises <see cref="IKeyBindingService.BindingsChanged"/>. A host whose binding loop applies the current
	/// set again sets it, so the settings document is not rewritten for nothing. An apply that changes no binding
	/// then returns <see cref="KeyBindingOutcome.Succeeded"/> and leaves no override entry behind, even when the set
	/// equals the catalog defaults.
	/// </remarks>
	public bool SuppressUnchangedApply { get; init; }

	/// <summary>
	/// The dispatcher that raises <see cref="IKeyBindingService.BindingsChanged"/>, or <see langword="null"/> to raise
	/// it on the thread that completes the mutation.
	/// </summary>
	/// <remarks>
	/// A host whose handler touches the UI passes the dispatcher of its UI thread, because a store
	/// that completes on the thread pool, such as <c>JsonKeyBindingOverrideStore</c>, would otherwise raise
	/// the event there. The service posts the event after it committed the mutation, so the operation does not wait
	/// for the handler and a handler that throws reaches the unhandled-exception path of the dispatcher.
	/// </remarks>
	public IUiDispatcher? Dispatcher { get; init; }

	/// <summary>
	/// The source of the active keyboard layout, or <see langword="null"/> to read <see cref="KeyLayout.UsQwerty"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The service hands the layout of the source to the validation, the conflict check
	/// and the shortcut text, so a stroke by position shows and collides as the key that the user finds
	/// at its place. When the source raises <see cref="IKeyLayoutSource.Changed"/>, the service builds the shortcut text
	/// again and raises <see cref="IKeyBindingService.BindingsChanged"/> for every command, and it rewrites no binding.
	/// </para>
	/// <para>
	/// The service subscribes through a weak handler, so a source that outlives a service does not keep it alive.
	/// A toolkit adapter supplies a source, and a host that creates the service before its window passes a
	/// <see cref="DeferredKeyLayoutSource"/> and attaches the source of the window once the window exists.
	/// </para>
	/// </remarks>
	public IKeyLayoutSource? LayoutSource { get; init; }

	/// <summary>
	/// The default options: the canonical display-text formatter, no layout source, no dispatcher,
	/// and every apply written.
	/// </summary>
	public static KeyBindingServiceOptions Default { get; } = new();
}
