using Nickelony.CodeKit.Editor.Formatting;

#if AVALONIA
namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif

/// <summary>
/// Provides the input-event builders and the formatter double shared by the editor editing test classes.
/// </summary>
internal static partial class EditingTestHelpers
{
	/// <summary>
	/// Supplies a formatter that returns its input unchanged, for tests that only need a reachable formatter.
	/// </summary>
	public sealed class IdentityFormatter : IDocumentFormatter
	{
		/// <inheritdoc/>
		public string FormatDocument(string content) => content;
	}
}
