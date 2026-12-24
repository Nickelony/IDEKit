using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Describes one command to the catalog and the runner: its id, kind, display text, parameter schema and handler.
/// </summary>
/// <remarks>
/// A descriptor is immutable: the <c>With</c> methods return copies. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#targets-are-parameters">commands guide</see>
/// says why a parameter an agent may omit needs a default value.
/// </remarks>
public sealed class CommandDescriptor
{
	/// <summary>The length of the longest id a command takes, in characters.</summary>
	public static int MaxIdCharacters { get; } = 256;

	/// <summary>
	/// Tells whether a string can be the id of a command: one to <see cref="MaxIdCharacters"/> characters
	/// and no whitespace.
	/// </summary>
	/// <remarks>
	/// A control character is refused too. A host that takes an id from outside, such as a tool call,
	/// checks it here before it logs or echoes it.
	/// </remarks>
	public static bool IsValidId([NotNullWhen(true)] string? id) =>
		!string.IsNullOrEmpty(id) && id.Length <= MaxIdCharacters && CommandRequestText.IsValidId(id);

	private readonly CommandInvoker _invoker;
	private readonly Func<string?>? _getUnavailableReason;
	private readonly Func<bool>? _isChecked;
	private readonly DescriptorState _state;

	private CommandDescriptor(
		string id,
		CommandKind kind,
		CommandInvoker invoker,
		string? title,
		string? category,
		string? description,
		Func<string?>? getUnavailableReason,
		DescriptorSurface surface,
		DescriptorState state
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
		IconKey = surface.IconKey;

		_invoker = invoker;
		_getUnavailableReason = getUnavailableReason;
		_isChecked = surface.IsChecked;
		_state = state;
	}

	// What a menu or a toolbar needs beyond the title: the fields that the surface methods set and every other copy carries along.
	private readonly record struct DescriptorSurface(
		CommandPlacement? MenuPlacement,
		CommandPlacement? ToolbarPlacement,
		char? AccessKey,
		string? IconKey,
		Func<bool>? IsChecked
	);

	// How a command is found and offered beyond its id and title: the ids it answers to, the words a search matches it by, the title that
	// follows the host's state, whether a second run is turned away while the first is under way, and whether the handler answers for an
	// unavailable command.
	private readonly record struct DescriptorState(
		IReadOnlyList<string> FormerIds,
		IReadOnlyList<string> SearchAliases,
		Func<string?>? GetContextTitle,
		bool IsSingleRun,
		Func<bool>? IsSupported,
		bool AnswersWhenUnavailable
	);

	/// <summary>The id of the command, unique in a catalog; ids compare ordinally.</summary>
	public string Id { get; }

	/// <summary>What the command does to the host and whether it needs the user.</summary>
	public CommandKind Kind { get; }

	/// <summary>
	/// The human-readable name of the command, or <see langword="null"/> when a list shows its <see cref="Id"/>.
	/// </summary>
	/// <remarks>
	/// The title is plain text that a surface shows as written; a mnemonic or an access key arrives
	/// as a separate member.
	/// </remarks>
	public string? Title { get; }

	/// <summary>
	/// The group a command list shows the command under, such as <c>Rooms</c>,
	/// or <see langword="null"/> when it has none.
	/// </summary>
	public string? Category { get; }

	/// <summary>
	/// What the command does and when to prefer
	/// it over a similar one, or <see langword="null"/> when it has no description.
	/// </summary>
	/// <remarks>
	/// An agent reads it in the command list before it asks for the schema, so a command an agent
	/// can reach carries one. A preset does not inherit the description of its target, as it does not inherit the title
	/// or the category.
	/// </remarks>
	public string? Description { get; }

	/// <summary>The ids the command answered to before, so a stored id still finds it after a rename.</summary>
	/// <remarks>
	/// <see cref="CommandCatalog"/> resolves a former id to the command, so a recorded request, a stored key binding
	/// and a recent entry that name the old id still reach it. A list shows <see cref="Id"/> only.
	/// </remarks>
	public IReadOnlyList<string> FormerIds => _state.FormerIds;

