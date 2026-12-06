using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>
/// Decides what <see cref="EditorContextService"/> exposes of the editor and how it bounds and announces it.
/// </summary>
/// <remarks>
/// The defaults expose everything the service can read. A host that keeps a document private
/// to the user leaves it out with <see cref="IsDocumentExposed"/>: the document then appears nowhere in the snapshot,
/// and it is not the active one even when the user works in it.
/// </remarks>
public sealed record EditorContextOptions
{
	private int _maxSelectedTextCharacters = 20_000;
	private int _maxDiagnosticsPerDocument = 100;

	private TimeSpan _debounceDelay = TimeSpan.FromMilliseconds(250);

	/// <summary>The options a service uses when a host sets none.</summary>
	public static EditorContextOptions Default { get; } = new();

	/// <summary>Whether the snapshot carries the selected text and not only where the selection is.</summary>
	public bool IncludeSelectedText { get; init; } = true;

	/// <summary>Whether the snapshot lists the open documents.</summary>
	/// <remarks>
	/// The active document is exposed whatever this says, as long as <see cref="IsDocumentExposed"/> admits it.
	/// </remarks>
	public bool IncludeOpenDocuments { get; init; } = true;

	/// <summary>Whether the snapshot carries the diagnostics of the open documents.</summary>
	/// <remarks>
	/// The diagnostics are part of the list of the open documents, so this acts only while
	/// <see cref="IncludeOpenDocuments"/> is <see langword="true"/>.
	/// </remarks>
	public bool IncludeDiagnostics { get; init; } = true;

	/// <summary>Decides whether a document is exposed, or <see langword="null"/> to expose every document.</summary>
	/// <remarks>
	/// The service calls it on the dispatcher thread for each document of each snapshot, so it reads no slow state.
	/// </remarks>
	public Func<DocumentUri, bool>? IsDocumentExposed { get; init; }

	/// <summary>The most UTF-16 code units of the selected text that the snapshot carries; defaults to 20000.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned length is negative.</exception>
	public int MaxSelectedTextCharacters
	{
		get => _maxSelectedTextCharacters;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			_maxSelectedTextCharacters = value;
		}
	}

	/// <summary>
	/// The most diagnostics that the snapshot carries for one document; the document still reports its full count.
	/// Defaults to 100.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned count is negative.</exception>
	public int MaxDiagnosticsPerDocument
	{
		get => _maxDiagnosticsPerDocument;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			_maxDiagnosticsPerDocument = value;
		}
	}

	/// <summary>
	/// How long the context stays quiet before the service raises <see cref="EditorContextService.Changed"/>;
	/// defaults to 250 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned delay is negative.</exception>
	public TimeSpan DebounceDelay
	{
		get => _debounceDelay;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
			_debounceDelay = value;
		}
	}
}
