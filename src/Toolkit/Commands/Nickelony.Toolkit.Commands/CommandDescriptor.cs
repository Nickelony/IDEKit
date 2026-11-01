using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>Describes one command to the catalog and the runner: its id, kind, display text, parameter schema and handler.</summary>
/// <remarks>
/// <para>
/// A descriptor is immutable. <see cref="WithTitle"/> and <see cref="WithCategory"/> return a copy that carries display text, which a shortcut
/// editor or a command palette shows beside the id.
/// </para>
/// <para>
/// The handler of a command that takes arguments receives a record, and the parameter schema is generated from that record, so the schema
/// cannot drift from the code. A parameter an agent may omit, such as a target that falls back to the selection, needs a default value in the
/// record, or the schema marks it required.
/// </para>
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

	/// <summary>The JSON schema of the arguments, generated from the arguments record on first use.</summary>
	/// <remarks>
	/// The schema is an object schema. A command with no arguments, and a preset, give an object with no members. A member without a default is
	/// listed under <c>required</c>, and a <see cref="System.ComponentModel.DescriptionAttribute"/> on a member or on the record becomes a
	/// <c>description</c>. The schema forbids members it does not list, because binding rejects them.
	/// </remarks>
	public JsonElement ParameterSchema => _invoker.ParameterSchema;

	/// <summary>Creates a command that takes an arguments record and answers with data.</summary>
	/// <typeparam name="TArguments">The arguments record, bound from the JSON of the request.</typeparam>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <param name="id">The id of the command.</param>
	/// <param name="kind">What the command does to the host.</param>
	/// <param name="handler">
	/// Does the work. The runner calls it on the dispatcher thread when it has one, and the token is the caller's. A handler that cannot run
	/// now throws <see cref="CommandUnavailableException"/>.
	/// </param>
	/// <returns>The descriptor.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty or holds whitespace, or <paramref name="kind"/> is not a defined value.</exception>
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
	/// <param name="id">The id of the command.</param>
	/// <param name="kind">What the command does to the host.</param>
	/// <param name="handler">Does the work, as the handler of <see cref="Create{TArguments, TResult}"/> does.</param>
	/// <returns>The descriptor.</returns>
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
	/// <param name="id">The id of the command.</param>
	/// <param name="kind">What the command does to the host.</param>
	/// <param name="handler">Does the work, as the handler of <see cref="Create{TArguments, TResult}"/> does.</param>
	/// <returns>The descriptor.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty or holds whitespace, or <paramref name="kind"/> is not a defined value.</exception>
	/// <remarks>
	/// A command answers with data wherever it can, so an agent sees what it changed. This form serves the commands that have nothing to
	/// say, such as one that opens a window for a person.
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
	/// <param name="id">The id of the preset.</param>
	/// <param name="target">The command to run. The preset has its kind and runs its handler whether or not the catalog lists it.</param>
	/// <param name="arguments">The arguments to give the target on every run.</param>
	/// <returns>The descriptor. It takes no arguments of its own.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="arguments"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace, <paramref name="target"/> is a preset or takes no arguments, or
	/// <typeparamref name="TArguments"/> is not the arguments record of <paramref name="target"/>.
	/// </exception>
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