	/// <summary>
	/// Other names a search finds the command by, such as an older title or a word from another tool.
	/// </summary>
	/// <remarks>
	/// The command palette matches the query against <see cref="Title"/> and <see cref="Category"/>
	/// first and then against these names, and the <c>filter</c> of the agent bridge's <c>list_commands</c>
	/// matches them too. A name is never shown.
	/// </remarks>
	public IReadOnlyList<string> SearchAliases => _state.SearchAliases;

	/// <summary>
	/// Whether the runner turns a second run away while the first is under way,
	/// ending it as <see cref="CommandRunOutcome.Unavailable"/> at once instead of queuing it.
	/// </summary>
	public bool IsSingleRun => _state.IsSingleRun;

	/// <summary>Where a menu lists the command, or <see langword="null"/> when no menu does.</summary>
	public CommandPlacement? MenuPlacement { get; }

	/// <summary>Where a toolbar lists the command, or <see langword="null"/> when no toolbar does.</summary>
	public CommandPlacement? ToolbarPlacement { get; }

	/// <summary>
	/// The character of <see cref="Title"/> that a menu marks as the access key,
	/// or <see langword="null"/> when the command has none.
	/// </summary>
	/// <remarks>
	/// The title stays plain text. A surface marks the first occurrence of the character in the title, ignoring case,
	/// and marks nothing when the title does not contain it.
	/// </remarks>
	public char? AccessKey { get; }

	/// <summary>
	/// The key of the icon that a surface shows beside the command, or <see langword="null"/> when it shows none.
	/// </summary>
	/// <remarks>
	/// The key is the host's own: the host's icon factory resolves it, and the library never reads it.
	/// </remarks>
	public string? IconKey { get; }

	/// <summary>
	/// Whether the command has a checked state, which a menu shows as a check mark and a toolbar as a pressed button.
	/// </summary>
	public bool IsCheckable => _isChecked is not null;

	/// <summary>Whether the command is a preset of another command, with its arguments filled in.</summary>
	public bool IsPreset => PresetTargetId is not null;

	/// <summary>
	/// The id of the command that a preset runs, or <see langword="null"/> when the command is not a preset.
	/// </summary>
	/// <remarks>
	/// The catalog may not list the target, because a preset runs it either way.
	/// </remarks>
	public string? PresetTargetId => _invoker.PresetTargetId;

	/// <summary>
	/// Whether a request that sends no arguments binds, so a key, a menu or a palette entry can run the command.
	/// </summary>
	/// <remarks>
	/// It is <see langword="true"/> for a preset, for a command that takes no arguments and for one whose arguments
	/// record gives every member a default. A command can still end as <see cref="CommandRunOutcome.Unavailable"/>,
	/// because binding is not availability.
	/// </remarks>
	public bool BindsWithoutArguments => _invoker.BindsWithoutArguments;

	/// <summary>The JSON schema of the arguments, generated from the arguments record on first use.</summary>
	/// <remarks>
	/// A member without a default is listed under <c>required</c>,
	/// and a <see cref="System.ComponentModel.DescriptionAttribute"/> becomes a <c>description</c>. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#arguments-and-the-schema">commands guide</see>
	/// lists the rest.
	/// </remarks>
	public JsonElement ParameterSchema => _invoker.ParameterSchema;

	/// <summary>
	/// The JSON schema of the answer, generated from the result type on first use,
	/// or <see langword="null"/> when the command answers with nothing.
	/// </summary>
	/// <remarks>
	/// The schema follows the rules of <see cref="ParameterSchema"/>,
	/// so a <see cref="System.ComponentModel.DescriptionAttribute"/> on a member becomes a <c>description</c>.
	/// A preset has the schema of its target.
	/// </remarks>
	public JsonElement? ResultSchema => _invoker.ResultSchema;

