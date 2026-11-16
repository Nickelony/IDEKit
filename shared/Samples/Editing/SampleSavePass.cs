using Nickelony.CodeKit.Editor.Formatting;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Samples;

/// <summary>
/// Chooses what the pass before a save changes: the <c>.editorconfig</c> of the file
/// where it says so, the settings of the sample otherwise.
/// </summary>
internal static class SampleSavePass
{
	/// <param name="path">The file that is saved, whose folders hold the <c>.editorconfig</c> files.</param>
	/// <param name="kind">The language of the file.</param>
	/// <param name="settings">The settings of the sample, which decide what no <c>.editorconfig</c> file sets.</param>
	internal static SavePassOptions CreateOptions(string path, SampleDocumentKind kind, SampleSettings settings)
	{
		EditorConfigSettings configured = EditorConfigReader.Read(path);

		return new SavePassOptions
		{
			// A Markdown line that ends in two spaces breaks, so the sample's own setting leaves Markdown alone; a file that asks for the trim gets it.
			TrimTrailingWhitespace = configured.TrimTrailingWhitespace ?? (settings.TrimTrailingWhitespace && kind != SampleDocumentKind.Markdown),
			InsertFinalNewline = configured.InsertFinalNewline ?? false,

			LineTerminator = configured.EndOfLine switch
			{
				EndOfLineStyle.Lf => LineTerminatorStyle.Lf,
				EndOfLineStyle.CrLf => LineTerminatorStyle.CrLf,
				EndOfLineStyle.Cr => LineTerminatorStyle.Cr,
				_ => null,
			},
		};
	}
}
