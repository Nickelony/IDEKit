using Nickelony.CodeKit.Editor.Indentation;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Indentation;
using Nickelony.CodeKit.Editor.Avalonia.Text;

namespace Nickelony.CodeKit.Editor.Avalonia.Indentation;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Indentation;
using Nickelony.CodeKit.Editor.Wpf.Text;

namespace Nickelony.CodeKit.Editor.Wpf.Indentation;

#endif // AVALONIA

/// <summary>Applies indentation computed by an <see cref="IIndentationPolicy"/> to editor lines.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>The first line keeps its existing leading whitespace, because it has no previous line.</description>
/// </item>
/// <item>
/// <description>
/// <see cref="IndentLine(TextDocument, DocumentLine)"/> treats the line as created by a line break, so it also honors
/// <see cref="EnterAction.AppendText"/> and moves the text of an <see cref="EnterActionKind.IndentOutdent"/> action
/// to a further line.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="IndentLines"/> applies the indentation alone, and both methods leave a line alone when the policy
/// answers <see cref="EnterActionKind.LeaveUnchanged"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// Each request carries a snapshot of the document and the offset of the previous line, so a policy can read the text
/// above it.
/// </description>
/// </item>
/// <item>
/// <description>
/// Indentation writes through the document directly, because the editor's indentation strategy has no hook
/// for the optional edit target that the other editing helpers accept. A host that owns its documents must observe
/// <see cref="TextDocument.Changed"/> or reapply its own tracking after an Enter or Tab triggers this strategy.
/// </description>
/// </item>
/// <item>
/// <description>
/// Replacements use <see cref="OffsetChangeMappingType.RemoveAndInsert"/>, the mapping that the editor's
/// own strategies use, so the caret ends up behind the applied indentation.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class PolicyIndentationStrategy : IIndentationStrategy
{
	private readonly TextEditorOptions _options;
	private readonly IIndentationPolicy _policy;
	private readonly Func<TextDocument, DocumentLine, bool>? _shouldUseSmartIndent;

	/// <param name="options">The editor options that provide the indentation unit.</param>
	/// <param name="policy">The policy that computes each line's desired indentation.</param>
	/// <param name="shouldUseSmartIndent">
	/// An optional predicate that receives the document and the line before the line being indented,
	/// and decides whether smart indentation applies to that line; returning <see langword="false"/> gives the line
	/// <see cref="EnterAction.None"/>, without asking the policy. If omitted, smart indentation is enabled.
	/// It runs on the thread of the editor, while a line is indented.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="options"/> or <paramref name="policy"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The <see cref="TextEditorOptions"/> instance is captured at construction
	/// and later replacements are not observed, so pass the instance installed on the editor and recreate the strategy
	/// when the editor's options instance is replaced. The captured instance is read live, so mutating a setting
	/// that affects the indentation string (for example <c>IndentationSize</c>) is observed on the next call;
	/// within <see cref="IndentLines"/> the unit is read once for the whole batch.
	/// </remarks>
	public PolicyIndentationStrategy(
		TextEditorOptions options,
		IIndentationPolicy policy,
		Func<TextDocument, DocumentLine, bool>? shouldUseSmartIndent = null
	)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(policy);

		_options = options;
		_policy = policy;
		_shouldUseSmartIndent = shouldUseSmartIndent;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="document"/> or <paramref name="line"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// The line was deleted or belongs to another document; the line is resolved
	/// through <see cref="TextDocumentExtensions.ValidateLine(TextDocument, DocumentLine)"/> first.
	/// </exception>
	public void IndentLine(TextDocument document, DocumentLine line)
	{
		ArgumentNullException.ThrowIfNull(document);
		ArgumentNullException.ThrowIfNull(line);

		IndentLine(document, line: document.ValidateLine(line), indentationUnit: GetIndentationUnit(), isLineBreak: true);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Clamps requested line numbers to the document and groups replacements in a single document update.
	/// A range whose end precedes its start still indents the clamped start line, and a start beyond the document
	/// indents the last line.
	/// </para>
	/// <para>
	/// Lines are indented sequentially, and each line is computed against the document as the earlier
	/// lines of the batch have already changed it. A policy that throws therefore aborts the batch with the exception
	/// escaping to the caller while the lines already processed in this call stay re-indented: the update group closes,
	/// so the partial result is a normal document state rather than a faulted one.
	/// </para>
	/// </remarks>
	public void IndentLines(TextDocument document, int beginLine, int endLine)
	{
		ArgumentNullException.ThrowIfNull(document);

		int startLineNumber = Math.Max(1, Math.Min(beginLine, document.LineCount));
		int lastLineNumber = Math.Max(startLineNumber, Math.Min(endLine, document.LineCount));

		document.BeginUpdate();

		try
		{
			// The unit is read once for the batch instead of once per line; a host that changes the
			// options sees the new unit on the next call.
			string indentationUnit = GetIndentationUnit();

			for (int lineNumber = startLineNumber; lineNumber <= lastLineNumber; lineNumber++)
				IndentLine(document, line: document.GetLineByNumber(lineNumber), indentationUnit, isLineBreak: false);
		}
		finally
		{
			document.EndUpdate();
		}
	}

	private void IndentLine(TextDocument document, DocumentLine line, string indentationUnit, bool isLineBreak)
	{
		DocumentLine? previousLine = line.PreviousLine;

		if (previousLine is null)
			return;

		string lineText = document.GetText(line);
		string previousLineText = document.GetText(previousLine);

		var request = new IndentationRequest(previousLineText, CurrentLineText: lineText, indentationUnit)
		{
			Snapshot = new TextDocumentSnapshot(document),
			PreviousLineOffset = previousLine.Offset,
		};

		// A line that is not indented smartly keeps the indentation of the line above, so the policy is not asked.
		EnterAction action = ShouldUseSmartIndent(document, previousLine) ? _policy.GetEnterAction(in request) : EnterAction.None;

		if (action.Kind == EnterActionKind.LeaveUnchanged)
			return;

		string previousIndentation = LineTextOperations.GetLeadingWhitespace(previousLineText);

		if (!isLineBreak)
		{
			// The text of the line is what an IndentOutdent action moves to the outdented line, so it takes the indentation of the line above.
			EnterActionKind kind = action.Kind == EnterActionKind.IndentOutdent ? EnterActionKind.None : action.Kind;

			ReplaceLeadingWhitespace(
				document,
				line,
				lineText,
				desiredIndentation: IndentationOperations.ApplyEnterIndent(previousIndentation, indentationUnit, kind)
			);

			return;
		}

		string indentation = IndentationOperations.ApplyEnterIndent(previousIndentation, indentationUnit, action.Kind);

		ReplaceLeadingWhitespace(document, line, lineText, desiredIndentation: indentation + action.AppendText);

		if (action.Kind == EnterActionKind.IndentOutdent)
		{
			string lineTerminator = TextUtilities.GetNewLineFromDocument(document, previousLine.LineNumber);

			// BeforeInsertion keeps the caret on the indented line, ahead of the text that moves down.
			document.Insert(
				offset: line.Offset + indentation.Length + (action.AppendText?.Length ?? 0),
				text: lineTerminator + previousIndentation,
				defaultAnchorMovementType: AnchorMovementType.BeforeInsertion
			);
		}
	}

	private bool ShouldUseSmartIndent(TextDocument document, DocumentLine previousLine) =>
		_shouldUseSmartIndent is null || _shouldUseSmartIndent(document, previousLine);

	/// <summary>Returns the indentation unit for the current options.</summary>
	/// <remarks>
	/// The unit comes from <see cref="TextEditorOptions.GetIndentationString(int)"/>, so a host that overrides
	/// the virtual member controls the unit this strategy applies.
	/// </remarks>
	private string GetIndentationUnit() => _options.GetIndentationString(1);

	private static void ReplaceLeadingWhitespace(TextDocument document, DocumentLine line, string lineText, string desiredIndentation)
	{
		int leadingWhitespaceLength = LineTextOperations.GetLeadingWhitespaceLength(lineText);

		if (
			leadingWhitespaceLength == desiredIndentation.Length
			&& string.CompareOrdinal(strA: lineText, indexA: 0, strB: desiredIndentation, indexB: 0, length: leadingWhitespaceLength) == 0
		)
		{
			return;
		}

		document.Replace(
			offset: line.Offset,
			length: leadingWhitespaceLength,
			text: desiredIndentation,
			// RemoveAndInsert is the editor's own mapping for indentation: it keeps the caret behind the
			// applied indentation when an existing whitespace run at the caret is replaced.
			offsetChangeMappingType: OffsetChangeMappingType.RemoveAndInsert
		);
	}
}
