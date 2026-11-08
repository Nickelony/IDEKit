using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>Describes one command to the catalog and the runner: its id, kind, display text, parameter schema and handler.</summary>
/// <remarks>
/// A descriptor is immutable: <see cref="WithTitle"/>, <see cref="WithCategory"/>,
/// <see cref="WithDescription"/> and <see cref="WithAvailability"/> return copies.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#targets-are-parameters">commands guide</see> says
/// why a parameter an agent may omit needs a default value.
/// </remarks>
public sealed class CommandDescriptor
{
	/// <summary>The length of the longest id a command takes, in characters.</summary>
	public static int MaxIdLength { get; } = 256;

	/// <summary>Tells whether a string can be the id of a command: one to <see cref="MaxIdLength"/> characters and no whitespace.</summary>
	/// <remarks>
	/// A control character is refused too. A host that takes an id from outside, such as a tool call, checks it here before it logs or echoes it.
	/// </remarks>
	public static bool IsValidId([NotNullWhen(true)] string? id) =>
		!string.IsNullOrEmpty(id) && id.Length <= MaxIdLength && CommandRequestText.IsValidId(id);

	private readonly CommandInvoker _invoker;
	private readonly Func<string?>? _availability;

	private CommandDescriptor(
		string id,
		CommandKind kind,
		CommandInvoker invoker,
		string? title,
		string? category,
		string? description,
		Func<string?>? availability
	)
	{
		Id = id;
		Kind = kind;
		Title = title;
		Category = category;
		Description = description;

		_invoker = invoker;
		_availability = availability;
	}

	/// <summary>The id of the command, unique in a catalog; ids compare ordinally.</summary>
	public string Id { get; }

	/// <summary>What the command does to the host and whether it needs a person.</summary>
	public CommandKind Kind { get; }

	/// <summary>The human-readable name of the command, or <see langword="null"/> when a list shows its <see cref="Id"/>.</summary>
	/// <remarks>
	/// The title is plain text that a surface shows as written; a mnemonic or an access key arrives as a separate member.
	/// </remarks>
	public string? Title { get; }

	/// <summary>The group a command list shows the command under, such as <c>Rooms</c>, or <see langword="null"/> when it has none.</summary>
	public string? Category { get; }

	/// <summary>What the command does and when to prefer it over a similar one, or <see langword="null"/> when it has no description.</summary>
	/// <remarks>
	/// An agent reads it in the command list before it asks for the schema, so a command an agent can reach carries one. A preset does not inherit
	/// the description of its target, as it does not inherit the title or the category.
	/// </remarks>
	public string? Description { get; }

	/// <summary>Whether the command is a preset of another command, with its arguments filled in.</summary>
	public bool IsPreset => PresetTargetId is not null;

	/// <summary>The id of the command that a preset runs, or <see langword="null"/> when the command is not a preset.</summary>
	/// <remarks>
	/// The catalog may not list the target, because a preset runs it either way.
	/// </remarks>
	public string? PresetTargetId => _invoker.PresetTargetId;

	/// <summary>Whether a request that sends no arguments binds, so a key, a menu or a palette entry can run the command.</summary>
	/// <remarks>
	/// It is <see langword="true"/> for a preset, for a command that takes no arguments and for one whose arguments record gives
	/// every member a default. A command can still end as <see cref="CommandRunOutcome.Unavailable"/>, because binding is not availability.
	/// </remarks>
	public bool RunsWithoutArguments => _invoker.BindsWithoutArguments;

	/// <summary>The JSON schema of the arguments, generated from the arguments record on first use.</summary>
	/// <remarks>
	/// A member without a default
	/// is listed under <c>required</c>, and a <see cref="System.ComponentModel.DescriptionAttribute"/> becomes a <c>description</c>.
	/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#arguments-and-the-schema">commands guide</see> lists
	/// the rest.
	/// </remarks>
	public JsonElement ParameterSchema => _invoker.ParameterSchema;

	/// <summary>Creates a command that takes an arguments record and answers with data.</summary>
	/// <typeparam name="TArguments">The arguments record, bound from the JSON of the request. It serializes as a JSON object.</typeparam>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character, <paramref name="kind"/> is not a defined value,
	/// or <typeparamref name="TArguments"/> does not serialize as a JSON object, so no request could bind it.
	/// </exception>
	/// <remarks>
	/// A handler that cannot run now throws <see cref="CommandUnavailableException"/>, and one that rejects an argument that bound, such as the id
	/// of a room that does not exist, throws <see cref="CommandInvalidArgumentsException"/>.
	/// </remarks>
	public static CommandDescriptor Create<TArguments, TResult>(
		string id,
		CommandKind kind,
		Func<TArguments, CommandContext, CancellationToken, Task<TResult>> handler
	)
	{
		ArgumentNullException.ThrowIfNull(handler);

		if (!CommandJson.IsObject(typeof(TArguments)))
			throw new ArgumentException($"The arguments type {typeof(TArguments).Name} must serialize as a JSON object, so a request can bind it.");

		return Build(id, kind, new TypedCommandInvoker<TArguments, TResult>(handler));
	}