	/// <summary>Creates a command that takes an arguments record and answers with data.</summary>
	/// <typeparam name="TArguments">
	/// The arguments record, bound from the JSON of the request. It serializes as a JSON object.
	/// </typeparam>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <exception cref="ArgumentNullException"><paramref name="handlerAsync"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character,
	/// <paramref name="kind"/> is not a defined value, or <typeparamref name="TArguments"/> does not serialize
	/// as a JSON object, so no request could bind it.
	/// </exception>
	/// <remarks>
	/// A handler that cannot run now throws <see cref="CommandUnavailableException"/>,
	/// and one that rejects an argument that bound, such as the id of a room that does not exist,
	/// throws <see cref="CommandInvalidArgumentsException"/>.
	/// </remarks>
	public static CommandDescriptor Create<TArguments, TResult>(
		string id,
		CommandKind kind,
		Func<TArguments, CommandContext, CancellationToken, Task<TResult>> handlerAsync
	)
	{
		ArgumentNullException.ThrowIfNull(handlerAsync);

		if (!CommandJson.IsObject(typeof(TArguments)))
			throw new ArgumentException($"The arguments type {typeof(TArguments).Name} must serialize as a JSON object, so a request can bind it.");

		return Build(id, kind, new TypedCommandInvoker<TArguments, TResult>(handlerAsync));
	}

	/// <summary>
	/// Creates a command that takes an arguments record and answers with data, reading both types
	/// from a source-generated context.
	/// </summary>
	/// <typeparam name="TArguments">
	/// The arguments record, bound from the JSON of the request. It serializes as a JSON object.
	/// </typeparam>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <param name="id">The id of the command.</param>
	/// <param name="kind">What the command does to the host.</param>
	/// <param name="argumentsInfo">
	/// The type information of <typeparamref name="TArguments"/>,
	/// from a <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>.
	/// </param>
	/// <param name="resultInfo">
	/// The type information of <typeparamref name="TResult"/>, from the same or another context.
	/// </param>
	/// <param name="handlerAsync">Runs the command.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="argumentsInfo"/>, <paramref name="resultInfo"/> or <paramref name="handlerAsync"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character,
	/// <paramref name="kind"/> is not a defined value, or <paramref name="argumentsInfo"/> does not serialize
	/// as a JSON object, so no request could bind it.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The overload binds, serializes and generates the schemas without reflection
	/// over the two types, so it works under native AOT. The options of the contexts decide the rules, so a context
	/// that reads what the reflection overload reads sets camel-case names, case-insensitive names, strict numbers,
	/// an error for an unmapped member, nullable annotations, required constructor parameters and string enums
	/// with camel-case names.
	/// </para>
	/// <para>
	/// The schemas read the <see cref="System.ComponentModel.DescriptionAttribute"/> of a member through the attribute
	/// provider of the type information.
	/// </para>
	/// </remarks>
	public static CommandDescriptor Create<TArguments, TResult>(
		string id,
		CommandKind kind,
		JsonTypeInfo<TArguments> argumentsInfo,
		JsonTypeInfo<TResult> resultInfo,
		Func<TArguments, CommandContext, CancellationToken, Task<TResult>> handlerAsync
	)
	{
		ArgumentNullException.ThrowIfNull(argumentsInfo);
		ArgumentNullException.ThrowIfNull(resultInfo);
		ArgumentNullException.ThrowIfNull(handlerAsync);

		if (!CommandJson.IsObject(argumentsInfo))
			throw new ArgumentException($"The arguments type {typeof(TArguments).Name} must serialize as a JSON object, so a request can bind it.");

		return Build(id, kind, new TypedCommandInvoker<TArguments, TResult>(handlerAsync, argumentsInfo, resultInfo));
	}

