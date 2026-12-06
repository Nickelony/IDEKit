namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;

/// <summary>
/// Reports the document offset under the pointer of the editor that a <see cref="HoverController"/> serves.
/// </summary>
/// <remarks>
/// <para>
/// A binding implements the source over its text area, and a host with a pen, touch, or synthetic pointer implements
/// it over its own input. The controller calls <see cref="GetHoveredOffset"/> and assigns <see cref="RestDelay"/> only on
/// its dispatcher's thread, and it can dispose the source on any thread.
/// </para>
/// <para>
/// The controller asks again when a completed result is about to be shown, so an implementation resolves the pointer
/// on every call instead of caching an offset that a scroll or an edit can invalidate.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IHoverPointerSource : IDisposable
{
	/// <summary>Resolves the document offset under the pointer.</summary>
	/// <returns>
	/// The zero-based offset, or <see langword="null"/> when the pointer left the editor, has not moved
	/// over it since the source was created, or addresses no document position.
	/// </returns>
	int? GetHoveredOffset();

	/// <summary>
	/// How long the pointer rests over the text before the source asks the controller for a hover, or
	/// <see langword="null"/> when it asks for none.
	/// </summary>
	/// <remarks>
	/// The default member reads <see langword="null"/> and ignores an assignment, which is right for a source that does not
	/// request hovers on its own; the host calls <see cref="HoverController.RequestAsync(CancellationToken)"/> for it. A source
	/// that does request them takes a new value for its next wait, and the controller validates the value before it passes it on.
	/// </remarks>
	TimeSpan? RestDelay
	{
		get => null;
		set { }
	}
}
