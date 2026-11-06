using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

internal sealed class TypedCommandInvoker<TArguments, TResult>(Func<TArguments, CommandContext, CancellationToken, Task<TResult>> handler)
	: CommandInvoker
{
	// The schema is generated on first use, so registering a catalog of hundreds of commands pays for none of it.
	private readonly Lazy<JsonElement> _schema = new(static () => CommandJson.CreateSchema(typeof(TArguments)));

	// The runner binds a request with no arguments as an empty object, so binding that object answers the question exactly.
	private readonly Lazy<bool> _bindsWithoutArguments = new(static () => CommandJson.TryBind<TArguments>(null, out _, out _));

	internal override string? PresetTargetId => null;

	internal override Type ArgumentsType => typeof(TArguments);

	internal override bool BindsWithoutArguments => _bindsWithoutArguments.Value;

	internal override JsonElement ParameterSchema => _schema.Value;

	internal override bool TryBindArguments(JsonElement? json, out object? arguments, out string? error)
	{
		bool bound = CommandJson.TryBind(json, out TArguments? typed, out error);

		arguments = typed;

		return bound;
	}

	internal override async Task<object?> InvokeAsync(object? arguments, CommandContext context, CancellationToken cancellationToken)
	{
		if (arguments is not TArguments typed)
			throw new ArgumentException($"The arguments are not a {typeof(TArguments).Name}.", nameof(arguments));

		return await handler(typed, context, cancellationToken).ConfigureAwait(false);
	}

	internal override JsonElement? ToResultElement(object? result)
	{
		if (typeof(TResult) == typeof(NoResult))
			return null;

		return CommandJson.ToElement(result is TResult typed ? typed : default);
	}
}
