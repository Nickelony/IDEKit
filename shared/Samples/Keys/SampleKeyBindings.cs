using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.Settings.KeyBindings;
using KeyModifiers = Nickelony.Toolkit.KeyBindings.KeyModifiers;
#if AVALONIA
using Avalonia.Input;
using Nickelony.Toolkit.KeyBindings.Avalonia;
using FocusScope = Avalonia.Input.InputElement;
#else
using System.Windows;
using System.Windows.Input;
using Nickelony.Toolkit.KeyBindings.Wpf;
using FocusScope = System.Windows.FrameworkElement;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Maps the strokes of the sample to its commands through two dispatchers that share one catalog and one overrides file.
/// </summary>
/// <remarks>
/// A chain tries the dispatchers in order. The editor tier answers while an editor has the focus, and the window tier
/// answers anywhere for the commands that act on the window.
/// The window passes every key press to <see cref="HandleKeyDown"/>, so the tabs can open
/// and close without the bindings following them. Go Back and Go Forward also bind the places of the two bracket keys,
/// which sit left and right of each other on every layout, so the pair stays under the same fingers where a layout
/// types the brackets through AltGr.
/// </remarks>
internal sealed class SampleKeyBindings
{
	private readonly JsonKeyBindingOverrideStore _overridesStore;
	private readonly KeyBindingCatalog _catalog;
	private readonly KeyBindingService _service;
	private readonly DesktopKeyDisplayTextFormatter _formatter;
	private readonly KeyTextParser _parser;
	private readonly KeyBindingDispatcherChain _chain;
	private readonly ModifierDoubleTapDetector _doubleTaps = new();
	private readonly DeferredKeyLayoutSource _layout = new();

	/// <param name="overridesStore">
	/// The store that supplies the saved overrides and persists each change; a rejected file leaves the catalog
	/// defaults in force.
	/// </param>
	/// <param name="dispatcher">
	/// The dispatcher of the UI thread, on which the service raises <see cref="BindingsChanged"/>.
	/// </param>
	/// <param name="isEditorFocused">Tells whether the editor of the active pane has the keyboard focus.</param>
	/// <param name="runsAnywhere">
	/// Tells whether a command acts on the window, so its shortcut works wherever the focus is.
	/// </param>
	/// <param name="canRun">
	/// Tells whether a command can start now; the sample passes the check of its command runner.
	/// </param>
	/// <param name="run">
	/// Starts a command by its identifier. The sample passes the line that connects the dispatchers
	/// to its command runner.
	/// </param>
	internal SampleKeyBindings(
		JsonKeyBindingOverrideStore overridesStore,
		IUiDispatcher dispatcher,
		Func<bool> isEditorFocused,
		Func<string, bool> runsAnywhere,
		Func<string, bool> canRun,
		Action<string> run
	)
	{
		_overridesStore = overridesStore;
		PrimaryModifierProfile primary = PrimaryModifierProfile.ForCurrentPlatform;

		// WPF's gesture converter names the punctuation keys (OemPeriod), so the sample heads render the platform's labels instead.
		KeyDisplayProfile profile = KeyDisplayProfile.ForCurrentPlatform;

		_formatter = new DesktopKeyDisplayTextFormatter(profile);

		// The shortcut editor shows this profile's text and reads it back, so a typed `Ctrl+/` or a displayed `Num 0` parses.
		_parser = profile.CreateParser();

		_catalog = new KeyBindingCatalog(CreateDescriptors(primary));

		// The store reads one small file. The load runs on the pool, so it cannot resume on the UI thread that waits for it, and the service
		// posts BindingsChanged to the dispatcher because the store completes saves on the pool.
		KeyBindingOverrides saved = Task.Run(() => overridesStore.LoadAsync(CancellationToken.None)).GetAwaiter().GetResult();

		_service = KeyBindingService.Create(
			catalog: _catalog,
			overridesStore,
			initialOverrides: saved,

			options: new KeyBindingServiceOptions
			{
				DisplayTextFormatter = _formatter,
				Dispatcher = dispatcher,
				LayoutSource = _layout,
			}
		);

		// A tier consumes a stroke only for the commands that can run, which the dispatcher also asks for the first stroke of a chord. A command that
		// is unavailable, such as an editing command with no tab open, lets the stroke through to the next tier.
		_chain = new KeyBindingDispatcherChain([
			new KeyBindingDispatcher(_service, new KeyBindingDispatcherHooks(commandId => isEditorFocused() && canRun(commandId), run)),
			new KeyBindingDispatcher(_service, new KeyBindingDispatcherHooks(commandId => runsAnywhere(commandId) && canRun(commandId), run)),
		]);
	}

#if AVALONIA
	/// <summary>
	/// The gate that ignores the repeat of a key still held, because Avalonia reports no auto-repeat flag.
	/// </summary>
	/// <remarks>The window sets it.</remarks>
	internal KeyRepeatGate? RepeatGate { get; set; }
#endif

