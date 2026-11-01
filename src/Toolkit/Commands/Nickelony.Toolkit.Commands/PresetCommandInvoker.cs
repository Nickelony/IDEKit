using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

internal sealed class PresetCommandInvoker(CommandInvoker target, object presetArguments) : CommandInvoker
{
	private static readonly Lazy<JsonElement> s_schema = new(static () => CommandJson.CreateSchema(typeof(NoArguments)));

	internal override bool IsPreset => true;

	internal override Type ArgumentsType => typeof(NoArguments);

	internal override bool BindsWithoutArguments => true;

	internal override JsonElement ParameterSchema => s_schema.Value;

	internal override bool TryBindArguments(JsonElement? json, out object? arguments, out string? error)
	{
		arguments = presetArguments;
		error = null;

		if (json is { ValueKind: JsonValueKind.Object } given && given.EnumerateObject().Any())
		{
			error = $"Invalid argument '{given.EnumerateObject().First().Name}': this command takes no arguments.";
			return false;
		}

		return true;
	}

	internal override Task<object?> InvokeAsync(object? arguments, CommandContext context, CancellationToken cancellationToken) =>
		target.InvokeAsync(arguments, context, cancellationToken);

	internal override JsonElement? ToResultElement(object? result) => target.ToResultElement(result);
}
