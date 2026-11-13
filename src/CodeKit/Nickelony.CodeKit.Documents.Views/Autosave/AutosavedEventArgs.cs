namespace Nickelony.CodeKit.Documents.Views.Autosave;

/// <summary>Carries the result of a save that the autosaver started on its own.</summary>
public sealed class AutosavedEventArgs : EventArgs
{
	/// <param name="result">What the save wrote and what it did not.</param>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	public AutosavedEventArgs(DocumentAutosaveResult result)
	{
		ArgumentNullException.ThrowIfNull(result);
		Result = result;
	}

	/// <summary>What the save wrote and what it did not.</summary>
	public DocumentAutosaveResult Result { get; }
}
