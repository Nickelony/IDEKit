using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>Describes one command to the catalog and the runner: its id, kind, display text, parameter schema and handler.</summary>
/// <remarks>
/// A descriptor is immutable: <see cref="WithTitle"/> and <see cref="WithCategory"/> return copies. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#targets-are-parameters">commands guide</see> says why a
/// parameter an agent may omit needs a default value.
/// </remarks>
public sealed class CommandDescriptor
{
	private readonly CommandInvoker _invoker;

	private CommandDescriptor(string id, CommandKind kind, CommandInvoker invoker, string? title, string? category)
	{
		Id = id;
		Kind = kind;
		Title = title;
		Category = category;
		_invoker = invoker;
	}

	/// <summary>The id of the command, unique in a catalog; ids compare ordinally.</summary>
	public string Id { get; }

	/// <summary>What the command does to the host and whether it needs a person.</summary>
	public CommandKind Kind { get; }

	/// <summary>The human-readable name of the command, or <see langword="null"/> when a list shows its <see cref="Id"/>.</summary>
	public string? Title { get; }

	/// <summary>The group a command list shows the command under, such as <c>Rooms</c>, or <see langword="null"/> when it has none.</summary>
	public string? Category { get; }

	/// <summary>Whether the command is a preset of another command, with its arguments filled in.</summary>
	public bool IsPreset => _invoker.IsPreset;

	/// <summary>Whether a request that sends no arguments binds, so a key, a menu or a palette entry can run the command.</summary>
	/// <remarks>
	/// It is <see langword="true"/> for a preset, for a command that takes no arguments and for one whose arguments record gives every member a default.
	/// A command can still end as <see cref="CommandRunOutcome.Unavailable"/>, because binding is not availability.
	/// </remarks>
	public bool RunsWithoutArguments => _invoker.BindsWithoutArguments;

	/// <summary>The JSON schema of the arguments, generated from the arguments record on first use.</summary>
	/// <remarks>
	/// A member without a default is listed under <c>required</c>, and a <see cref="System.ComponentModel.DescriptionAttribute"/> becomes a
	/// <c>description</c>. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#arguments-and-the-schema">commands guide</see> lists the rest.
	/// </remarks>
	public JsonElement ParameterSchema => _invoker.ParameterSchema;

	/// <summary>Creates a command that takes an arguments record and answers with data.</summary>
	/// <typeparam name="TArguments">The arguments record, bound from the JSON of the request.</typeparam>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty or holds whitespace, or <paramref name="kind"/> is not a defined value.</exception>
	/// <remarks>A handler that cannot run now throws <see cref="CommandUnavailableException"/>.</remarks>
	public static CommandDescriptor Create<TArguments, TResult>(
		string id,
		CommandKind kind,
		Func<TArguments, CommandContext, CancellationToken, Task<TResult>> handler
	)
	{
		ArgumentNullException.ThrowIfNull(handler);

		return Build(id, kind, new TypedCommandInvoker<TArguments, TResult>(handler));
	}

	/// <summary>Creates a command that takes no arguments and answers with data.</summary>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty or holds whitespace, or <paramref name="kind"/> is not a defined value.</exception>
	public static CommandDescriptor Create<TResult>(string id, CommandKind kind, Func<CommandContext, CancellationToken, Task<TResult>> handler)
	{
		ArgumentNullException.ThrowIfNull(handler);

		return Build(
			id,
			kind,
			new TypedCommandInvoker<NoArguments, TResult>((_, context, cancellationToken) => handler(context, cancellationToken))
		);
	}

	/// <summary>Creates a command that takes no arguments and answers with nothing.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty or holds whitespace, or <paramref name="kind"/> is not a defined value.</exception>
	/// <remarks>
	/// A command answers with data wherever it can. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#a-command-returns-data">commands guide</see> says when
	/// it has nothing to say.
	/// </remarks>
	public static CommandDescriptor CreateWithoutResult(string id, CommandKind kind, Func<CommandContext, CancellationToken, Task> handler)
	{
		ArgumentNullException.ThrowIfNull(handler);

		return Build(
			id,
			kind,
			new TypedCommandInvoker<NoArguments, NoResult>(
				async (_, context, cancellationToken) =>
				{
					await handler(context, cancellationToken).ConfigureAwait(false);

					return new NoResult();
				}
			)
		);
	}

	/// <summary>Creates a command that runs another command with its arguments filled in, so a key, a menu or the palette can run it.</summary>
	/// <typeparam name="TArguments">The arguments record of the target.</typeparam>
	/// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="arguments"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace, <paramref name="target"/> is a preset or takes no arguments, or <typeparamref name="TArguments"/> is not its arguments record.
	/// </exception>
	/// <remarks>The preset has the kind of its target and runs it whether or not the catalog lists the target.</remarks>
	public static CommandDescriptor Preset<TArguments>(string id, CommandDescriptor target, TArguments arguments)
	{
		ArgumentNullException.ThrowIfNull(target);

		if (arguments is null)
			throw new ArgumentNullException(nameof(arguments));

		if (target.IsPreset)
			throw new ArgumentException($"The command '{target.Id}' is a preset, and a preset takes no arguments to fill in.", nameof(target));

		if (target._invoker.ArgumentsType == typeof(NoArguments))
			throw new ArgumentException($"The command '{target.Id}' takes no arguments, so a preset of it fills in nothing.", nameof(target));

		if (target._invoker.ArgumentsType != typeof(TArguments))
		{
			throw new ArgumentException(
				$"The command '{target.Id}' takes {target._invoker.ArgumentsType.Name}, and the preset arguments are {typeof(TArguments).Name}.",
				nameof(arguments)
			);
		}

		return Build(id, target.Kind, new PresetCommandInvoker(target._invoker, arguments));
	}

	/// <summary>Returns a copy of the descriptor with a title.</summary>
	/// <param name="title">The human-readable name of the command.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException"><paramref name="title"/> is <see langword="null"/>, empty or whitespace-only.</exception>
	public CommandDescriptor WithTitle(string title)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);

		return new CommandDescriptor(Id, Kind, _invoker, title, Category);
	}

	/// <summary>Returns a copy of the descriptor with a category.</summary>
	/// <param name="category">The group a command list shows the command under.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException"><paramref name="category"/> is <see langword="null"/>, empty or whitespace-only.</exception>
	public CommandDescriptor WithCategory(string category)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(category);

		return new CommandDescriptor(Id, Kind, _invoker, Title, category);
	}

	internal bool TryBindArguments(JsonElement? json, out object? arguments, out string? error) => _invoker.TryBindArguments(json, out arguments, out error);

	internal Task<object?> InvokeAsync(object? arguments, CommandContext context, CancellationToken cancellationToken) =>
		_invoker.InvokeAsync(arguments, context, cancellationToken);

	internal JsonElement? ToResultElement(object? result) => _invoker.ToResultElement(result);

	private static CommandDescriptor Build(string id, CommandKind kind, CommandInvoker invoker)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);

		if (id.Any(char.IsWhiteSpace))
			throw new ArgumentException($"The command id '{id}' must not hold whitespace, so it stays one token wherever it is written.", nameof(id));

		if (!Enum.IsDefined(kind))
			throw new ArgumentException("The kind must be a defined value.", nameof(kind));

		return new CommandDescriptor(id, kind, invoker, title: null, category: null);
	}
}
