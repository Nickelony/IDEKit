namespace Nickelony.CodeKit.Documents.Views.Undo;

/// <summary>Holds the choices of a <see cref="WorkspaceEditHistory"/>.</summary>
public sealed record WorkspaceEditHistoryOptions
{
	private readonly int _maxSteps = 20;

	/// <summary>The options that keep twenty steps.</summary>
	public static WorkspaceEditHistoryOptions Default { get; } = new();

	/// <summary>The most steps the history keeps; the oldest goes first. Twenty by default.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is below one.</exception>
	public int MaxSteps
	{
		get => _maxSteps;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_maxSteps = value;
		}
	}
}
