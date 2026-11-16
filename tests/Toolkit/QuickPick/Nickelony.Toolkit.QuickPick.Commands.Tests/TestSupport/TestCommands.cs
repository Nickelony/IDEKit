using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands.Tests;

/// <summary>
/// The commands of the suite: one for each shape a palette decides on, namely the kind,
/// the title and whether it needs arguments.
/// </summary>
internal static class TestCommands
{
	/// <summary>An arguments record with a required member, so a request that sends none does not bind.</summary>
	public sealed record CountArguments(int Count);

	/// <summary>An arguments record that gives every member a default, so a request that sends none binds.</summary>
	public sealed record MarginArguments(int Margin = 5);

	public sealed record Done(int Count);

	/// <summary>
	/// Creates a command that takes no arguments, answers with nothing and records its id in <paramref name="ran"/>
	/// when it runs.
	/// </summary>
	public static CommandDescriptor Simple(
		string id,
		string? title = null,
		string? category = null,
		CommandKind kind = CommandKind.Action,
		List<string>? ran = null,
		Func<string?>? availability = null
	)
	{
		// A query answers with data, so it cannot be created without a result.
		CommandDescriptor command =
			kind == CommandKind.Query
				? CommandDescriptor.Create<int>(
					id,
					kind,

					(_, _) =>
					{
						ran?.Add(id);
						return Task.FromResult(0);
					}
				)
				: CommandDescriptor.CreateWithoutResult(
					id,
					kind,

					(_, _) =>
					{
						ran?.Add(id);
						return Task.CompletedTask;
					}
				);

		command = Decorate(command, title, category);

		return availability is null ? command : command.WithAvailability(availability);
	}

	/// <summary>Creates a command whose handler is <paramref name="handler"/>.</summary>
	public static CommandDescriptor WithHandler(
		string id,
		Func<CommandContext, CancellationToken, Task> handler,
		CommandKind kind = CommandKind.Action
	)
	{
		return CommandDescriptor.CreateWithoutResult(id, kind, handler);
	}

	/// <summary>Creates a command that needs <see cref="CountArguments"/>.</summary>
	public static CommandDescriptor NeedsArguments(string id, string? title = null)
	{
		return Decorate(
			CommandDescriptor.Create<CountArguments, Done>(id, CommandKind.Action, (arguments, _, _) => Task.FromResult(new Done(arguments.Count))),
			title,
			category: null
		);
	}

	/// <summary>Creates a command whose arguments all have a default.</summary>
	public static CommandDescriptor AllDefaults(string id) =>
		CommandDescriptor.Create<MarginArguments, Done>(id, CommandKind.Action, (arguments, _, _) => Task.FromResult(new Done(arguments.Margin)));

	private static CommandDescriptor Decorate(CommandDescriptor command, string? title, string? category)
	{
		if (title is not null)
			command = command.WithTitle(title);

		return category is null ? command : command.WithCategory(category);
	}
}
