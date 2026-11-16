namespace Nickelony.Toolkit.QuickPick;

/// <summary>The input of one accept: the item the user chose and the text they typed.</summary>
public sealed record QuickPickAcceptRequest
{
	/// <param name="item">The accepted item.</param>
	/// <param name="query">The text typed after the prefix of the provider.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="item"/> or <paramref name="query"/> is <see langword="null"/>.
	/// </exception>
	public QuickPickAcceptRequest(QuickPickItem item, string query)
	{
		ArgumentNullException.ThrowIfNull(item);
		ArgumentNullException.ThrowIfNull(query);

		Item = item;
		Query = query;
	}

	/// <summary>The item the user accepted, which is enabled.</summary>
	public QuickPickItem Item { get; }

	/// <summary>The whole text typed after the prefix of the provider, as it stood when the user accepted.</summary>
	/// <remarks>
	/// A provider that returned only a part of it from <see cref="IQuickPickProvider.GetFilterText"/> reads
	/// the rest here, such as the <c>:12</c> after a file name.
	/// </remarks>
	public string Query { get; }

	/// <summary>Whether the user asked to open the item beside the current view.</summary>
	/// <remarks>
	/// The window of a presenter asks with Ctrl+Enter or a Ctrl-click, and the Avalonia one reads Cmd
	/// in place of Ctrl on macOS. A provider that has no second view ignores it. The value is <see langword="false"/>
	/// for an accept that makes no such request.
	/// </remarks>
	public bool OpensToSide { get; init; }
}
