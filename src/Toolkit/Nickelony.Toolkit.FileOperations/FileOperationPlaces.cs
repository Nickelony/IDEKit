
namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Names the places that the steps of a file operation change, so the history undoes an operation past those of other
/// paths.
/// </summary>
/// <remarks>
/// A path covers what is below it, so a rename of a folder depends on every operation inside the folder. The history
/// compares places as ordinal strings, so paths that differ in case alone name one place only on a file system that
/// ignores it.
/// </remarks>
internal static class FileOperationPlaces
{
	/// <summary>
	/// Creates the places of some steps: where an item was, which a redo reads again, and where it went.
	/// </summary>
	internal static UndoPlaces Of(IEnumerable<FileOperationStep> steps, LocalPathComparisonPolicy pathComparison)
	{
		string[] places =
		[
			.. steps
				.SelectMany(step => step.SourcePath is { } source ? new[] { source, step.TargetPath } : [step.TargetPath])
				.Select(path => ToPlace(path, pathComparison)),
		];

		// A path that is a root covers all others, and no place is one name short of it.
		return places.Contains(string.Empty) ? UndoPlaces.Everything : UndoPlaces.Of(places);
	}

	private static string ToPlace(string path, LocalPathComparisonPolicy pathComparison)
	{
		string place = LocalPath.Normalize(path).Replace(Path.DirectorySeparatorChar, '/').Trim('/');
		return pathComparison.IgnoreCase ? place.ToUpperInvariant() : place;
	}
}
