using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Nickelony.Toolkit.Commands;

/// <summary>Describes one command to the catalog and the runner: its id, kind, display text, parameter schema and handler.</summary>
/// <remarks>
/// A descriptor is immutable: the <c>With</c> methods return copies.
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
	private readonly Func<bool>? _isChecked;

	private CommandDescriptor(
		string id,
		CommandKind kind,
		CommandInvoker invoker,
		string? title,
		string? category,
		string? description,
		Func<string?>? availability,
		DescriptorSurface surface
	)
	{
		Id = id;
		Kind = kind;
		Title = title;
		Category = category;
		Description = description;
		MenuPlacement = surface.MenuPlacement;
		ToolbarPlacement = surface.ToolbarPlacement;
		AccessKey = surface.AccessKey;
		IconId = surface.IconId;

		_invoker = invoker;
		_availability = availability;
		_isChecked = surface.IsChecked;
	}

	// What a menu or a toolbar needs beyond the title: the fields that the surface methods set and every other copy carries along.
	private readonly record struct DescriptorSurface(
		CommandPlacement? MenuPlacement,
		CommandPlacement? ToolbarPlacement,
		char? AccessKey,
		string? IconId,
		Func<bool>? IsChecked
	);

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

	/// <summary>Where a menu lists the command, or <see langword="null"/> when no menu does.</summary>
	public CommandPlacement? MenuPlacement { get; }

	/// <summary>Where a toolbar lists the command, or <see langword="null"/> when no toolbar does.</summary>
	public CommandPlacement? ToolbarPlacement { get; }

	/// <summary>
	/// The character of <see cref="Title"/> that a menu marks as the access key, or <see langword="null"/> when the command has none.
	/// </summary>
	/// <remarks>
	/// The title stays plain text. A surface marks the first occurrence of the character in the title, ignoring case,
	/// and marks nothing when the title does not contain it.
	/// </remarks>
	public char? AccessKey { get; }

	/// <summary>The key of the icon that a surface shows beside the command, or <see langword="null"/> when it shows none.</summary>
	/// <remarks>
	/// The key is the host's own: the host's icon factory resolves it, and the library never reads it.
	/// </remarks>
	public string? IconId { get; }

	/// <summary>Whether the command has a checked state, which a menu shows as a check mark and a toolbar as a pressed button.</summary>
	public bool IsCheckable => _isChecked is not null;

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

	/// <summary>
	/// The JSON schema of the answer, generated from the result type on first use, or <see langword="null"/> when the command answers with nothing.
	/// </summary>
	/// <remarks>
	/// The schema follows the rules of <see cref="ParameterSchema"/>, so a <see cref="System.ComponentModel.DescriptionAttribute"/> on a member
	/// becomes a <c>description</c>. A preset has the schema of its target.
	/// </remarks>
	public JsonElement? ResultSchema => _invoker.ResultSchema;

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

	/// <summary>Creates a command that takes an arguments record and answers with data, reading both types from a source-generated context.</summary>
	/// <typeparam name="TArguments">The arguments record, bound from the JSON of the request. It serializes as a JSON object.</typeparam>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <param name="id">The id of the command.</param>
	/// <param name="kind">What the command does to the host.</param>
	/// <param name="argumentsInfo">
	/// The type information of <typeparamref name="TArguments"/>, from a <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>.
	/// </param>
	/// <param name="resultInfo">The type information of <typeparamref name="TResult"/>, from the same or another context.</param>
	/// <param name="handler">Runs the command.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="argumentsInfo"/>, <paramref name="resultInfo"/> or <paramref name="handler"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character, <paramref name="kind"/> is not a defined value,
	/// or <paramref name="argumentsInfo"/> does not serialize as a JSON object, so no request could bind it.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The overload binds, serializes and generates the schemas without reflection
	/// over the two types, so it works under native AOT. The options of the contexts decide the rules, so a context that reads what the reflection
	/// overload reads sets camel-case names, case-insensitive names, strict numbers, an error for an unmapped member, nullable annotations,
	/// required constructor parameters and string enums with camel-case names.
	/// </para>
	/// <para>
	/// The schemas read the <see cref="System.ComponentModel.DescriptionAttribute"/> of a member through the attribute provider
	/// of the type information.
	/// </para>
	/// </remarks>
	public static CommandDescriptor Create<TArguments, TResult>(
		string id,
		CommandKind kind,
		JsonTypeInfo<TArguments> argumentsInfo,
		JsonTypeInfo<TResult> resultInfo,
		Func<TArguments, CommandContext, CancellationToken, Task<TResult>> handler
	)
	{
		ArgumentNullException.ThrowIfNull(argumentsInfo);
		ArgumentNullException.ThrowIfNull(resultInfo);
		ArgumentNullException.ThrowIfNull(handler);

		if (!CommandJson.IsObject(argumentsInfo))
			throw new ArgumentException($"The arguments type {typeof(TArguments).Name} must serialize as a JSON object, so a request can bind it.");

		return Build(id, kind, new TypedCommandInvoker<TArguments, TResult>(handler, argumentsInfo, resultInfo));
	}

	/// <summary>Creates a command that takes no arguments and answers with data, reading the answer from a source-generated context.</summary>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <param name="id">The id of the command.</param>
	/// <param name="kind">What the command does to the host.</param>
	/// <param name="resultInfo">
	/// The type information of <typeparamref name="TResult"/>, from a <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>.
	/// </param>
	/// <param name="handler">Runs the command.</param>
	/// <exception cref="ArgumentNullException"><paramref name="resultInfo"/> or <paramref name="handler"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character, or <paramref name="kind"/> is not a defined value.
	/// </exception>
	/// <remarks>
	/// The overload serializes the answer without reflection over its type. The remarks of
	/// <see cref="Create{TArguments, TResult}(string, CommandKind, JsonTypeInfo{TArguments}, JsonTypeInfo{TResult}, Func{TArguments, CommandContext, CancellationToken, Task{TResult}})"/>
	/// say which options the context sets.
	/// </remarks>
	public static CommandDescriptor Create<TResult>(
		string id,
		CommandKind kind,
		JsonTypeInfo<TResult> resultInfo,
		Func<CommandContext, CancellationToken, Task<TResult>> handler
	)
	{
		ArgumentNullException.ThrowIfNull(resultInfo);
		ArgumentNullException.ThrowIfNull(handler);

		return Build(
			id,
			kind,
			new TypedCommandInvoker<NoArguments, TResult>((_, context, cancellationToken) => handler(context, cancellationToken), resultInfo: resultInfo)
		);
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
		return new CommandDescriptor(Id, Kind, invoker: _invoker, title, Category, Description, availability: _availability, surface: GetSurface());
	}

	/// <summary>Returns a copy of the descriptor with a category.</summary>
	/// <param name="category">The group a command list shows the command under.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException"><paramref name="category"/> is <see langword="null"/>, empty or whitespace-only.</exception>
	public CommandDescriptor WithCategory(string category)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(category);
		return new CommandDescriptor(Id, Kind, invoker: _invoker, Title, category, Description, availability: _availability, surface: GetSurface());
	}

	/// <summary>Returns a copy of the descriptor with a description.</summary>
	/// <param name="description">What the command does and when to prefer it, in words an agent reads.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException"><paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.</exception>
	public CommandDescriptor WithDescription(string description)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		return new CommandDescriptor(Id, Kind, invoker: _invoker, Title, Category, description, availability: _availability, surface: GetSurface());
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
		return new CommandDescriptor(Id, Kind, invoker: _invoker, Title, Category, Description, availability: getUnavailableReason, surface: GetSurface());
	}

	/// <summary>Returns a copy of the descriptor that a menu lists.</summary>
	/// <param name="menu">
	/// The menu that lists the command, as a path of plain-text names separated by <c>/</c>, such as <c>File</c> or <c>File/Recent</c>.
	/// The menus appear in the order the catalog first names them.
	/// </param>
	/// <param name="beginsGroup">Whether a separator comes before the command, unless the command is the first one of its menu.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="menu"/> is not a path, or the command needs arguments, because a menu item sends none.
	/// </exception>
	public CommandDescriptor WithMenuPlacement(string menu, bool beginsGroup = false)
	{
		var placement = new CommandPlacement(menu, beginsGroup, isPath: true);
		RequireRunsWithoutArguments();

		return Copy(GetSurface() with { MenuPlacement = placement });
	}

	/// <summary>Returns a copy of the descriptor that a toolbar lists.</summary>
	/// <param name="toolbar">
	/// The plain-text name of the toolbar that lists the command. The toolbars appear in the order the catalog first names them.
	/// </param>
	/// <param name="beginsGroup">Whether a separator comes before the command, unless the command is the first one of its toolbar.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="toolbar"/> is empty, whitespace-only or a path, or the command needs arguments, because a toolbar button sends none.
	/// </exception>
	public CommandDescriptor WithToolbarPlacement(string toolbar, bool beginsGroup = false)
	{
		var placement = new CommandPlacement(toolbar, beginsGroup, isPath: false);
		RequireRunsWithoutArguments();

		return Copy(GetSurface() with { ToolbarPlacement = placement });
	}

	/// <summary>Returns a copy of the descriptor with the character of its title that a menu marks as the access key.</summary>
	/// <param name="accessKey">A letter or a digit.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException"><paramref name="accessKey"/> is not a letter or a digit.</exception>
	public CommandDescriptor WithAccessKey(char accessKey)
	{
		if (!char.IsLetterOrDigit(accessKey))
			throw new ArgumentException("The access key must be a letter or a digit.", nameof(accessKey));

		return Copy(GetSurface() with { AccessKey = accessKey });
	}

	/// <summary>Returns a copy of the descriptor with the key of the icon that a surface shows beside it.</summary>
	/// <param name="iconId">The host's key of the icon.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException"><paramref name="iconId"/> is <see langword="null"/>, empty or whitespace-only.</exception>
	public CommandDescriptor WithIcon(string iconId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(iconId);
		return Copy(GetSurface() with { IconId = iconId });
	}

	/// <summary>Returns a copy of the descriptor with a checked state.</summary>
	/// <param name="getIsChecked">
	/// Tells whether the command is on now. It runs on the dispatcher thread of the runner and stays cheap, like the availability check, and the host
	/// calls <see cref="CommandRunner.NotifyStateChanged"/> when its answer changes.
	/// </param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="getIsChecked"/> is <see langword="null"/>.</exception>
	public CommandDescriptor WithChecked(Func<bool> getIsChecked)
	{
		ArgumentNullException.ThrowIfNull(getIsChecked);
		return Copy(GetSurface() with { IsChecked = getIsChecked });
	}

	/// <summary>Asks the checked state whether the command is on now.</summary>
	/// <returns><see langword="true"/> when the command declares a checked state and it is on; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The method calls the check of the host, so an exception of the check reaches the caller.
	/// </remarks>
	public bool GetIsChecked() => _isChecked?.Invoke() ?? false;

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

	private DescriptorSurface GetSurface() => new(MenuPlacement, ToolbarPlacement, AccessKey, IconId, IsChecked: _isChecked);

	private CommandDescriptor Copy(DescriptorSurface surface) =>
		new(Id, Kind, invoker: _invoker, Title, Category, Description, availability: _availability, surface);

	private void RequireRunsWithoutArguments()
	{
		if (!RunsWithoutArguments)
			throw new ArgumentException($"The command '{Id}' needs arguments, and a menu or a toolbar sends none, so it cannot be placed on one.");
	}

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

		return new CommandDescriptor(id, kind, invoker, title: null, category: null, description: null, availability: null, surface: default);
	}
}
