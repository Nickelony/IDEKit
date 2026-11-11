namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>A listener of progress that throws on every report, as a faulty surface of a host would.</summary>
internal sealed class ThrowingCommandProgress : IProgress<CommandProgress>
{
	public void Report(CommandProgress value) => throw new InvalidOperationException("The progress surface is gone.");
}