	/// <summary>Raised after a rebinding or a reset changed what a command shows as its shortcut.</summary>
	internal event EventHandler<BindingsChangedEventArgs>? BindingsChanged
	{
		add => _service.BindingsChanged += value;
		remove => _service.BindingsChanged -= value;
	}

	/// <summary>
	/// Tells that the overrides file was rejected, which leaves the default bindings in force and the file untouched,
	/// or is <see langword="null"/> while the file is in use.
	/// </summary>
	/// <remarks>
	/// A rejected file is read once, when the service starts, so a rebinding or a reset is refused with this notice
	/// until the user fixes or removes the file and restarts the sample.
	/// </remarks>
	internal string? RejectionNotice =>
		_overridesStore.RejectionReason is { } reason
			? $"The default shortcuts apply, and {SampleFiles.KeyBindingsFileName} stays as it is, because it was rejected: {reason}"
			: null;

	/// <summary>
	/// The commands of the sample with their default bindings; the catalog of commands joins
	/// them by <see cref="KeyBindingDescriptor.CommandId"/>.
	/// </summary>
	internal IReadOnlyList<KeyBindingDescriptor> Descriptors => _catalog.Descriptors;

	/// <summary>
	/// Returns each identifier of the catalog that no known command has, which the sample checks when it starts.
	/// </summary>
	/// <param name="knownIds">The identifiers of the commands the sample can run.</param>
	internal IReadOnlyList<string> FindUnknownCommands(IEnumerable<string> knownIds) => _catalog.FindUnknownCommands(knownIds);

	/// <summary>Dispatches a key press the way a key press in the window does; a stroke converts to a press.</summary>
	internal KeyStrokeDispatchOutcome Dispatch(KeyPress keyPress) => _chain.Dispatch(keyPress, context: null);

	/// <summary>
	/// Starts reading the keyboard layout through the key presses of a window, so the shortcut text names the key
	/// that a stroke by position finds on the layout in use.
	/// </summary>
	/// <param name="window">The window that passes every key press to <see cref="HandleKeyDown"/>.</param>
	/// <remarks>
	/// The workbench creates the service before any window exists, so the service starts on US QWERTY and takes
	/// the layout of the window from here. The result stops the reading.
	/// </remarks>
	internal IDisposable ObserveLayoutOf(FocusScope window) => _layout.Observe(new KeyLayoutSource(window));

	/// <summary>Dispatches a key press of the window and reports whether a command took it.</summary>
	internal bool HandleKeyDown(KeyEventArgs e)
	{
		// Every key reaches the detector, so a key between the two taps of a modifier breaks the double tap.
		_doubleTaps.HandleKeyDown(e);

		// Escape abandons a chord in progress; the package never times one out.
		if (e.Key == Key.Escape && _chain.HasPendingChord)
		{
			CancelPendingChords();
			return true;
		}

#if AVALONIA
		return _chain.HandleKeyDown(e, context: null, RepeatGate) != KeyStrokeDispatchOutcome.NotHandled;
#else
		return _chain.HandleKeyDown(e, context: null) != KeyStrokeDispatchOutcome.NotHandled;
#endif
	}

