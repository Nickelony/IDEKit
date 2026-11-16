using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeLenses;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Roslyn;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;
#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Draws the code lenses of one editor above their lines, and runs the command of the one that a click chooses.
/// </summary>
internal sealed class SampleCodeLenses : IDisposable
{
	private readonly TextEditor _editor;
	private readonly CodeLensController _controller;

	/// <param name="editor">The editor whose text view draws the lenses and whose caret a lens command moves.</param>
	/// <param name="provider">
	/// Answers the lens requests, resolves a lens when it implements <see cref="ICodeLensResolver"/>,
	/// and runs a command of the language server when it implements <see cref="ICodeActionCommandRunner"/>.
	/// </param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="runCommand">Runs a command of the window by its id, such as the search for references.</param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleCodeLenses(
		TextEditor editor,
		ICodeLensProvider provider,
		DocumentUri documentUri,
		Action<string> runCommand,
		ILogger? logger = null
	)
	{
		_editor = editor;

		_controller = CodeLensControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			provider,
			tryRunAsync: (command, cancellationToken) => RunAsync(provider, command, runCommand, cancellationToken),
			presentation: new CodeLensPresentationOptions { LensesShown = lenses => Current = lenses },
			logger: logger
		);
	}

	/// <summary>The lenses on show, which a test or an agent reads.</summary>
	internal IReadOnlyList<CodeLens> Current { get; private set; } = [];

	/// <summary>Runs the command of a lens as a click on it does.</summary>
	/// <param name="lens">A lens of <see cref="Current"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the lens carries a command and it ran; otherwise, <see langword="false"/>.
	/// </returns>
	internal Task<bool> RunAsync(CodeLens lens) => _controller.RunAsync(lens);

	public void Dispose() => _controller.Dispose();

	// The window's own commands run through its command pipeline, the command that Roslyn leaves to the client asks for the references of a declaration,
	// and the commands of a language server run on that server. Any other command of a server that the server does not execute runs nothing.
	private async Task<bool> RunAsync(
		ICodeLensProvider provider,
		CodeActionCommand command,
		Action<string> runCommand,
		CancellationToken cancellationToken
	)
	{
		if (
			command.Name == FunctionReferenceLensProvider.FindReferencesCommand
			&& command.Arguments is [{ } offset]
			&& ToOffset(offset) is { } declaration
		)
		{
			FindReferencesAt(Math.Clamp(declaration, 0, _editor.Document.TextLength), runCommand);
			return true;
		}

		if (RoslynClientCommandReader.TryReadPeekReferences(command, out _, out TextPosition position))
		{
			FindReferencesAt(OffsetOf(position), runCommand);
			return true;
		}

		return provider is ICodeActionCommandRunner runner && await runner.TryRunAsync(command, cancellationToken).ConfigureAwait(true);
	}

	// The references list shows what the references command finds at the caret, so the caret goes to the declaration first.
	private void FindReferencesAt(int declaration, Action<string> runCommand)
	{
		_editor.CaretOffset = declaration;
		runCommand(SampleCommandIds.FindReferences);
	}

	private int OffsetOf(TextPosition position)
	{
		DocumentLine line = _editor.Document.GetLineByNumber(Math.Clamp(position.Line + 1, 1, _editor.Document.LineCount));
		return line.Offset + Math.Clamp(position.Character, 0, line.Length);
	}

	private static int? ToOffset(object argument)
	{
		return argument switch
		{
			int offset => offset,
			JsonElement { ValueKind: JsonValueKind.Number } element => element.GetInt32(),
			_ => null,
		};
	}
}
