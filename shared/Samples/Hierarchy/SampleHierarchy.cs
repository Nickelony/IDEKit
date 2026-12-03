using Nickelony.CodeKit.LanguageFeatures.Controllers.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
#else
using ICSharpCode.AvalonEdit;
#endif

namespace Nickelony.Samples;

/// <summary>Opens the call hierarchy or the type hierarchy of the symbol at the caret of one editor.</summary>
internal sealed class SampleHierarchy
{
	private readonly TextEditor _editor;
	private readonly ICallHierarchyProvider? _calls;
	private readonly ITypeHierarchyProvider? _types;
	private readonly DocumentUri _documentUri;

	/// <param name="editor">The editor whose caret names the symbol.</param>
	/// <param name="calls">Answers the call hierarchy, or <see langword="null"/> when the document has none.</param>
	/// <param name="types">Answers the type hierarchy, or <see langword="null"/> when the document has none.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	internal SampleHierarchy(TextEditor editor, ICallHierarchyProvider? calls, ITypeHierarchyProvider? types, DocumentUri documentUri)
	{
		_editor = editor;
		_calls = calls;
		_types = types;
		_documentUri = documentUri;
	}

	/// <summary>Whether the language of the document answers a call hierarchy.</summary>
	internal bool HasCalls => _calls is not null;

	/// <summary>Whether the language of the document answers a type hierarchy.</summary>
	internal bool HasTypes => _types is not null;

	/// <summary>Prepares the call hierarchy at the caret.</summary>
	/// <param name="direction">Whether to list the callers or the callees below each item.</param>
	/// <returns>The tree, which has no root when the caret names no function.</returns>
	/// <exception cref="InvalidOperationException">The language of the document answers no call hierarchy.</exception>
	internal Task<HierarchyTree> OpenCallsAsync(HierarchyDirection direction)
	{
		ICallHierarchyProvider provider = _calls ?? throw new InvalidOperationException("The document has no call hierarchy.");
		return HierarchyTree.OpenCallsAsync(provider, CreateRequest(), direction);
	}

	/// <summary>Prepares the type hierarchy at the caret.</summary>
	/// <param name="direction">Whether to list the supertypes or the subtypes below each item.</param>
	/// <returns>The tree, which has no root when the caret names no type.</returns>
	/// <exception cref="InvalidOperationException">The language of the document answers no type hierarchy.</exception>
	internal Task<HierarchyTree> OpenTypesAsync(HierarchyDirection direction)
	{
		ITypeHierarchyProvider provider = _types ?? throw new InvalidOperationException("The document has no type hierarchy.");
		return HierarchyTree.OpenTypesAsync(provider, CreateRequest(), direction);
	}

	private HierarchyRequest CreateRequest() => new(_documentUri, _editor.Text, _editor.CaretOffset);
}