	/// <summary>
	/// Dispatches the double tap of a modifier, such as Shift twice, when the release of a key completes one.
	/// </summary>
	/// <param name="e">The key-up event of the window.</param>
	internal bool HandleKeyUp(KeyEventArgs e) => _doubleTaps.HandleKeyUp(e) is { } stroke && Dispatch(stroke) != KeyStrokeDispatchOutcome.NotHandled;

#if AVALONIA
	/// <summary>
	/// Dispatches a press of a mouse button as a gesture, such as the middle button or a click with Control held.
	/// </summary>
	/// <param name="e">The pointer-pressed event of the window.</param>
	internal bool HandlePointerPressed(PointerPressedEventArgs e)
	{
		_doubleTaps.HandleOtherInput();
		return _chain.HandlePointerPressed(e, context: null) != KeyStrokeDispatchOutcome.NotHandled;
	}
#else
	/// <summary>
	/// Dispatches a press of a mouse button as a gesture, such as the middle button or a click with Control held.
	/// </summary>
	/// <param name="e">The mouse button-down event of the window.</param>
	internal bool HandleMouseDown(MouseButtonEventArgs e)
	{
		_doubleTaps.HandleOtherInput();
		return _chain.HandleMouseDown(e, context: null) != KeyStrokeDispatchOutcome.NotHandled;
	}
#endif // AVALONIA

	/// <summary>Abandons a chord in progress.</summary>
	internal void CancelPendingChords() => _chain.CancelPendingChord();

	/// <summary>
	/// Abandons a chord in progress when the focus leaves the window or the window is deactivated;
	/// the result stops that.
	/// </summary>
	/// <param name="scope">The window that passes every key press to <see cref="HandleKeyDown"/>.</param>
	internal IDisposable CancelPendingChordsOnFocusLoss(FocusScope scope) => _chain.CancelPendingChordOnFocusLoss(scope);

	/// <summary>The shortcut of a command as display text, or an empty string when it has none.</summary>
	internal string GetShortcutText(string commandId) => _service.GetShortcutText(commandId);

	/// <summary>The chords that run a command now, or none when it has no binding.</summary>
	/// <param name="commandId">The identifier of a command in <see cref="SampleCommandIds"/>.</param>
	internal IReadOnlyList<KeyChord> GetBindings(string commandId) => _service.GetBindings(commandId);

	/// <summary>
	/// The display text of one stroke under the layout in use, such as a stroke the key bindings window recorded.
	/// </summary>
	internal string GetDisplayText(KeyStroke keyStroke) => _formatter.GetDisplayText(keyStroke, _layout.Current);

	/// <summary>Picks the stroke that a recorded press binds.</summary>
	/// <param name="press">The press that the key bindings window recorded.</param>
	/// <param name="byPosition">
	/// Whether the user asked to bind the place of the key, which a key with no place cannot do.
	/// </param>
	internal static KeyStroke? SelectStroke(KeyPress press, bool byPosition) =>
		byPosition ? press.PositionStroke ?? press.CharacterStroke : press.CharacterStroke;

	/// <summary>
	/// Tells whether a binding of a command names the place of a key and not its character, which the key bindings
	/// window marks.
	/// </summary>
	/// <param name="commandId">The identifier of a command in <see cref="SampleCommandIds"/>.</param>
	internal bool IsBoundByPosition(string commandId)
	{
		foreach (KeyChord chord in _service.GetBindings(commandId))
		{
			foreach (KeyStroke stroke in chord.Strokes)
			{
				if (stroke.Kind == KeyStrokeKind.Position)
					return true;
			}
		}

		return false;
	}

	/// <summary>Binds a command to the typed shortcut, and describes what happened.</summary>
	/// <param name="commandId">The identifier of a command in <see cref="SampleCommandIds"/>.</param>
	/// <param name="shortcutText">The shortcut as typed, for example <c>Control+Shift+C</c>.</param>
	/// <param name="takeOver">
	/// Whether the shortcut may take a chord over from another command, which the user confirmed.
	/// </param>
	internal Task<string> RebindAsync(string commandId, string shortcutText, bool takeOver = false)
	{
		return _parser.TryParseChord(shortcutText, out KeyChord chord)
			? RebindAsync(commandId, chord, takeOver)
			: Task.FromResult($"'{shortcutText}' is not a valid shortcut");
	}

