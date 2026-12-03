using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Binds and serializes the types of one command, by reflection or with the type information
/// of a source-generated context.
/// </summary>
/// <param name="handlerAsync">Runs the command.</param>
/// <param name="argumentsInfo">
/// The type information of the arguments, or <see langword="null"/> to read the type by reflection.
/// </param>
/// <param name="resultInfo">
/// The type information of the answer, or <see langword="null"/> to read the type by reflection.
/// </param>
internal sealed class TypedCommandInvoker<TArguments, TResult>(
	Func<TArguments, CommandContext, CancellationToken, Task<TResult>> handlerAsync,
	JsonTypeInfo<TArguments>? argumentsInfo = null,
	JsonTypeInfo<TResult>? resultInfo = null
) : CommandInvoker
{
	// The schema is generated on first use, so registering a catalog of hundreds of commands pays for none of it.
	private readonly Lazy<JsonElement> _schema = new(() =>
		argumentsInfo is null ? CommandJson.CreateSchema(typeof(TArguments)) : CommandJson.CreateSchema(argumentsInfo)
	);

	private readonly Lazy<JsonElement?> _resultSchema = new(() =>
	{
		if (typeof(TResult) == typeof(NoResult))
			return null;

		return resultInfo is null ? CommandJson.CreateSchema(typeof(TResult)) : CommandJson.CreateSchema(resultInfo);
	});

	// The runner binds a request with no arguments as an empty object, so binding that object answers the question exactly.
	private readonly Lazy<bool> _bindsWithoutArguments = new(() =>
		argumentsInfo is null
			? CommandJson.TryBind<TArguments>(null, out _, out _)
			: CommandJson.TryBind(json: null, typeInfo: argumentsInfo, arguments: out _, error: out _)
	);

	internal override string? PresetTargetId => null;

	internal override Type ArgumentsType => typeof(TArguments);

	internal override bool BindsWithoutArguments => _bindsWithoutArguments.Value;

	internal override JsonElement ParameterSchema => _schema.Value;

	internal override JsonElement? ResultSchema => _resultSchema.Value;

	internal override bool TryBindArguments(JsonElement? json, out object? arguments, out string? error)
	{
		bool bound = TryBind(json, out TArguments? typed, out error);

		arguments = typed;

		return bound;
	}

	internal override async Task<object?> InvokeAsync(object? arguments, CommandContext context, CancellationToken cancellationToken)
	{
		if (arguments is not TArguments typed)
			throw new ArgumentException($"The arguments are not a {typeof(TArguments).Name}.", nameof(arguments));

		return await handlerAsync(typed, context, cancellationToken).ConfigureAwait(false);
	}

	internal override JsonElement? ToResultElement(object? result)
	{
		if (typeof(TResult) == typeof(NoResult))
			return null;

		return resultInfo is null ? CommandJson.ToElement(result is TResult typed ? typed : default) : CommandJson.ToElement(result, resultInfo);
	}

	private bool TryBind(JsonElement? json, out TArguments? arguments, out string? error)
	{
		return argumentsInfo is null
			? CommandJson.TryBind(json, out arguments, out error)
			: CommandJson.TryBind(json, typeInfo: argumentsInfo, out arguments, out error);
	}
}
