namespace Nickelony.Toolkit.ExecutableIcons;

/// <summary>Names a resource directory entry by a number or by a string.</summary>
internal readonly record struct ResourceKey(int Id, string? Name)
{
	internal static ResourceKey ForId(int id) => new(id, null);
	internal bool IsNamed => Name is not null;
}
