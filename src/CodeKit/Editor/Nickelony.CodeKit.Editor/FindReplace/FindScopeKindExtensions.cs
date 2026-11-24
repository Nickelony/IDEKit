namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>Questions about a <see cref="FindScopeKind"/>.</summary>
public static class FindScopeKindExtensions
{
	/// <summary>Tells whether a scope reaches past the document of the editor, so the host of the bar answers for the rest.</summary>
	/// <param name="kind">The scope.</param>
	/// <returns><see langword="true"/> for <see cref="FindScopeKind.OpenDocuments"/> and <see cref="FindScopeKind.Project"/>.</returns>
	public static bool SpansDocuments(this FindScopeKind kind) => kind is FindScopeKind.OpenDocuments or FindScopeKind.Project;
}
