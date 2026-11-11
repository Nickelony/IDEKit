using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

internal sealed class PresetCommandInvoker(string targetId, CommandInvoker target, object presetArguments) : CommandInvoker
{
	private static readonly Lazy<JsonElement> s_schema = new(static () => CommandJson.CreateSchema(typeof(NoArguments)));

	internal override string? PresetTargetId => targetId;

	internal override Type ArgumentsType => typeof(NoArguments);

	internal override bool BindsWithoutArguments => true;

	internal override JsonElement ParameterSchema => s_schema.Value;

	internal override JsonElement? ResultSchema => target.ResultSchema;

	internal override bool TryBindArguments(JsonElement? json, out object? arguments, out string? error)
	{
		arguments = presetArguments;

		// A preset takes no arguments, so a request binds to the empty record exactly as it does for a command that takes none: a member or a
		// value that is no object is refused.
		return CommandJson.TryBind<NoArguments>(json, out _, out error);
	}

	internal override Task<object?> InvokeAsync(object? arguments, CommandContext context, CancellationToken cancellationToken) =>
		target.InvokeAsync(arguments, context, cancellationToken);

	internal override JsonElement? ToResultElement(object? result) => target.ToResultElement(result);
}