	/// <summary>Creates a command that takes no arguments and answers with data.</summary>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character, or <paramref name="kind"/> is not a defined value.
	/// </exception>
	public static CommandDescriptor Create<TResult>(string id, CommandKind kind, Func<CommandContext, CancellationToken, Task<TResult>> handler)
	{
		ArgumentNullException.ThrowIfNull(handler);
		return Build(id, kind, new TypedCommandInvoker<NoArguments, TResult>((_, context, cancellationToken) => handler(context, cancellationToken)));
	}

	/// <summary>Creates a command that takes no arguments and answers with nothing.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character, <paramref name="kind"/> is not a defined value,
	/// or it is <see cref="CommandKind.Query"/>, because a query answers with data.
	/// </exception>
	/// <remarks>
	/// A command answers with data wherever it can.
	/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#a-command-returns-data">commands guide</see> says
	/// when it has nothing to say.
	/// </remarks>
	public static CommandDescriptor CreateWithoutResult(string id, CommandKind kind, Func<CommandContext, CancellationToken, Task> handler)
	{
		ArgumentNullException.ThrowIfNull(handler);

		if (kind == CommandKind.Query)
			throw new ArgumentException("A query answers with data, so it cannot be created without a result.", nameof(kind));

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
	/// <paramref name="id"/> is empty or holds whitespace or a control character, <paramref name="target"/> is a preset or takes no arguments,
	/// or <typeparamref name="TArguments"/> is not its arguments record.
	/// </exception>
	/// <remarks>
	/// The preset has the kind and the availability check of its target and runs it whether or not the catalog lists the target. It has no title,
	/// category or description until it is given one.
	/// </remarks>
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

		CommandDescriptor preset = Build(id, target.Kind, new PresetCommandInvoker(target.Id, target._invoker, arguments));

		return target._availability is { } availability ? preset.WithAvailability(availability) : preset;
	}

	/// <summary>Returns a copy of the descriptor with a title.</summary>
	/// <param name="title">The human-readable name of the command.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException"><paramref name="title"/> is <see langword="null"/>, empty or whitespace-only.</exception>
	public CommandDescriptor WithTitle(string title)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);
		return new CommandDescriptor(Id, Kind, invoker: _invoker, title, Category, Description, availability: _availability);
	}

	/// <summary>Returns a copy of the descriptor with a category.</summary>
	/// <param name="category">The group a command list shows the command under.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException"><paramref name="category"/> is <see langword="null"/>, empty or whitespace-only.</exception>
	public CommandDescriptor WithCategory(string category)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(category);
		return new CommandDescriptor(Id, Kind, invoker: _invoker, Title, category, Description, availability: _availability);
	}

	/// <summary>Returns a copy of the descriptor with a description.</summary>
	/// <param name="description">What the command does and when to prefer it, in words an agent reads.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException"><paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.</exception>
	public CommandDescriptor WithDescription(string description)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		return new CommandDescriptor(Id, Kind, invoker: _invoker, Title, Category, description, availability: _availability);
	}

	/// <summary>Returns a copy of the descriptor with the check that tells whether a run without arguments can start now.</summary>
	/// <param name="getUnavailableReason">
	/// Returns <see langword="null"/> when the command can run, and otherwise the reason it cannot, in words that say what to change.
	/// It runs on the dispatcher thread of the runner, so it reads host state without marshaling, and it stays cheap because a key press,
	/// a menu and a palette listing ask for it.
	/// </param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="getUnavailableReason"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The check answers one question: can a run with no arguments start.
	/// A run with arguments skips it, and its handler decides, because only the handler can tell whether the arguments name something that exists.
	/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#availability">commands guide</see> owns the rest.
	/// </remarks>
	public CommandDescriptor WithAvailability(Func<string?> getUnavailableReason)
	{
		ArgumentNullException.ThrowIfNull(getUnavailableReason);
		return new CommandDescriptor(Id, Kind, invoker: _invoker, Title, Category, Description, availability: getUnavailableReason);
	}

	/// <summary>Asks the availability check why a run without arguments cannot start now.</summary>
	/// <returns>The reason, or <see langword="null"/> when the command can run or declares no check.</returns>
	/// <remarks>
	/// The method calls the check of the host, so an exception of the check reaches the caller.
	/// </remarks>
	public string? GetUnavailableReason() => _availability?.Invoke();

	internal bool TryBindArguments(JsonElement? json, out object? arguments, out string? error) =>
		_invoker.TryBindArguments(json, out arguments, out error);

	internal Task<object?> InvokeAsync(object? arguments, CommandContext context, CancellationToken cancellationToken) =>
		_invoker.InvokeAsync(arguments, context, cancellationToken);

	internal JsonElement? ToResultElement(object? result) => _invoker.ToResultElement(result);

	private static CommandDescriptor Build(string id, CommandKind kind, CommandInvoker invoker)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);

		if (!IsValidId(id))
		{
			throw new ArgumentException(
				id.Length > MaxIdLength
					? $"The command id must not be longer than {MaxIdLength} characters."
					: $"The command id '{id}' must not hold whitespace or a control character, so it stays one token wherever it is written.",

				nameof(id)
			);
		}

		if (!Enum.IsDefined(kind))
			throw new ArgumentException("The kind must be a defined value.", nameof(kind));

		return new CommandDescriptor(id, kind, invoker, title: null, category: null, description: null, availability: null);
	}
}
