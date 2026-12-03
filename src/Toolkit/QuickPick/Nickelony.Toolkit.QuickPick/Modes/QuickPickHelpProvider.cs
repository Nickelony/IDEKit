using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.QuickPick;

/// <summary>Lists the modes of a quick pick, which the user reaches by typing the reserved prefix <c>?</c>.</summary>
/// <remarks>
/// Each row names a mode and carries its prefix as the trailing text. The controller handles
/// an accepted row itself, by typing the prefix of the mode into the input, so the provider has nothing to accept.
/// A mode whose <c>Name</c> throws is listed under its prefix, and one whose <c>Placeholder</c> throws is listed
/// without a description, so one failing mode never hides the others.
/// </remarks>
internal sealed class QuickPickHelpProvider : IQuickPickProvider
{
	/// <summary>The prefix that selects the list of modes, which no mode may use while the help mode is on.</summary>
	internal const string ReservedPrefix = "?";

	private readonly IReadOnlyList<(string Prefix, IQuickPickProvider Provider)> _modes;
	private readonly QuickPickControllerOptions _options;
	private readonly Action<Exception> _reportFault;

	/// <param name="modes">
	/// The registered providers with the prefixes they were offered under, whose modes the list shows.
	/// </param>
	/// <param name="options">
	/// The options of the controller, which supply the placeholder and the empty text of the list.
	/// </param>
	/// <param name="reportFault">Reports the exception that the name or the placeholder of a mode threw.</param>
	internal QuickPickHelpProvider(
		IReadOnlyList<(string Prefix, IQuickPickProvider Provider)> modes,
		QuickPickControllerOptions options,
		Action<Exception> reportFault
	)
	{
		_modes = modes;
		_options = options;
		_reportFault = reportFault;
	}

	/// <inheritdoc/>
	public string Prefix => ReservedPrefix;

	/// <inheritdoc/>
	public string Name => _options.HelpModeName;

	/// <inheritdoc/>
	public string Placeholder => _options.HelpModePlaceholder;

	/// <inheritdoc/>
	public string EmptyText => _options.HelpModeEmptyText;

	/// <inheritdoc/>
	public Task<IReadOnlyList<QuickPickItem>> GetItemsAsync(QuickPickRequest request, CancellationToken cancellationToken = default)
	{
		List<QuickPickItem> items = new(_modes.Count);

		foreach ((string prefix, IQuickPickProvider mode) in _modes)
		{
			string name = CallbackContainment.RunOrDefault(() => mode.Name, prefix, _reportFault);
			string? placeholder = CallbackContainment.RunOrDefault<string?>(() => mode.Placeholder, fallbackValue: null, _reportFault);

			items.Add(new QuickPickItem(prefix, name) { Description = placeholder, TrailingText = prefix.Length == 0 ? null : prefix.TrimEnd() });
		}

		return Task.FromResult<IReadOnlyList<QuickPickItem>>(items);
	}

	/// <inheritdoc/>
	public Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
