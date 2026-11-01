using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Toolkit.QuickPick.CommandsOnly.Tests;

/// <summary>The command mode of the command palette recipe in the quick pick guide, over a <see cref="KeyBindingCatalog"/>.</summary>
/// <param name="catalog">The commands the mode lists.</param>
/// <param name="service">The key bindings, which supply the shortcut text of each command.</param>
/// <param name="labels">The title and the category of each command by command id, which the host keeps in a table of its own.</param>
/// <param name="canRunNow">The host's predicate for the commands that apply now.</param>
/// <param name="run">The host's way to run a command.</param>
internal sealed class FakeCommandQuickPickProvider(
	KeyBindingCatalog catalog,
	IKeyBindingService service,
	IReadOnlyDictionary<string, (string? Title, string? Category)> labels,
	Func<string, bool> canRunNow,
	Action<string> run
) : IQuickPickProvider
{
	public string Prefix => ">";

	public string Name => "Commands";

	public string Placeholder => "Type a command";

	public QuickPickFilterMode FilterMode => QuickPickFilterMode.Words;

	public string EmptyText => "No matching commands";

	public QuickPickGroup? RecentGroup => new("recent", "recently used");

	public Task<IReadOnlyList<QuickPickItem>> GetItemsAsync(QuickPickRequest request, CancellationToken cancellationToken = default)
	{
		var otherCommands = new QuickPickGroup("other", "other commands");

		IEnumerable<QuickPickItem> items = catalog.Descriptors.Select(descriptor =>
		{
			labels.TryGetValue(descriptor.CommandId, out (string? Title, string? Category) label);

			return new QuickPickItem(descriptor.CommandId, label.Title ?? descriptor.CommandId)
			{
				Description = label.Category,
				TrailingText = service.GetDisplayText(descriptor.CommandId),
				IsEnabled = canRunNow(descriptor.CommandId),
				Group = otherCommands,
				Tag = descriptor.CommandId,
			};
		});

		return Task.FromResult<IReadOnlyList<QuickPickItem>>([.. items.OrderBy(item => item.Label, StringComparer.OrdinalIgnoreCase)]);
	}

	public Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default)
	{
		if (request.Item.Tag is string commandId)
			run(commandId);

		return Task.CompletedTask;
	}
}
