using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIA
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;

namespace Nickelony.CodeKit.Editor.Avalonia.AutoClosing;

#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using TextInputEventArgs = System.Windows.Input.TextCompositionEventArgs;

namespace Nickelony.CodeKit.Editor.Wpf.AutoClosing;

#endif // AVALONIA

/// <summary>
/// Applies auto-closing, overtype, selection wrapping, and pair deletion to the typing of one editor.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// It applies the input through an <see cref="AutoClosingService"/> of its own, from the text area's
/// <c>TextEntering</c> and a tunneling key-down handler, so Backspace reaches it before the text area marks it handled.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <c>TextEntering</c> handler that must see the input first, such as a host's own commit of an AvalonEdit or
/// AvaloniaEdit completion window, subscribes before the session is created, because a handled input is left alone. The
/// <c>CompletionPresenter</c> of the language features commits on an earlier stage and needs no particular order.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host that needs the <see cref="AppliedAutoClosing"/> of each input calls the service from its own handlers
/// instead.
/// </description>
/// </item>
/// <item>
/// <description>Create it on the thread of the editor, and dispose it to stop the handling.</description>
/// </item>
/// </list>
/// </remarks>
public sealed class AutoClosingSession : IDisposable
{
	private readonly TextEditor _editor;
	private readonly AutoClosingService _service = new();

	private AutoClosingOptions _options;
	private bool _isDisposed;

	/// <param name="editor">The editor whose typing is handled.</param>
	/// <param name="options">
	/// The pairs and the rules, or <see langword="null"/> for <see cref="AutoClosingOptions.Default"/>.
	/// </param>
	/// <param name="editTarget">
	/// The host-owned target that the edits go through, or <see langword="null"/> to edit the editor's document
	/// directly.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public AutoClosingSession(TextEditor editor, AutoClosingOptions? options = null, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(editor);

		_editor = editor;
		_options = options ?? AutoClosingOptions.Default;
		EditTarget = editTarget;

		editor.TextArea.TextEntering += HandleTextEntering;
#if AVALONIA
		editor.AddHandler(InputElement.KeyDownEvent, HandleKeyDown, RoutingStrategies.Tunnel);
#else
		editor.PreviewKeyDown += HandleKeyDown;
#endif
	}

	/// <summary>The pairs and the rules that the next input follows.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>A host that changes the language of the editor assigns the options of the new one here.</remarks>
	public AutoClosingOptions Options
	{
		get => _options;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_options = value;
		}
	}

	/// <summary>
	/// The host-owned target that the edits go through, or <see langword="null"/> to edit the editor's document
	/// directly.
	/// </summary>
	public ITextEditTarget? EditTarget { get; set; }

	/// <summary>Whether typing is handled; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// While it is <see langword="false"/>, every input reaches the editor as it would without the session,
	/// and a host binds it to a setting without losing the session.
	/// </remarks>
	public bool IsEnabled { get; set; } = true;

	/// <summary>Stops handling the typing of the editor.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_editor.TextArea.TextEntering -= HandleTextEntering;
#if AVALONIA
		_editor.RemoveHandler(InputElement.KeyDownEvent, HandleKeyDown);
#else
		_editor.PreviewKeyDown -= HandleKeyDown;
#endif
	}

	private void HandleTextEntering(object? sender, TextInputEventArgs e)
	{
		if (IsEnabled)
			_ = _service.HandleTextEntering(_editor, e, _options, EditTarget);
	}

	private void HandleKeyDown(object? sender, KeyEventArgs e)
	{
		if (IsEnabled)
			_ = _service.TryDeletePair(_editor, e, _options, EditTarget);
	}
}