	/// <summary>
	/// Binds a command to a chord, such as one recorded from a key press, and describes what happened.
	/// </summary>
	/// <param name="commandId">The identifier of a command in <see cref="SampleCommandIds"/>.</param>
	/// <param name="chord">The chord the command takes in place of its bindings.</param>
	/// <param name="takeOver">
	/// Whether the chord may be taken over from another command, which the user confirmed.
	/// </param>
	internal async Task<string> RebindAsync(string commandId, KeyChord chord, bool takeOver = false)
	{
		if (DeclineRejected("The shortcut was not applied.") is { } declined)
			return declined;

		// Validation first reports a conflict without changing anything, so a host can ask before it takes a chord over.
		KeyBindingConflictPolicy policy = takeOver ? KeyBindingConflictPolicy.Replace : KeyBindingConflictPolicy.Reject;
		KeyBindingOutcome outcome = _service.Validate(commandId, [chord], policy);

		if (outcome == KeyBindingOutcome.Succeeded)
			outcome = await _service.ApplyAsync(commandId, [chord], policy);

		return outcome == KeyBindingOutcome.Succeeded
			? $"{commandId} is bound to {_service.GetShortcutText(commandId)}"
			: $"The shortcut was not applied: {outcome}";
	}

	/// <summary>Gives a command its default bindings again, and describes what happened.</summary>
	internal async Task<string> ResetAsync(string commandId)
	{
		return DeclineRejected("The shortcuts were not reset.")
			?? Describe(await _service.ResetAsync(commandId), $"{commandId} has its default shortcut again");
	}

	/// <summary>Gives every command its default bindings again, and describes what happened.</summary>
	internal async Task<string> ResetAllAsync() =>
		DeclineRejected("The shortcuts were not reset.") ?? Describe(await _service.ResetAllAsync(), "Every command has its default shortcut again");

	private static string Describe(KeyBindingOutcome outcome, string success) =>
		outcome == KeyBindingOutcome.Succeeded ? success : $"The shortcuts were not reset: {outcome}";

	// The service would reach the store only to be refused, so a change declines up front with the reason instead of an outcome that names none.
	private string? DeclineRejected(string refusal) => RejectionNotice is { } notice ? $"{refusal} {notice}" : null;

