#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif

/// <summary>
/// What decides the icon of a row, so the view asks the icon factory of a host again only when one of these changes.
/// </summary>
/// <param name="Key">The key of the item the row belongs to.</param>
/// <param name="Kind">What the row stands for, which tells a placeholder row from its parent.</param>
/// <param name="IsExpanded">Whether the row is expanded, which a folder icon follows.</param>
/// <param name="IconKey">The icon key of the row.</param>
internal readonly record struct TreeListIconIdentity(object? Key, TreeListRowKind Kind, bool IsExpanded, string? IconKey)
{
	/// <summary>Gets the identity of a row.</summary>
	/// <param name="row">The row to describe.</param>
	internal static TreeListIconIdentity Of(TreeListRow row) => new(Key: row.Key, Kind: row.Kind, IsExpanded: row.IsExpanded, IconKey: row.Descriptor.IconKey);
}
