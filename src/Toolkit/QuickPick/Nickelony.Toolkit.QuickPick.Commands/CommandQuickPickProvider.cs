using System.Globalization;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands;

/// <summary>
/// Lists the commands of the catalog of a runner as the command mode of a quick pick,
/// and runs the one the user accepts.
/// </summary>
/// <remarks>
/// <para>
/// The provider lists a command only when the user can run it from the palette: a request without arguments
/// must bind (<see cref="CommandDescriptor.BindsWithoutArguments"/>), so a command that needs
/// arguments stays out until a preset supplies them. Commands of kind <see cref="CommandKind.Query"/>
/// stay out unless <see cref="CommandQuickPickOptions.IncludeQueries"/> is set. A command of kind
/// <see cref="CommandKind.Interactive"/> is listed, because the user is present. A command whose availability
/// check names a reason is listed dimmed, with the reason as the detail line, and cannot be accepted. A command
/// that its context does not support at all (<see cref="CommandRunner.IsSupported"/>) stays out, as a menu hides it.
/// </para>
/// <para>
/// The items are read again on every listing.
/// Accepting an item starts the command through <see cref="CommandRunner.Start"/> after the palette closes,
/// and a command that fails or is unavailable reports it through <see cref="CommandRunner.CommandRunCompleted"/>. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickPaletteGuide.md#the-command-palette">quick pick palette guide</see>
/// states the item order and fields.
/// </para>
/// </remarks>
public sealed class CommandQuickPickProvider : IQuickPickProvider
{
	private readonly CommandRunner _runner;
	private readonly CommandQuickPickHooks _hooks;
	private readonly CommandQuickPickOptions _options;
	private readonly Action<Exception> _reportFault;
	private readonly QuickPickGroup _otherGroup;

	/// <param name="runner">
	/// Runs the command the user accepts. The provider lists the <see cref="CommandRunner.Catalog"/>
	/// of the runner and reads its <see cref="ICommandCatalog.Descriptors"/> on every listing, so it lists exactly
	/// what the runner runs.
	/// </param>
	/// <param name="hooks">
	/// The translations and the shortcut text of the host, or <see langword="null"/> to show the text
	/// of the descriptors.
	/// </param>
	/// <param name="options">
	/// The choices of the provider, or <see langword="null"/> for <see cref="CommandQuickPickOptions.Default"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives each exception that a hook of <paramref name="hooks"/> or the context title of a descriptor threw; the
	/// command then shows the text of its descriptor. It must not throw, and it runs on the thread of the listing,
	/// the dispatcher thread of the controller. A <see langword="null"/> value drops the failures.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
	public CommandQuickPickProvider(
		CommandRunner runner,
		CommandQuickPickHooks? hooks = null,
		CommandQuickPickOptions? options = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(runner);

		_runner = runner;
		_hooks = hooks ?? new CommandQuickPickHooks();
		_options = options ?? CommandQuickPickOptions.Default;
		_reportFault = reportFault ?? Ignore;
		_otherGroup = new QuickPickGroup("other", _options.OtherGroupLabel);

		RecentGroup = new QuickPickGroup("recent", _options.RecentGroupLabel);
	}

	/// <summary>The text that picks the command mode; <c>&gt;</c>, as in the command palette of VS Code.</summary>
	public string Prefix => ">";

	/// <inheritdoc/>
	public string Name => _options.Name;

	/// <inheritdoc/>
	public string Placeholder => _options.Placeholder;

	/// <inheritdoc/>
	public QuickPickFilterMode FilterMode => QuickPickFilterMode.Words;

	/// <inheritdoc/>
	public string EmptyText => _options.EmptyText;

	/// <inheritdoc/>
	public QuickPickGroup? RecentGroup { get; }

	/// <inheritdoc/>
	public Task<IReadOnlyList<QuickPickItem>> GetItemsAsync(QuickPickRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The hooks and the checks run here and not after an await, so they run on the thread the controller starts a query on.
		IReadOnlyList<CommandDescriptor> descriptors = _runner.Catalog.Descriptors;
		List<QuickPickItem> items = new(descriptors.Count);

		foreach (CommandDescriptor descriptor in descriptors)
		{
			if (!descriptor.BindsWithoutArguments || (descriptor.Kind == CommandKind.Query && !_options.IncludeQueries))
				continue;

			// One reading for the support and the reason, so a check of the host runs once for each listing. A check that throws leaves the
			// command supported and enabled, so accepting it runs it and the run reports the fault through CommandRunCompleted.
			CommandAvailabilityState state = _runner.GetAvailabilityState(descriptor.Id);

			if (state.IsSupported)
				items.Add(CreateItem(descriptor, state.UnavailableReason));
		}

		var byLabel = StringComparer.Create(CultureInfo.CurrentUICulture, ignoreCase: true);

		items.Sort(
			(left, right) =>
			{
				int labels = byLabel.Compare(left.Label, right.Label);
				return labels != 0 ? labels : StringComparer.Ordinal.Compare(left.Key, right.Key);
			}
		);

		return Task.FromResult<IReadOnlyList<QuickPickItem>>(items);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The task completes once the command has started and not once it has ended, because a command
	/// of kind <see cref="CommandKind.Interactive"/> can wait for the user, and the controller accepts
	/// nothing until the task completes.
	/// </remarks>
	public Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		_runner.Start(new CommandRunRequest(request.Item.Key));

		return Task.CompletedTask;
	}

	private static string? FirstText(string? preferred, string? fallback) => string.IsNullOrWhiteSpace(preferred) ? fallback : preferred;

	private static void Ignore(Exception exception) { }

	// A function of the host that throws leaves the command with the text of its descriptor, so one bad command does not blank the palette.
	private string? RunHook(Func<string?> hook) => CallbackContainment.RunOrDefault(hook, fallbackValue: null, _reportFault);

	private string? RunHook(Func<CommandDescriptor, string?>? hook, CommandDescriptor descriptor) =>
		hook is null ? null : RunHook(() => hook(descriptor));

	private QuickPickItem CreateItem(CommandDescriptor descriptor, string? unavailable)
	{
		string title = FirstText(
			RunHook(_hooks.GetTitle, descriptor),
			FirstText(RunHook(descriptor.GetContextTitle), FirstText(descriptor.Title, descriptor.Id))
		)!;

		string? shortcut = RunHook(_hooks.GetShortcutText, descriptor);

		return new QuickPickItem(descriptor.Id, title)
		{
			Description = FirstText(RunHook(_hooks.GetCategory, descriptor), descriptor.Category),
			Detail = unavailable,
			IconKey = descriptor.Category,
			TrailingText = string.IsNullOrEmpty(shortcut) ? null : shortcut,
			IsEnabled = unavailable is null,
			Group = _otherGroup,
			FormerKeys = descriptor.FormerIds,
			SearchAliases = descriptor.SearchAliases,
			Tag = descriptor,
		};
	}
}
