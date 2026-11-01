using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>Binds JSON to the arguments of one command, starts its handler and serializes its answer, with the types erased.</summary>
internal abstract class CommandInvoker
{
	internal abstract bool IsPreset { get; }

	internal abstract Type ArgumentsType { get; }

	/// <summary>Whether a request with no arguments binds, which is the case when the arguments type has no required member.</summary>
	internal abstract bool BindsWithoutArguments { get; }

	internal abstract JsonElement ParameterSchema { get; }

	internal abstract bool TryBindArguments(JsonElement? json, out object? arguments, out string? error);

	internal abstract Task<object?> InvokeAsync(object? arguments, CommandContext context, CancellationToken cancellationToken);

	/// <summary>The answer as JSON, or <see langword="null"/> when the command returns nothing.</summary>
	internal abstract JsonElement? ToResultElement(object? result);
}
