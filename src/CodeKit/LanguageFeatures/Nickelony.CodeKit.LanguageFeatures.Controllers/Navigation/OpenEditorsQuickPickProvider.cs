using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;

/// <summary>
/// Lists the open tabs of the host in the mode that the prefix <c>edt </c> selects, and activates the tab
/// the user picks.
/// </summary>
/// <remarks>
/// <para>
/// The host supplies the tabs in the order it wants them listed,
/// such as the order of its tab strip or the most recently used first, so the list of an empty query is that order.
/// A query filters the tabs by title and by folder, as the file mode does. A row shows the folder of the document
/// below its workspace root, as <see cref="OpenEditorsQuickPickOptions.RootPaths"/> says. A tab whose document
/// has unsaved changes shows <see cref="OpenEditorsQuickPickOptions.UnsavedText"/> at the right edge
/// and carries <see cref="OpenTabDescriptor.UnsavedIconKey"/>.
/// </para>
/// <para>
/// Both callbacks run on the dispatcher thread, and the controller calls <see cref="AcceptAsync"/> one call at a time,
/// so a host callback is never entered twice at once.
/// </para>
/// </remarks>
public sealed class OpenEditorsQuickPickProvider : IQuickPickProvider
{
	private readonly Func<IReadOnlyList<OpenTabDescriptor>> _listOpenTabs;
	private readonly Action<OpenTabDescriptor> _activate;
	private readonly DocumentIdentityPolicy _identity;
	private readonly OpenEditorsQuickPickOptions _options;

	/// <param name="listOpenTabs">
	/// Lists the open tabs in the order the quick pick shows them. It runs on the dispatcher thread.
	/// </param>
	/// <param name="activate">Makes the tab of a descriptor the active one. It runs on the dispatcher thread.</param>
	/// <param name="identity">
	/// The identity policy of the host, which decides which workspace roots hold a document, by the case rule
	/// of the volume that holds each folder.
	/// </param>
	/// <param name="options">The options, or <see langword="null"/> to use the defaults.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="listOpenTabs"/>, <paramref name="activate"/> or <paramref name="identity"/>
	/// is <see langword="null"/>.
	/// </exception>
	public OpenEditorsQuickPickProvider(
		Func<IReadOnlyList<OpenTabDescriptor>> listOpenTabs,
		Action<OpenTabDescriptor> activate,
		DocumentIdentityPolicy identity,
		OpenEditorsQuickPickOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(listOpenTabs);
		ArgumentNullException.ThrowIfNull(activate);
		ArgumentNullException.ThrowIfNull(identity);

		_listOpenTabs = listOpenTabs;
		_activate = activate;
		_identity = identity;
		_options = options ?? OpenEditorsQuickPickOptions.Default;
	}

	/// <inheritdoc/>
	public string Prefix => "edt ";

	/// <inheritdoc/>
	public string Name => _options.Name;

	/// <inheritdoc/>
	public string Placeholder => _options.Placeholder;

	/// <inheritdoc/>
	public QuickPickFilterMode FilterMode => QuickPickFilterMode.Path;

	/// <inheritdoc/>
	public string EmptyText => _options.EmptyText;

	/// <inheritdoc/>
	public Task<IReadOnlyList<QuickPickItem>> GetItemsAsync(QuickPickRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		IReadOnlyList<OpenTabDescriptor> tabs = _listOpenTabs();
		Dictionary<string, int> occurrences = new(StringComparer.Ordinal);
		List<QuickPickItem> items = new(tabs.Count);

		foreach (OpenTabDescriptor tab in tabs)
		{
			if (tab is null)
				continue;

			// Two tabs of one document would share a key, which the controller uses to keep the active item.
			string key = tab.DocumentUri.ToString();

			occurrences.TryGetValue(key, out int occurrence);
			occurrences[key] = occurrence + 1;

			items.Add(
				new QuickPickItem(occurrence == 0 ? key : $"{key}#{occurrence}", tab.Title)
				{
					Description = tab.DocumentUri.LocalPath is { } filePath ? DescribeFolder(filePath) : null,
					TrailingText = tab.IsUnsaved ? _options.UnsavedText : null,
					IconKey = tab.IsUnsaved ? OpenTabDescriptor.UnsavedIconKey : null,
					Tag = tab,
				}
			);
		}

		return Task.FromResult<IReadOnlyList<QuickPickItem>>(items);
	}

	/// <inheritdoc/>
	public Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request.Item.Tag is OpenTabDescriptor tab)
			_activate(tab);

		return Task.CompletedTask;
	}

	private string? DescribeFolder(string filePath)
	{
		string folder = Path.GetDirectoryName(filePath) ?? string.Empty;

		if (folder.Length == 0)
			return null;

		return LocalPath.TryNormalize(folder, out string normalized)
			? LocalPath.DescribeFolder(_options.RootPaths, normalized, _identity.Comparer)
			: folder;
	}
}
