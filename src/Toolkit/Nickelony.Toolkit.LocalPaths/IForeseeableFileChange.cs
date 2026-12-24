namespace Nickelony.Toolkit.LocalPaths;

/// <summary>A change of files that tells what it will leave before it ran.</summary>
/// <remarks>
/// The changes of one step are all checked before the first one runs, so a change that needs a file asks a
/// <see cref="FileForecast"/> of the changes before it. An undo entry of a host that moves, makes, deletes or writes files
/// implements it when it can stand in one group with file operations or edits of documents. Without it, the checks of
/// those know nothing of the entry. Members added after 1.0 arrive as default interface members.
/// </remarks>
public interface IForeseeableFileChange
{
	/// <summary>Tells what the change will leave, and changes nothing.</summary>
	/// <param name="files">What the changes before this one leave.</param>
	/// <param name="isRedo">Whether a redo runs the change; otherwise, an undo takes it back.</param>
	/// <returns>The forecast after the change.</returns>
	FileForecast Foresee(FileForecast files, bool isRedo);
}
