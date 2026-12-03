using Nickelony.Toolkit.Commands;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>Checks the arguments that several editor commands share.</summary>
internal static class CommandArgumentValidation
{
	/// <summary>Refuses a negative count, naming the argument so a caller knows which one to change.</summary>
	/// <exception cref="CommandInvalidArgumentsException"><paramref name="value"/> is negative.</exception>
	internal static void ValidateNonNegative(int value, string name)
	{
		if (value < 0)
			throw new CommandInvalidArgumentsException($"{name} must not be negative.");
	}
}
