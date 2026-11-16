using System.ComponentModel;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>One symbol of the workspace as the command that searches the symbols reports it.</summary>
/// <param name="Name">The name of the symbol.</param>
/// <param name="Kind">What the symbol declares, as the identifier of its <see cref="DocumentSymbolKind"/>.</param>
/// <param name="ContainerName">
/// The name of the symbol that contains this one, or <see langword="null"/> for none.
/// </param>
/// <param name="Path">
/// The local path of the document that declares the symbol, or its URI when it is not a file.
/// </param>
/// <param name="Range">
/// The zero-based range of the symbol, or <see langword="null"/> when the language server did not resolve one.
/// </param>
/// <param name="IsDeprecated">Whether the language server marks the symbol deprecated.</param>
internal sealed record WorkspaceSymbolReading(
	string Name,
	[Description(SymbolReading.KindDescription)] DocumentSymbolKind Kind,
	string? ContainerName,
	string Path,
	TextPositionRange? Range,
	bool IsDeprecated
);