	private static IReadOnlyList<KeyBindingDescriptor> CreateDescriptors(PrimaryModifierProfile primary)
	{
		static KeyBindingDescriptor Descriptor(string commandId, params KeyChord[] defaultBindings) =>
			new(commandId, KeyBindingRemappingPolicy.Remappable, defaultBindings);

		// A command without a default binding is still in the catalog, so the key bindings window can give it one.
		return
		[
			Descriptor(SampleCommandIds.NewFile, primary.Stroke(KeyCode.N)),
			Descriptor(SampleCommandIds.NewFileInFolder),
			Descriptor(SampleCommandIds.NewFolder),
			Descriptor(SampleCommandIds.OpenSettings),
			Descriptor(SampleCommandIds.Save, primary.Stroke(KeyCode.S)),
			Descriptor(SampleCommandIds.SaveAs, primary.Stroke(KeyCode.S, KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.SaveAll, primary.Stroke(KeyCode.S, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.Revert),
			Descriptor(SampleCommandIds.CompareWithSaved),
			Descriptor(SampleCommandIds.CloseTab, primary.Stroke(KeyCode.W)),
			Descriptor(SampleCommandIds.CloseOtherTabs),
			Descriptor(SampleCommandIds.CloseTabsToTheRight),
			Descriptor(SampleCommandIds.CloseSavedTabs),
			Descriptor(SampleCommandIds.CloseAllTabs),
			Descriptor(SampleCommandIds.PinTab),
			Descriptor(SampleCommandIds.UnpinTab),
			Descriptor(SampleCommandIds.KeepTabOpen),
			Descriptor(SampleCommandIds.Complete, primary.Stroke(KeyCode.Space)),
			Descriptor(SampleCommandIds.CodeActions, primary.Stroke(KeyCode.Period)),
			Descriptor(SampleCommandIds.TriggerInlineCompletion, new KeyStroke(KeyCode.Backslash, KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.ToggleComment, primary.Stroke(KeyCode.Slash)),
			Descriptor(SampleCommandIds.ToggleBlockComment, new KeyStroke(KeyCode.A, KeyModifiers.Shift | KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.TrimWhitespace, primary.Stroke(KeyCode.W, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.DuplicateLinesUp, new KeyStroke(KeyCode.Up, KeyModifiers.Shift | KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.DuplicateLinesDown, new KeyStroke(KeyCode.Down, KeyModifiers.Shift | KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.MoveLinesUp, new KeyStroke(KeyCode.Up, KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.MoveLinesDown, new KeyStroke(KeyCode.Down, KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.JoinLines, primary.Stroke(KeyCode.J)),
			Descriptor(SampleCommandIds.DeleteLines, primary.Stroke(KeyCode.K, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.InsertLineBelow, primary.Stroke(KeyCode.Enter)),
			Descriptor(SampleCommandIds.InsertLineAbove, primary.Stroke(KeyCode.Enter, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.CutToLineEnd, primary.Stroke(KeyCode.Delete, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.ToggleCase, primary.Stroke(KeyCode.U, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.SortLinesAscending),
			Descriptor(SampleCommandIds.SortLinesDescending),
			Descriptor(SampleCommandIds.ReverseLines),
			Descriptor(SampleCommandIds.RemoveDuplicateLines),
			Descriptor(SampleCommandIds.TrimLineWhitespace),
			Descriptor(SampleCommandIds.ConvertToTitleCase),
			Descriptor(SampleCommandIds.ConvertToCamelCase),
			Descriptor(SampleCommandIds.ConvertToSnakeCase),
			Descriptor(SampleCommandIds.ConvertToKebabCase),

			new KeyBindingDescriptor(SampleCommandIds.TransposeCharacters, KeyBindingRemappingPolicy.Remappable)
			{
				FormerCommandIds = [SampleCommandIds.FormerTransposeCharacters],
			},

			new KeyBindingDescriptor(SampleCommandIds.TransposeWords, KeyBindingRemappingPolicy.Remappable)
			{
				FormerCommandIds = [SampleCommandIds.FormerTransposeWords],
			},

			Descriptor(SampleCommandIds.TogglePasteReindent),
			Descriptor(SampleCommandIds.Format, primary.Stroke(KeyCode.F, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.FormatSelection, new KeyChord(primary.Stroke(KeyCode.K), primary.Stroke(KeyCode.F))),
			Descriptor(SampleCommandIds.ExpandSelection, new KeyStroke(KeyCode.Right, KeyModifiers.Shift | KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.ShrinkSelection, new KeyStroke(KeyCode.Left, KeyModifiers.Shift | KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.ChangeColor, new KeyChord(primary.Stroke(KeyCode.K), primary.Stroke(KeyCode.C))),
			Descriptor(SampleCommandIds.ConvertIndentationToSpaces),
			Descriptor(SampleCommandIds.ConvertIndentationToTabs),
			Descriptor(SampleCommandIds.ReindentSpaces),
			Descriptor(SampleCommandIds.Rename, new KeyStroke(KeyCode.F6, KeyModifiers.None)),
			Descriptor(SampleCommandIds.ToggleBookmark, new KeyStroke(KeyCode.F2, KeyModifiers.None)),
			Descriptor(SampleCommandIds.OpenFind, primary.Stroke(KeyCode.F)),
			Descriptor(SampleCommandIds.OpenReplace, primary.Stroke(KeyCode.H)),
			Descriptor(SampleCommandIds.FindNext, new KeyStroke(KeyCode.F3, KeyModifiers.None)),
			Descriptor(SampleCommandIds.FindPrevious, new KeyStroke(KeyCode.F3, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.FindAll),
			Descriptor(SampleCommandIds.FindInFiles, primary.Stroke(KeyCode.F, KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.ReplaceAll),
			Descriptor(SampleCommandIds.ReplaceInFiles),

			Descriptor(
				SampleCommandIds.GoBack,
				new KeyStroke(KeyCode.Left, KeyModifiers.Alt),
				new KeyStroke(KeyCode.LeftBracket, KeyModifiers.Alt, KeyStrokeKind.Position)
			),

			Descriptor(
				SampleCommandIds.GoForward,
				new KeyStroke(KeyCode.Right, KeyModifiers.Alt),
				new KeyStroke(KeyCode.RightBracket, KeyModifiers.Alt, KeyStrokeKind.Position)
			),

			Descriptor(SampleCommandIds.GoToPreviousEdit, new KeyChord(primary.Stroke(KeyCode.K), primary.Stroke(KeyCode.Q))),
			Descriptor(SampleCommandIds.GoToNextEdit),
			Descriptor(SampleCommandIds.QuickOpen, primary.Stroke(KeyCode.P)),
			Descriptor(SampleCommandIds.GoToLine, primary.Stroke(KeyCode.G)),
			Descriptor(SampleCommandIds.GoToSymbol, primary.Stroke(KeyCode.O, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.GoToMatchingBracket, primary.Stroke(KeyCode.Backslash, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.GoToWorkspaceSymbol, primary.Stroke(KeyCode.T)),

			new KeyBindingDescriptor(
				SampleCommandIds.GoToDefinition,
				KeyBindingRemappingPolicy.Remappable,
				new KeyStroke(KeyCode.F12, KeyModifiers.None),
				new KeyStroke(KeyCode.MouseMiddle, KeyModifiers.None)
			)
			{
				FormerCommandIds = [SampleCommandIds.FormerGoToDefinition],
			},

			Descriptor(SampleCommandIds.FindReferences, new KeyStroke(KeyCode.F12, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.GoToTypeDefinition, primary.Stroke(KeyCode.F12, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.GoToDeclaration, primary.Stroke(KeyCode.F12, KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.GoToImplementation, primary.Stroke(KeyCode.F12)),
			Descriptor(SampleCommandIds.OpenLink, primary.Stroke(KeyCode.Enter, KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.IncomingCalls, new KeyStroke(KeyCode.H, KeyModifiers.Shift | KeyModifiers.Alt)),
			Descriptor(SampleCommandIds.OutgoingCalls),
			Descriptor(SampleCommandIds.NextProblem, new KeyStroke(KeyCode.F8, KeyModifiers.None)),
			Descriptor(SampleCommandIds.ZoomIn, primary.Stroke(KeyCode.Equals)),
			Descriptor(SampleCommandIds.ZoomOut, primary.Stroke(KeyCode.Minus)),
			Descriptor(SampleCommandIds.ResetZoom, primary.Stroke(KeyCode.D0)),
			Descriptor(SampleCommandIds.Split, primary.Stroke(KeyCode.Backslash)),
			Descriptor(SampleCommandIds.SplitDown, new KeyChord(primary.Stroke(KeyCode.K), primary.Stroke(KeyCode.Backslash))),
			Descriptor(SampleCommandIds.NextRecentTab, primary.Stroke(KeyCode.Tab)),
			Descriptor(SampleCommandIds.PreviousRecentTab, primary.Stroke(KeyCode.Tab, KeyModifiers.Shift)),
			Descriptor(SampleCommandIds.Preview, new KeyChord(primary.Stroke(KeyCode.K), new KeyStroke(KeyCode.V, KeyModifiers.None))),
			Descriptor(SampleCommandIds.ToggleTheme, new KeyChord(primary.Stroke(KeyCode.K), primary.Stroke(KeyCode.T))),

			Descriptor(
				SampleCommandIds.CommandPalette,
				primary.Stroke(KeyCode.P, KeyModifiers.Shift),
				new KeyStroke(KeyCode.F1, KeyModifiers.None),
				new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.None)
			),

			Descriptor(SampleCommandIds.KeyBindings),
			Descriptor(SampleCommandIds.StartLuaServer),
			Descriptor(SampleCommandIds.UseInProcessLua),
			Descriptor(SampleCommandIds.StartRoslynServer),
			Descriptor(SampleCommandIds.StopRoslynServer),
			Descriptor(SampleCommandIds.Run, new KeyStroke(KeyCode.F5, KeyModifiers.None)),
			Descriptor(SampleCommandIds.StartAgentBridge),
			Descriptor(SampleCommandIds.StopAgentBridge),
		];
	}

	// The service takes its layout source when it is created, and the window that the source observes is created later.
	private sealed class DeferredKeyLayoutSource : IKeyLayoutSource
	{
		private volatile KeyLayoutSource? _source;

		public KeyLayout Current => _source?.Current ?? KeyLayout.UsQwerty;

		public event EventHandler? Changed;

		internal KeyLayoutSource Observe(KeyLayoutSource source)
		{
			source.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
			_source = source;

			// The text that the service built so far names the keys of US QWERTY.
			Changed?.Invoke(this, EventArgs.Empty);

			return source;
		}
	}
}
