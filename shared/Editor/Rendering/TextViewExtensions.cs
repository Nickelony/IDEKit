#if AVALONIA
using AvaloniaEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Avalonia.Rendering;

#else
using ICSharpCode.AvalonEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Wpf.Rendering;

#endif // AVALONIA

/// <summary>Provides helpers that order the line transformers of a text view, which run in the order of the list.</summary>
internal static class TextViewExtensions
{
	/// <summary>
	/// Moves a transformer behind the others of a text view, so its changes to the text runs win over theirs.
	/// </summary>
	/// <param name="textView">The text view whose transformers are ordered.</param>
	/// <param name="transformer">
	/// The transformer to move; a transformer that is not in the list, or is last already, stays as it is.
	/// </param>
	/// <returns><see langword="true"/> when the transformer moved; otherwise, <see langword="false"/>.</returns>
	internal static bool MoveLineTransformerToEnd(this TextView textView, IVisualLineTransformer transformer)
	{
		IList<IVisualLineTransformer> transformers = textView.LineTransformers;
		int index = transformers.IndexOf(transformer);

		if (index < 0 || index == transformers.Count - 1)
			return false;

		transformers.RemoveAt(index);
		transformers.Add(transformer);

		return true;
	}
}
