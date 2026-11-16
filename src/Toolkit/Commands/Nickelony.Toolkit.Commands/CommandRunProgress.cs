namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Passes the reports of a handler on to the tracked operation of the run and to the caller of the run.
/// </summary>
internal sealed class CommandRunProgress(OperationHandle? operation, IProgress<CommandProgress>? caller) : IProgress<CommandProgress>
{
	/// <summary>Combines the two receivers.</summary>
	/// <returns>
	/// The receiver of the run, or <see langword="null"/> when neither the operation nor the caller listens.
	/// </returns>
	internal static IProgress<CommandProgress>? Create(OperationHandle? operation, IProgress<CommandProgress>? caller) =>
		operation is null ? caller : new CommandRunProgress(operation, caller);

	public void Report(CommandProgress value)
	{
		operation?.Report(value.Fraction, value.Message);
		caller?.Report(value);
	}
}
