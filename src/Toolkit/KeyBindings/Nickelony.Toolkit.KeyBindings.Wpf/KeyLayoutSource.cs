using System.Windows;
using System.Windows.Input;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

/// <summary>
/// Reads the keyboard layout that is active in a WPF window, so a stroke by position resolves to the key the user finds
/// at its place.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// WPF reports the virtual key of a press under the layout that produced it, and no call lists the key a layout gives
/// a place the user has not pressed.
/// </description>
/// </item>
/// <item>
/// <description>
/// The source asks Windows for the layout of the UI thread that created it, reading the virtual key of each place
/// of the position set and the label of each punctuation cap.
/// </description>
/// </item>
/// <item>
/// <description>
/// It reads the layout again when <see cref="InputLanguageManager"/> reports a switch, and when the handle
/// of the layout differs on a read of <see cref="Current"/> or on a key press of its scope, because a switch
/// within one input language may raise no event.
/// </description>
/// </item>
/// <item>
/// <description>
/// Create the source on the UI thread and pass it as <see cref="KeyBindingServiceOptions.LayoutSource"/>.
/// It holds the scope and the language manager until <see cref="Dispose"/>.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class KeyLayoutSource : IKeyLayoutSource, IDisposable
{
	private readonly UIElement _scope;

	/// <summary>
	/// Creates a source for the layout of the calling UI thread, which finds a change at the key presses of a scope.
	/// </summary>
	/// <param name="scope">
	/// The element whose key presses prompt a comparison of the layout handle, such as the window that routes
	/// every key press.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
	public KeyLayoutSource(UIElement scope)
		: this(scope, KeyboardLayoutPrimitives.Windows) { }

	internal KeyLayoutSource(UIElement scope, KeyboardLayoutPrimitives primitives)
	{
		ArgumentNullException.ThrowIfNull(scope);

		_scope = scope;
		_primitives = primitives;
		_threadId = primitives.GetCurrentThreadId();

		nint handle = primitives.GetLayout(_threadId);

		Swap(handle, WindowsKeyLayoutReader.Read(primitives, handle));

		InputLanguageManager.Current.InputLanguageChanged += HandleInputLanguageChanged;
		_scope.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(HandleKeyDown), handledEventsToo: true);
	}

	/// <summary>Stops listening to the language manager and to the key presses of the scope.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		InputLanguageManager.Current.InputLanguageChanged -= HandleInputLanguageChanged;
		_scope.RemoveHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(HandleKeyDown));
	}

	private void HandleInputLanguageChanged(object sender, InputLanguageEventArgs e) => Refresh();

	private void HandleKeyDown(object sender, KeyEventArgs e) => Refresh();
}
