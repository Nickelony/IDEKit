using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Navigation;

/// <summary>
/// Keeps the places a user left and the places they edited, so a host can go back, forward and to the previous edit.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A place is a caret and a selection in a document, held as offsets that every <see cref="HandleTextChanged"/> moves,
/// so an edit above a place moves it with its text.
/// </description>
/// </item>
/// <item>
/// <description>
/// The history is engine-free and keyed by <see cref="DocumentUri"/> under the identity policy of its options,
/// so an untitled document has places like a file.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host reports what it sees: <see cref="Observe"/> for each move of the caret that the user makes,
/// <see cref="RecordEdit"/> for each edit, and the text changes, renames and deletes of its documents.
/// </description>
/// </item>
/// <item>
/// <description>
/// It carries
/// out a navigation through a <see cref="NavigationStep"/>: <see cref="BeginBack"/>, <see cref="BeginForward"/>,
/// <see cref="BeginPreviousEdit"/> and <see cref="BeginNextEdit"/> lead to a place, and <see cref="BeginJump"/> keeps
/// the place that a go to definition, a reference, a search result or a diagnostic leaves.
/// </description>
/// </item>
/// <item>
/// <description>
/// A caret that moves less than <see cref="NavigationHistoryOptions.MergeLineDistance"/> lines from the place
/// it is at takes that place along and records nothing. Any other move puts the place it left on the back list
/// and empties the forward list.
/// </description>
/// </item>
/// <item>
/// <description>
/// The back list, the forward list and the list of edit
/// places keep at most <see cref="NavigationHistoryOptions.MaxPlaces"/> places each. The history keeps no time:
/// a place is recorded when it is left, however long the caret stayed.
/// </description>
/// </item>
/// <item>
/// <description>
/// A history belongs to the thread of the editors it observes and is not thread-safe,
/// and <see cref="AvailabilityChanged"/> is raised on that thread.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="NavigateAsync"/> runs the loop that a navigation needs: begin a step, show its target, complete the step,
/// and forget the document of a target that cannot be shown before it begins again.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class NavigationHistory
{
	private readonly NavigationHistoryOptions _options;
	private readonly DocumentUriComparer _documents;

	private readonly List<NavigationPlace> _back = [];
	private readonly List<NavigationPlace> _forward = [];
	private readonly List<NavigationPlace> _edits = [];

	private NavigationPlace? _current;
	private NavigationStep? _pending;

	// The index of the edit place the latest edit step went to, or the count of the edit places when no step went to one since the last edit.
	private int _editCursor;

	private AvailabilitySnapshot _published;

	/// <param name="options">
	/// The bounds, the merge distance and the identity policy,
	/// or <see langword="null"/> for <see cref="NavigationHistoryOptions.Default"/>.
	/// </param>
	public NavigationHistory(NavigationHistoryOptions? options = null)
	{
		_options = options ?? NavigationHistoryOptions.Default;
		_documents = _options.IdentityPolicy.Comparer;
	}

	/// <summary>Whether <see cref="BeginBack"/> has a place to go to.</summary>
	public bool CanGoBack => _back.Count > 0;

	/// <summary>Whether <see cref="BeginForward"/> has a place to go to.</summary>
	public bool CanGoForward => _forward.Count > 0;

	/// <summary>Whether <see cref="BeginPreviousEdit"/> has an older edit place to go to.</summary>
	/// <remarks>
	/// A place near the caret is passed over when the step begins, so a step can still find none.
	/// </remarks>
	public bool CanGoToPreviousEdit => _editCursor > 0;

	/// <summary>
	/// Whether <see cref="BeginNextEdit"/> has a newer edit place than the one the latest edit step went to.
	/// </summary>
	public bool CanGoToNextEdit => _editCursor < _edits.Count - 1;

	/// <summary>
	/// Raised after <see cref="CanGoBack"/>, <see cref="CanGoForward"/>,
	/// <see cref="CanGoToPreviousEdit"/> or <see cref="CanGoToNextEdit"/> changed.
	/// </summary>
	/// <remarks>
	/// It is raised on the thread that made the call, after the history changed, so a command surface refreshes
	/// its items from the properties.
	/// </remarks>
	public event EventHandler? AvailabilityChanged;

	/// <summary>
	/// Takes in a place the caret moved to by the user's own doing: a click, a key, or a switch to another document.
	/// </summary>
	/// <param name="location">The caret and the selection; a location with no document URI is ignored.</param>
	/// <param name="snapshot">
	/// The text of the document of <paramref name="location"/>, which tells the lines two places are apart.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// While a step is pending, the place becomes the starting point
	/// and nothing is recorded. Otherwise, a place less than <see cref="NavigationHistoryOptions.MergeLineDistance"/>
	/// lines from the one the caret is at replaces it, and any other place puts the previous one on the back list
	/// and empties the forward list. The first place the history sees is the starting point.
	/// </remarks>
	public void Observe(NavigationLocation location, ITextSnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if (NavigationPlace.From(location) is not { } place)
			return;

		if (_pending is { } step)
		{
			_current = place;
			step.WasObserved = true;

			return;
		}

		if (_current is not null && !IsNear(_current, place, snapshot))
		{
			PushDistinct(_back, _current);
			_forward.Clear();
		}

		_current = place;

		RaiseAvailabilityChanged();
	}

	/// <summary>Takes in the place of an edit, which the list of edit places keeps.</summary>
	/// <param name="location">The caret after the edit; a location with no document URI is ignored.</param>
	/// <param name="snapshot">The text of the document after the edit.</param>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An edit less than <see cref="NavigationHistoryOptions.MergeLineDistance"/> lines from the last
	/// edit place replaces it, and any other edit is a new edit place. Recording an edit moves the edit cursor
	/// past the newest place, so <see cref="BeginPreviousEdit"/> starts from the latest edit again.
	/// </remarks>
	public void RecordEdit(NavigationLocation location, ITextSnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if (NavigationPlace.From(location) is not { } place)
			return;

		if (_edits.Count > 0 && IsNear(_edits[^1], place, snapshot))
			_edits[^1] = place;
		else
			Append(_edits, place);

		_editCursor = _edits.Count;

		RaiseAvailabilityChanged();
	}

	/// <summary>Moves the places of a document through one change of its text.</summary>
	/// <param name="documentUri">The document whose text changed.</param>
	/// <param name="change">
	/// The change, whose offset addresses the text before it. A batch of changes is reported one change at a time,
	/// in order.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A place before the replaced text stays, a place after it moves by the difference in length, and a place
	/// inside the replaced text or at either end of it lands after the inserted text. A host that replaces a whole
	/// text reports the change that differs, because one change that replaces everything carries every place to the end
	/// of the text.
	/// </remarks>
	public void HandleTextChanged(DocumentUri documentUri, TextChange change)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		foreach (NavigationPlace place in EnumeratePlaces())
		{
			if (IsSameDocument(place.DocumentUri, documentUri))
				place.Map(change);
		}
	}

	/// <summary>
	/// Moves the places of a document to its new URI after a rename, a save as, or a move of its file.
	/// </summary>
	/// <param name="oldDocumentUri">The URI the document had.</param>
	/// <param name="newDocumentUri">The URI the document has now.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <remarks>
	/// An untitled document that is saved to a file is a rename like any other.
	/// </remarks>
	public void HandleDocumentRenamed(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);

		foreach (NavigationPlace place in EnumeratePlaces())
		{
			if (IsSameDocument(place.DocumentUri, oldDocumentUri))
				place.DocumentUri = newDocumentUri;
		}
	}

	/// <summary>Moves the places of every document below a folder to the new path of the folder.</summary>
	/// <param name="sourceFolderPath">The path the folder had.</param>
	/// <param name="destinationFolderPath">The path the folder has now.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">An argument is not a fully qualified local path.</exception>
	/// <remarks>
	/// A document belongs to the folder by the case rule of the volume that holds it. Only a <c>file</c> document
	/// can lie below a folder.
	/// </remarks>
	public void HandleFolderRenamed(string sourceFolderPath, string destinationFolderPath)
	{
		ArgumentNullException.ThrowIfNull(sourceFolderPath);
		ArgumentNullException.ThrowIfNull(destinationFolderPath);

		string source = LocalPath.Normalize(sourceFolderPath);
		string destination = LocalPath.Normalize(destinationFolderPath);

		foreach (NavigationPlace place in EnumeratePlaces())
		{
			if (
				place.DocumentUri.LocalPath is { } path
				&& _documents.TryGetRelativePath(path, source, out string relativePath)
				&& relativePath.Length > 0
			)
			{
				place.DocumentUri = DocumentUri.FromLocalPath(Path.Combine(destination, relativePath));
			}
		}
	}

	/// <summary>Drops the places of a document that is gone, and leaves every other place where it was.</summary>
	/// <param name="documentUri">The document that was deleted, closed without a file, or could not be opened.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An untitled document that closes is gone too, because nothing can open it again. A host that cannot open
	/// the target of a step calls this for that document, so Back reaches the next place.
	/// </remarks>
	public void HandleDocumentDeleted(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		Remove(place => IsSameDocument(place.DocumentUri, documentUri));
	}

	/// <summary>Drops the places of every document below a folder that was deleted.</summary>
	/// <param name="folderPath">The path of the deleted folder.</param>
	/// <exception cref="ArgumentNullException"><paramref name="folderPath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="folderPath"/> is not a fully qualified local path.
	/// </exception>
	public void HandleFolderDeleted(string folderPath)
	{
		ArgumentNullException.ThrowIfNull(folderPath);

		string folder = LocalPath.Normalize(folderPath);

		Remove(place => place.DocumentUri.LocalPath is { } path && _documents.IsFolderOrDescendant(path, folder));
	}

	/// <summary>Begins the navigation to the place before the one the user is at.</summary>
	/// <param name="here">
	/// Where the user is now; the step puts it on the forward list. A location with no document URI is not kept.
	/// </param>
	/// <returns>
	/// The step, whose <see cref="NavigationStep.Target"/> is the place to show,
	/// or <see langword="null"/> when there is no place, or another step is pending. A place that holds the same caret
	/// and selection as <paramref name="here"/> is passed over.
	/// </returns>
	public NavigationStep? BeginBack(NavigationLocation here) => BeginList(NavigationStepKind.Back, _back, here);

	/// <summary>Begins the navigation to the place that Back came from.</summary>
	/// <param name="here">
	/// Where the user is now; the step puts it on the back list. A location with no document URI is not kept.
	/// </param>
	/// <returns>
	/// The step, whose <see cref="NavigationStep.Target"/> is the place to show,
	/// or <see langword="null"/> when there is no place, or another step is pending. A place that holds the same caret
	/// and selection as <paramref name="here"/> is passed over.
	/// </returns>
	public NavigationStep? BeginForward(NavigationLocation here) => BeginList(NavigationStepKind.Forward, _forward, here);

	/// <summary>
	/// Begins the navigation to an older edit place than the one the latest edit step went to, or to the latest
	/// edit place.
	/// </summary>
	/// <param name="here">Where the user is now; the step puts it on the back list.</param>
	/// <param name="snapshot">
	/// The text of the document of <paramref name="here"/>, which tells the places near the caret that the step
	/// passes over.
	/// </param>
	/// <returns>
	/// The step, or <see langword="null"/> when no older edit place lies away from the caret, or another step
	/// is pending.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	public NavigationStep? BeginPreviousEdit(NavigationLocation here, ITextSnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		return BeginEdit(kind: NavigationStepKind.PreviousEdit, here, snapshot, direction: -1);
	}

	/// <summary>Begins the navigation to a newer edit place than the one the latest edit step went to.</summary>
	/// <param name="here">Where the user is now; the step puts it on the back list.</param>
	/// <param name="snapshot">
	/// The text of the document of <paramref name="here"/>, which tells the places near the caret that the step
	/// passes over.
	/// </param>
	/// <returns>
	/// The step, or <see langword="null"/> when no newer edit place lies away from the caret, or another step
	/// is pending.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	public NavigationStep? BeginNextEdit(NavigationLocation here, ITextSnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		return BeginEdit(kind: NavigationStepKind.NextEdit, here, snapshot, direction: 1);
	}

	/// <summary>
	/// Carries out one navigation: begins a step, shows its target, and begins another step when the target cannot be shown.
	/// </summary>
	/// <param name="begin">
	/// Begins the step from the place the user is at, such as <see cref="BeginBack"/> or <see cref="BeginForward"/>;
	/// a method that needs a snapshot, such as <see cref="BeginPreviousEdit"/>, is wrapped in a lambda that supplies it.
	/// It runs on the thread of the caller.
	/// </param>
	/// <param name="captureHere">
	/// Reads the place the user is at now; it runs once for each step that begins, on the thread of the caller.
	/// </param>
	/// <param name="tryShowAsync">
	/// Shows the target of a step, which may open a document, and returns <see langword="false"/> when it cannot be shown.
	/// It starts on the thread of the caller, and the loop resumes there when its task completes.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that stops the navigation before a step begins and that <paramref name="tryShowAsync"/> receives.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when a place was shown and the step completed; <see langword="false"/> when no place is left to
	/// begin a step from.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// A delegate argument is <see langword="null"/>; the returned task is faulted with it.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled, or <paramref name="tryShowAsync"/> threw it. The step that was
	/// pending is disposed and undone, and a target that <paramref name="tryShowAsync"/> answered <see langword="false"/> for
	/// before the cancel stays forgotten. A cancel that arrives while a target is shown and answered <see langword="false"/>
	/// forgets nothing.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The loop is the one that every host writes: begin a step from <paramref name="captureHere"/>, show its target, and call
	/// <see cref="NavigationStep.Complete"/> when the target was shown. A target that cannot be shown is a place that is
	/// gone, so the history forgets its document through <see cref="HandleDocumentDeleted"/> and begins the step again, which
	/// reaches the next place instead of the same one.
	/// </para>
	/// <para>
	/// The method runs on the thread of the caller and resumes there after each await, because the history is not
	/// thread-safe and the editors that it observes belong to that thread. A host calls it on its UI thread.
	/// </para>
	/// </remarks>
	public async Task<bool> NavigateAsync(
		Func<NavigationLocation, NavigationStep?> begin,
		Func<NavigationLocation> captureHere,
		Func<NavigationLocation, CancellationToken, Task<bool>> tryShowAsync,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(begin);
		ArgumentNullException.ThrowIfNull(captureHere);
		ArgumentNullException.ThrowIfNull(tryShowAsync);

		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			using NavigationStep? step = begin(captureHere());

			if (step?.Target is not { } target)
				return false;

			if (await tryShowAsync(target, cancellationToken).ConfigureAwait(true))
			{
				step.Complete();

				return true;
			}

			// A show that gave up because of the cancel did not find the document gone, so the history keeps its places.
			cancellationToken.ThrowIfCancellationRequested();

			if (target.DocumentUri is { } gone)
				HandleDocumentDeleted(gone);
		}
	}

	/// <summary>Begins a jump, which the host performs itself, from the place it leaves.</summary>
	/// <param name="origin">
	/// The caret and the selection before the jump, which completing the step puts on the back list.
	/// </param>
	/// <returns>
	/// The step, whose <see cref="NavigationStep.Target"/> is <see langword="null"/>,
	/// or <see langword="null"/> when the origin names no document or another step is pending. A host that gets
	/// <see langword="null"/> jumps all the same, and nothing is recorded.
	/// </returns>
	/// <remarks>
	/// Completing the step empties the forward list, as any other navigation does. A go to definition, a reference,
	/// a search result and a diagnostic are jumps. A host begins the step before it opens another document,
	/// so the first caret of the new document is no navigation.
	/// </remarks>
	public NavigationStep? BeginJump(NavigationLocation origin)
	{
		if (_pending is not null || NavigationPlace.From(origin) is not { } place)
			return null;

		return Start(new NavigationStep(owner: this, kind: NavigationStepKind.Jump, origin: place, target: null, consumed: []));
	}

	internal void CompleteStep(NavigationStep step)
	{
		if (!ReferenceEquals(_pending, step))
			return;

		_pending = null;

		switch (step.Kind)
		{
			case NavigationStepKind.Back:
				RemoveConsumed(_back, step);
				PushOrigin(_forward, step);
				break;

			case NavigationStepKind.Forward:
				RemoveConsumed(_forward, step);
				PushOrigin(_back, step);
				break;

			case NavigationStepKind.PreviousEdit
			or NavigationStepKind.NextEdit:
				PushOrigin(_back, step);
				_forward.Clear();

				if (step.TargetPlace is { } edit && _edits.IndexOf(edit) is >= 0 and var index)
					_editCursor = index;

				break;

			default:
				PushOrigin(_back, step);
				_forward.Clear();
				break;
		}

		if (!step.WasObserved)
			_current = step.Kind == NavigationStepKind.Jump ? null : step.TargetPlace?.Clone();

		RaiseAvailabilityChanged();
	}

	internal void AbandonStep(NavigationStep step)
	{
		if (ReferenceEquals(_pending, step))
			_pending = null;
	}

	private NavigationStep? BeginList(NavigationStepKind kind, List<NavigationPlace> list, NavigationLocation here)
	{
		if (_pending is not null)
			return null;

		var origin = NavigationPlace.From(here);
		int index = list.Count - 1;

		// A place that equals the one the user is at would show nothing, so the step passes over it and takes it off its list on completion.
		while (index >= 0 && origin is not null && list[index].IsSameAs(origin, _documents))
			index--;

		if (index < 0)
			return null;

		return Start(new NavigationStep(owner: this, kind, origin, target: list[index], consumed: [.. list.Skip(index)]));
	}

	private NavigationStep? BeginEdit(NavigationStepKind kind, NavigationLocation here, ITextSnapshot snapshot, int direction)
	{
		if (_pending is not null)
			return null;

		var origin = NavigationPlace.From(here);

		for (int index = Math.Min(_editCursor, _edits.Count) + direction; index >= 0 && index < _edits.Count; index += direction)
		{
			// The step passes over the places near the caret, so a user who is at the last edit goes to the one before.
			if (origin is null || !IsNear(_edits[index], origin, snapshot))
				return Start(new NavigationStep(owner: this, kind, origin, target: _edits[index], consumed: []));
		}

		return null;
	}

	private NavigationStep Start(NavigationStep step)
	{
		_pending = step;
		return step;
	}

	private void PushOrigin(List<NavigationPlace> list, NavigationStep step)
	{
		if (step.Origin is { } origin)
			PushDistinct(list, origin);
	}

	private static void RemoveConsumed(List<NavigationPlace> list, NavigationStep step)
	{
		foreach (NavigationPlace place in step.Consumed)
			list.Remove(place);
	}

	private void PushDistinct(List<NavigationPlace> list, NavigationPlace place)
	{
		if (list.Count > 0 && list[^1].IsSameAs(place, _documents))
			return;

		Append(list, place);
	}

	private void Append(List<NavigationPlace> list, NavigationPlace place)
	{
		list.Add(place);

		if (list.Count > _options.MaxPlaces)
			list.RemoveAt(0);
	}

	private void Remove(Predicate<NavigationPlace> isGone)
	{
		_back.RemoveAll(isGone);
		_forward.RemoveAll(isGone);

		// The cursor counts the edit places before it, so each one that goes takes the cursor down by one.
		int goneBeforeCursor = _edits.Take(Math.Min(_editCursor, _edits.Count)).Count(place => isGone(place));

		_edits.RemoveAll(isGone);
		_editCursor = Math.Clamp(_editCursor - goneBeforeCursor, 0, _edits.Count);

		if (_current is not null && isGone(_current))
			_current = null;

		RaiseAvailabilityChanged();
	}

	private IEnumerable<NavigationPlace> EnumeratePlaces()
	{
		foreach (NavigationPlace place in _back)
			yield return place;

		foreach (NavigationPlace place in _forward)
			yield return place;

		foreach (NavigationPlace place in _edits)
			yield return place;

		if (_current is not null)
			yield return _current;

		if (_pending?.Origin is { } origin)
			yield return origin;
	}

	private bool IsSameDocument(DocumentUri first, DocumentUri second) => ReferenceEquals(first, second) || _documents.Equals(first, second);

	// Two places of one document are near when they are less than the merge distance apart in lines. The lines are only read when the offsets
	// are too far apart to decide, because places that are few characters apart are few lines apart.
	private bool IsNear(NavigationPlace stored, NavigationPlace other, ITextSnapshot snapshot)
	{
		if (!IsSameDocument(stored.DocumentUri, other.DocumentUri))
			return false;

		if (Math.Abs(stored.CaretOffset - other.CaretOffset) < _options.MergeLineDistance)
			return true;

		int storedLineNumber = snapshot.GetLineByOffset(Math.Clamp(stored.CaretOffset, 0, snapshot.TextLength)).LineNumber;
		int otherLineNumber = snapshot.GetLineByOffset(Math.Clamp(other.CaretOffset, 0, snapshot.TextLength)).LineNumber;

		return Math.Abs(storedLineNumber - otherLineNumber) < _options.MergeLineDistance;
	}

	private void RaiseAvailabilityChanged()
	{
		var now = new AvailabilitySnapshot(CanGoBack: CanGoBack, CanGoForward: CanGoForward, CanGoToPreviousEdit: CanGoToPreviousEdit, CanGoToNextEdit: CanGoToNextEdit);

		if (now == _published)
			return;

		_published = now;

		AvailabilityChanged?.Invoke(this, EventArgs.Empty);
	}

	private readonly record struct AvailabilitySnapshot(bool CanGoBack, bool CanGoForward, bool CanGoToPreviousEdit, bool CanGoToNextEdit);
}