	/// <summary>
	/// Creates a command that takes no arguments and answers with data, reading the answer
	/// from a source-generated context.
	/// </summary>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <param name="id">The id of the command.</param>
	/// <param name="kind">What the command does to the host.</param>
	/// <param name="resultInfo">
	/// The type information of <typeparamref name="TResult"/>,
	/// from a <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>.
	/// </param>
	/// <param name="handlerAsync">Runs the command.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="resultInfo"/> or <paramref name="handlerAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character,
	/// or <paramref name="kind"/> is not a defined value.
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
		Func<CommandContext, CancellationToken, Task<TResult>> handlerAsync
	)
	{
		ArgumentNullException.ThrowIfNull(resultInfo);
		ArgumentNullException.ThrowIfNull(handlerAsync);

		return Build(
			id,
			kind,

			new TypedCommandInvoker<NoArguments, TResult>(
				(_, context, cancellationToken) => handlerAsync(context, cancellationToken),
				resultInfo: resultInfo
			)
		);
	}

	/// <summary>Creates a command that takes no arguments and answers with data.</summary>
	/// <typeparam name="TResult">The answer, serialized to JSON.</typeparam>
	/// <exception cref="ArgumentNullException"><paramref name="handlerAsync"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character,
	/// or <paramref name="kind"/> is not a defined value.
	/// </exception>
	public static CommandDescriptor Create<TResult>(string id, CommandKind kind, Func<CommandContext, CancellationToken, Task<TResult>> handlerAsync)
	{
		ArgumentNullException.ThrowIfNull(handlerAsync);
		return Build(id, kind, new TypedCommandInvoker<NoArguments, TResult>((_, context, cancellationToken) => handlerAsync(context, cancellationToken)));
	}

	/// <summary>Creates a command that takes no arguments and answers with nothing.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="handlerAsync"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character,
	/// <paramref name="kind"/> is not a defined value, or it is <see cref="CommandKind.Query"/>, because a query
	/// answers with data.
	/// </exception>
	/// <remarks>
	/// A command answers with data wherever it can. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#a-command-returns-data">commands guide</see>
	/// says when it has nothing to say.
	/// </remarks>
	public static CommandDescriptor CreateWithoutResult(string id, CommandKind kind, Func<CommandContext, CancellationToken, Task> handlerAsync)
	{
		ArgumentNullException.ThrowIfNull(handlerAsync);

		if (kind == CommandKind.Query)
			throw new ArgumentException("A query answers with data, so it cannot be created without a result.", nameof(kind));

		return Build(
			id,
			kind,

			new TypedCommandInvoker<NoArguments, NoResult>(
				async (_, context, cancellationToken) =>
				{
					await handlerAsync(context, cancellationToken).ConfigureAwait(false);
					return new NoResult();
				}
			)
		);
	}

	/// <summary>
	/// Creates a command that runs another command with its arguments filled in, so a key, a menu or the palette
	/// can run it.
	/// </summary>
	/// <typeparam name="TArguments">The arguments record of the target.</typeparam>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="target"/> or <paramref name="arguments"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="id"/> is empty or holds whitespace or a control character, <paramref name="target"/> is a preset
	/// or takes no arguments, or <typeparamref name="TArguments"/> is not its arguments record.
	/// </exception>
	/// <remarks>
	/// The preset has the kind, the availability check and the support check of its target and runs
	/// it whether or not the catalog lists the target. It has no title, category or description until it is given one.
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

		if (target._getUnavailableReason is { } getUnavailableReason)
			preset = preset.WithAvailability(getUnavailableReason);

		if (target.AnswersWhenUnavailable)
			preset = preset.WithAnswerWhenUnavailable();

		return target._state.IsSupported is { } isSupported ? preset.WithSupport(isSupported) : preset;
	}

	/// <summary>Returns a copy of the descriptor with a title.</summary>
	/// <param name="title">The human-readable name of the command.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="title"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public CommandDescriptor WithTitle(string title)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);

		return new CommandDescriptor(
			Id,
			Kind,
			invoker: _invoker,
			title,
			Category,
			Description,
			getUnavailableReason: _getUnavailableReason,
			surface: GetSurface(),
			state: _state
		);
	}

	/// <summary>Returns a copy of the descriptor with a category.</summary>
	/// <param name="category">The group a command list shows the command under.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="category"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public CommandDescriptor WithCategory(string category)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(category);

		return new CommandDescriptor(
			Id,
			Kind,
			invoker: _invoker,
			Title,
			category,
			Description,
			getUnavailableReason: _getUnavailableReason,
			surface: GetSurface(),
			state: _state
		);
	}

	/// <summary>Returns a copy of the descriptor with a description.</summary>
	/// <param name="description">What the command does and when to prefer it, in words an agent reads.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public CommandDescriptor WithDescription(string description)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);

		return new CommandDescriptor(
			Id,
			Kind,
			invoker: _invoker,
			Title,
			Category,
			description,
			getUnavailableReason: _getUnavailableReason,
			surface: GetSurface(),
			state: _state
		);
	}

	/// <summary>
	/// Returns a copy of the descriptor with the check that tells whether a run without arguments can start now.
	/// </summary>
	/// <param name="getUnavailableReason">
	/// Returns <see langword="null"/>
	/// when the command can run; otherwise, the reason it cannot run now, in words that say what to change.
	/// </param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="getUnavailableReason"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The check answers one question: can a run
	/// with no arguments start. A run with arguments skips it, and its handler decides, because only the handler
	/// can tell whether the arguments name something that exists. A run calls it on the dispatcher of the runner
	/// when the runner has one, and <see cref="CommandRunner.CanRun"/> and <see cref="CommandRunner.GetUnavailableReason"/>
	/// call it on the thread of their caller, which is the dispatcher thread, so the check reads
	/// host state without marshaling. It stays cheap because a key press, a menu and a palette listing ask for it. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#availability">commands guide</see>
	/// owns the rest.
	/// </remarks>
	public CommandDescriptor WithAvailability(Func<string?> getUnavailableReason)
	{
		ArgumentNullException.ThrowIfNull(getUnavailableReason);

		return new CommandDescriptor(
			Id,
			Kind,
			invoker: _invoker,
			Title,
			Category,
			Description,
			getUnavailableReason: getUnavailableReason,
			surface: GetSurface(),
			state: _state
		);
	}

	/// <summary>
	/// Returns a copy of the descriptor whose handler runs also while its <see cref="WithAvailability"/> check names a
	/// reason.
	/// </summary>
	/// <returns>The copy.</returns>
	/// <remarks>
	/// The surfaces still show the command dimmed with the reason, and <see cref="CommandRunner.CanRun"/> is
	/// <see langword="false"/>. A run skips the check, because its handler can tell more, such as an undo that finds what
	/// an editor held back until then, or answers in data that there is nothing to do.
	/// </remarks>
	public CommandDescriptor WithAnswerWhenUnavailable() => Copy(_state with { AnswersWhenUnavailable = true });

	/// <summary>
	/// Returns a copy of the descriptor with the check that tells whether the current document or context supports
	/// the command at all.
	/// </summary>
	/// <param name="isSupported">
	/// Returns <see langword="true"/> when the context can run the command, now or later, and <see langword="false"/>
	/// when it never can, such as Expand Selection for a language that has no selection-range provider.
	/// </param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="isSupported"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A command is in one of three states for a surface: available, unavailable
	/// for now (<see cref="WithAvailability"/>, which a menu shows dimmed with the reason),
	/// and unsupported, which a menu, a toolbar and the command palette hide. A command
	/// with no support check is supported. An unsupported command does not run from a key or a menu
	/// either: <see cref="CommandRunner.CanRun"/> is <see langword="false"/> for it, and a run that sends no arguments
	/// ends as <see cref="CommandRunOutcome.Unavailable"/>.
	/// </para>
	/// <para>
	/// The check runs on the dispatcher thread of the runner, stays cheap like the availability check,
	/// and the host calls <see cref="CommandRunner.RaiseCommandStateChanged"/> when its answer changes,
	/// such as when another document comes to the front. A check that throws counts as supported. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#unsupported-commands-are-hidden">commands guide</see>
	/// owns the rest.
	/// </para>
	/// </remarks>
	public CommandDescriptor WithSupport(Func<bool> isSupported)
	{
		ArgumentNullException.ThrowIfNull(isSupported);
		return Copy(_state with { IsSupported = isSupported });
	}

	/// <summary>Returns a copy of the descriptor that a menu lists.</summary>
	/// <param name="menu">
	/// The menu that lists the command, as a path of plain-text names separated by <c>/</c>,
	/// such as <c>File</c> or <c>File/Recent</c>. A menu stands by the lowest <paramref name="order"/> of the commands it holds, and in
	/// the order the catalog first names it for the same order.
	/// </param>
	/// <param name="beginsGroup">
	/// Whether a separator comes before the command, unless the command is the first one of its menu. When the command is the
	/// first item of a submenu, at any depth, the separator comes before the outermost submenu that it opens, unless that
	/// submenu is the first item of its parent.
	/// </param>
	/// <param name="order">
	/// Where the menu puts the command among its items, lowest first, apart from the order of a toolbar; defaults to <c>0</c>.
	/// Commands with the same order keep the order of the catalog, so a negative value puts a command before the others. A
	/// submenu stands where the lowest order of the commands it holds puts it.
	/// </param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="menu"/> is not a path, or the command needs arguments, because a menu item sends none.
	/// </exception>
	public CommandDescriptor WithMenuPlacement(string menu, bool beginsGroup = false, int order = 0)
	{
		var placement = new CommandPlacement(menu, beginsGroup, isPath: true, order);
		ValidateBindsWithoutArguments();

		return Copy(GetSurface() with { MenuPlacement = placement });
	}

	/// <summary>Returns a copy of the descriptor that a toolbar lists.</summary>
	/// <param name="toolbar">
	/// The plain-text name of the toolbar that lists the command. The toolbars appear in the order the catalog first
	/// names them.
	/// </param>
	/// <param name="beginsGroup">
	/// Whether a separator comes before the command, unless the command is the first one of its toolbar.
	/// </param>
	/// <param name="order">
	/// Where the toolbar puts the command among its buttons, lowest first, apart from the order of a menu; defaults to <c>0</c>.
	/// Commands with the same order keep the order of the catalog, so a negative value puts a command before the others.
	/// </param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="toolbar"/> is empty, whitespace-only or a path, or the command needs arguments,
	/// because a toolbar button sends none.
	/// </exception>
	public CommandDescriptor WithToolbarPlacement(string toolbar, bool beginsGroup = false, int order = 0)
	{
		var placement = new CommandPlacement(toolbar, beginsGroup, isPath: false, order);
		ValidateBindsWithoutArguments();

		return Copy(GetSurface() with { ToolbarPlacement = placement });
	}

	/// <summary>
	/// Returns a copy of the descriptor with the character of its title that a menu marks as the access key.
	/// </summary>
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
	/// <param name="iconKey">The host's key of the icon.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="iconKey"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public CommandDescriptor WithIcon(string iconKey)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(iconKey);
		return Copy(GetSurface() with { IconKey = iconKey });
	}

	/// <summary>Returns a copy of the descriptor with a checked state.</summary>
	/// <param name="isChecked">
	/// Tells whether the command is on now. It runs on the dispatcher thread of the runner
	/// and stays cheap, like the availability check, and the host calls
	/// <see cref="CommandRunner.RaiseCommandStateChanged"/> when its answer changes.
	/// </param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="isChecked"/> is <see langword="null"/>.</exception>
	public CommandDescriptor WithChecked(Func<bool> isChecked)
	{
		ArgumentNullException.ThrowIfNull(isChecked);
		return Copy(GetSurface() with { IsChecked = isChecked });
	}

	/// <summary>Returns a copy of the descriptor that also answers to the ids it had before.</summary>
	/// <param name="formerIds">
	/// The former ids, none equal to <see cref="Id"/>, each a valid id and none repeated.
	/// </param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="formerIds"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// An id is not valid (<see cref="IsValidId"/>), equals <see cref="Id"/> or repeats another.
	/// </exception>
	/// <remarks>
	/// The call replaces the former ids of the descriptor. <see cref="CommandCatalog"/> refuses a former id
	/// that is the id or the former id of another command.
	/// </remarks>
	public CommandDescriptor WithFormerIds(params string[] formerIds)
	{
		ArgumentNullException.ThrowIfNull(formerIds);

		var seen = new HashSet<string>(StringComparer.Ordinal) { Id };

		foreach (string formerId in formerIds)
		{
			if (!IsValidId(formerId))
				throw new ArgumentException($"The former id '{formerId}' of the command '{Id}' must be a valid command id.", nameof(formerIds));

			if (!seen.Add(formerId))
			{
				throw new ArgumentException(
					$"The former id '{formerId}' of the command '{Id}' is the id itself or repeats another.",
					nameof(formerIds)
				);
			}
		}

		return Copy(_state with { FormerIds = Array.AsReadOnly([.. formerIds]) });
	}

	/// <summary>Returns a copy of the descriptor that a search also finds by other names.</summary>
	/// <param name="searchAliases">The names, none empty or whitespace-only.</param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="searchAliases"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A name is <see langword="null"/>, empty or whitespace-only.</exception>
	/// <remarks>
	/// The call replaces the search aliases of the descriptor.
	/// </remarks>
	public CommandDescriptor WithSearchAliases(params string[] searchAliases)
	{
		ArgumentNullException.ThrowIfNull(searchAliases);

		foreach (string alias in searchAliases)
		{
			if (string.IsNullOrWhiteSpace(alias))
				throw new ArgumentException("A search alias must not be empty or whitespace-only.", nameof(searchAliases));
		}

		return Copy(_state with { SearchAliases = Array.AsReadOnly([.. searchAliases.Distinct(StringComparer.OrdinalIgnoreCase)]) });
	}

	/// <summary>
	/// Returns a copy of the descriptor whose displayed title follows the state of the host, such as Pin Tab
	/// and Unpin Tab.
	/// </summary>
	/// <param name="getContextTitle">
	/// Returns the title for the state now, or <see langword="null"/> to show <see cref="Title"/>.
	/// It runs on the dispatcher thread of the runner and stays cheap, like the availability check, and the host calls
	/// <see cref="CommandRunner.RaiseCommandStateChanged"/> when its answer changes.
	/// </param>
	/// <returns>The copy.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="getContextTitle"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A menu and the command palette show the context title. A host that translates its titles reads the English text
	/// from <see cref="GetContextTitle"/> in its title hook and looks that up.
	/// </remarks>
	public CommandDescriptor WithContextTitle(Func<string?> getContextTitle)
	{
		ArgumentNullException.ThrowIfNull(getContextTitle);
		return Copy(_state with { GetContextTitle = getContextTitle });
	}

	/// <summary>Returns a copy of the descriptor that turns a second run away while the first is under way.</summary>
	/// <returns>The copy.</returns>
	/// <remarks>
	/// While a run of the command is under way, <see cref="CommandRunner"/> ends another request
	/// for it as <see cref="CommandRunOutcome.Unavailable"/> and reports the command as unavailable, so a menu item
	/// and a palette entry show it busy. A preset does not take the setting from its target.
	/// </remarks>
	public CommandDescriptor WithSingleRun() => Copy(_state with { IsSingleRun = true });

	/// <summary>Asks the checked state whether the command is on now.</summary>
	/// <returns>
	/// <see langword="true"/> when the command declares a checked state
	/// and it is on; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The method calls the check of the host, so an exception of the check reaches the caller.
	/// </remarks>
	public bool IsChecked() => _isChecked?.Invoke() ?? false;

	/// <summary>Asks the context title what the command is called in the state of the host now.</summary>
	/// <returns>
	/// The title, or <see langword="null"/> when the command declares none or it answers with no text.
	/// </returns>
	/// <remarks>
	/// The method calls the function of the host, so an exception of the function reaches the caller.
	/// </remarks>
	public string? GetContextTitle() => _state.GetContextTitle?.Invoke() is { } title && !string.IsNullOrWhiteSpace(title) ? title : null;

	/// <summary>Asks the support check whether the current context can ever run the command.</summary>
	/// <returns>
	/// <see langword="false"/> when the command declares a support check and it says the context
	/// never can; otherwise, <see langword="true"/>.
	/// </returns>
	/// <remarks>
	/// The method calls the check of the host, so an exception of the check reaches the caller.
	/// </remarks>
	public bool IsSupported() => _state.IsSupported?.Invoke() ?? true;

	/// <summary>Asks the availability check why a run without arguments cannot start now.</summary>
	/// <returns>The reason, or <see langword="null"/> when the command can run or declares no check.</returns>
	/// <remarks>
	/// The method calls the check of the host, so an exception of the check reaches the caller.
	/// </remarks>
	public string? GetUnavailableReason() => _getUnavailableReason?.Invoke();

	// A command whose schema has no members: one with no arguments, and a preset, whose arguments are filled in.
	internal bool TakesNoMembers => _invoker.ArgumentsType == typeof(NoArguments);

	internal bool AnswersWhenUnavailable => _state.AnswersWhenUnavailable;

	internal string DescribeUnsupported() => $"'{Title ?? Id}' is not supported here.";

	internal bool TryBindArguments(JsonElement? json, out object? arguments, out string? error) =>
		_invoker.TryBindArguments(json, out arguments, out error);

	internal Task<object?> InvokeAsync(object? arguments, CommandContext context, CancellationToken cancellationToken) =>
		_invoker.InvokeAsync(arguments, context, cancellationToken);

	internal JsonElement? ToResultElement(object? result) => _invoker.ToResultElement(result);

	private DescriptorSurface GetSurface() => new(MenuPlacement, ToolbarPlacement, AccessKey, IconKey, IsChecked: _isChecked);

	private CommandDescriptor Copy(DescriptorSurface surface) =>
		new(Id, Kind, invoker: _invoker, Title, Category, Description, getUnavailableReason: _getUnavailableReason, surface, state: _state);

	private CommandDescriptor Copy(DescriptorState state) =>
		new(Id, Kind, invoker: _invoker, Title, Category, Description, getUnavailableReason: _getUnavailableReason, surface: GetSurface(), state);

	private void ValidateBindsWithoutArguments()
	{
		if (!BindsWithoutArguments)
			throw new ArgumentException($"The command '{Id}' needs arguments, and a menu or a toolbar sends none, so it cannot be placed on one.");
	}

	private static CommandDescriptor Build(string id, CommandKind kind, CommandInvoker invoker)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);

		if (!IsValidId(id))
		{
			throw new ArgumentException(
				id.Length > MaxIdCharacters
					? $"The command id must not be longer than {MaxIdCharacters} characters."
					: $"The command id '{id}' must not hold whitespace or a control character, so it stays one token wherever it is written.",

				nameof(id)
			);
		}

		if (!Enum.IsDefined(kind))
			throw new ArgumentException("The kind must be a defined value.", nameof(kind));

		return new CommandDescriptor(
			id,
			kind,
			invoker,
			title: null,
			category: null,
			description: null,
			getUnavailableReason: null,
			surface: default,
			state: new DescriptorState(
				FormerIds: [],
				SearchAliases: [],
				GetContextTitle: null,
				IsSingleRun: false,
				IsSupported: null,
				AnswersWhenUnavailable: false
			)
		);
	}
}
