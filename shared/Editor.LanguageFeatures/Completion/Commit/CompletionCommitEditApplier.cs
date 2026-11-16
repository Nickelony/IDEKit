using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>
/// Applies a completion commit plan to the text area's document: the replacements as one atomic document change,
/// then the caret.
/// </summary>
/// <remarks>
/// <para>
/// The <see cref="CompletionCommitPlanner"/> decides the replacement ranges,
/// the conflict handling of the additional edits, and the caret offset; this type plans the insertion for the line
/// it lands on with <see cref="CompletionInsertionPlanner"/>, runs the request's insertion adjustment on the planned
/// insertion before the commit planner, and applies the plan. A plan with more than one replacement is applied
/// inside one document update, so the whole commit is one undo unit and a single undo restores the document.
/// </para>
/// <para>
/// A final insertion whose placeholders hold a tabstop besides the final one starts a <see cref="SnippetSession"/>
/// after that update: the primary replacement inserts the text of the session, which holds the text of each tabstop
/// in every repeat of it, and <see cref="CompletionSnippetSession"/> then owns the selection and the keys
/// until the session ends. The plan's caret offset is not applied then. An adjustment that changed the text
/// without remapping the placeholders has them carried through the change, so the tabstops follow it.
/// </para>
/// </remarks>
internal static class CompletionCommitEditApplier
{
	/// <summary>Applies the commit to the text area's document.</summary>
	/// <param name="request">The commit to apply.</param>
	/// <exception cref="InvalidOperationException">
	/// The text area has no document to apply the commit to, or the insertion adjustment returned an insertion
	/// without text.
	/// </exception>
	internal static void Apply(CompletionCommitRequest request)
	{
		// The text area's document can be cleared while the completion window is still open; failing with a
		// documented exception keeps the commit path from dereferencing a null document inside the engine.
		TextDocument document =
			request.TextArea.Document ?? throw new InvalidOperationException("The text area has no document to apply the completion commit to.");

		var planRequest = new CompletionCommitPlanRequest(
			Snapshot: new TextDocumentSnapshot(document),
			CompletionSegment: new TextRange(request.CompletionSegment.Offset, request.CompletionSegment.Length),
			InsertText: request.Insertion.Text,
			CaretOffsetInInsertText: request.Insertion.CaretOffset,
			AdditionalTextEdits: request.AdditionalTextEdits,
			PrimaryEdit: request.PrimaryEdit,
			IsOverstrikeMode: request.TextArea.OverstrikeMode,
			CaretOffset: request.TextArea.Caret.Offset
		);

		int replacementOffset = CompletionCommitPlanner.ResolvePrimaryRange(planRequest).Offset;
		CompletionInsertion insertion = PlanInsertion(request, planRequest.Snapshot, replacementOffset);

		planRequest = planRequest with { InsertText = insertion.Text, CaretOffsetInInsertText = insertion.CaretOffset };

		CompletionCommitPlan plan = CompletionCommitPlanner.Plan(planRequest);

		if (TryCreateSession(plan, insertion, out TextEditOperation? primary, out SnippetSession? snippet))
		{
			ApplyWithSnippet(request, document, plan, primary, snippet);
			return;
		}

		if (plan.Operations.Count == 1)
		{
			TextEditOperation operation = plan.Operations[0];
			document.Replace(operation.Range.Offset, operation.Range.Length, operation.NewText);
		}
		else if (plan.Operations.Count > 1)
		{
			using (document.RunUpdate())
			{
				foreach (TextEditOperation operation in plan.Operations)
					document.Replace(operation.Range.Offset, operation.Range.Length, operation.NewText);
			}
		}

		if (plan.CaretOffset is int caretOffset)
			request.TextArea.Caret.Offset = caretOffset;
	}

	private static CompletionInsertion PlanInsertion(CompletionCommitRequest request, ITextSnapshot snapshot, int replacementOffset)
	{
		CompletionInsertion planned = CompletionInsertionPlanner.Plan(
			new CompletionInsertionPlanRequest(
				snapshot,
				replacementOffset,
				Insertion: request.Insertion,
				Mode: request.InsertTextMode,
				IndentationUnit: request.TextArea.Options.IndentationString
			)
		);

		if (request.AdjustInsertion is not { } adjustInsertion)
			return planned;

		CompletionInsertion adjusted = adjustInsertion(snapshot, replacementOffset, planned);

		// A default insertion carries no text, which the planner would report as a null argument of its own;
		// naming the hook keeps the host's error visible.
		string adjustedText =
			adjusted.Text ?? throw new InvalidOperationException("The completion insertion adjustment returned an insertion without text.");

		// The placeholders of the planned insertion describe its own text, so an adjustment that changed the text carries them through the change.
		IReadOnlyList<SnippetPlaceholder>? placeholders =
			adjusted.Placeholders
			?? (
				planned.Placeholders is { } plannedPlaceholders ? SnippetPlaceholderMapper.Map(plannedPlaceholders, planned.Text, adjustedText) : null
			);

		return new CompletionInsertion(adjustedText, adjusted.CaretOffset) { Placeholders = placeholders };
	}

	// The operations apply from the highest offset to the lowest, so those after the primary replacement in the plan lie at or below its start and
	// shift it by their net length. A primary replacement that changes nothing is not in the plan, and then no snippet starts.
	private static bool TryCreateSession(
		CompletionCommitPlan plan,
		CompletionInsertion insertion,
		[NotNullWhen(true)] out TextEditOperation? primary,
		[NotNullWhen(true)] out SnippetSession? snippet
	)
	{
		primary = null;
		snippet = null;

		if (insertion.Placeholders is not { } placeholders)
			return false;

		int shift = 0;

		foreach (TextEditOperation operation in plan.Operations)
		{
			if (operation.EditIndex == 0)
				primary = operation;
			else if (primary is not null)
				shift += operation.NewText.Length - operation.Range.Length;
		}

		if (primary is null)
			return false;

		snippet = SnippetSession.Create(new SnippetExpansion(insertion.Text, placeholders), primary.Range.Offset + shift);

		return snippet is not null;
	}

	// The other operations apply first, so no edit lands at the snippet's start or inside it: an insertion at the start would lie outside the
	// first tabstop, and the session begins only after the update, when its undo step is closed.
	private static void ApplyWithSnippet(
		CompletionCommitRequest request,
		TextDocument document,
		CompletionCommitPlan plan,
		TextEditOperation primary,
		SnippetSession snippet
	)
	{
		// The editor is resolved before the document changes, so a text area that belongs to no editor control fails with the document untouched.
		CodeEditor editor = TextAreaEditorResolver.Resolve(request.TextArea);

		// A snippet that is committed while another runs replaces it, and the replaced one must not read the edits of this commit as the user's.
		CompletionSnippetSession.EndOf(request.TextArea);

		using (document.RunUpdate())
		{
			foreach (TextEditOperation operation in plan.Operations)
			{
				if (operation.EditIndex != 0)
					document.Replace(operation.Range.Offset, operation.Range.Length, operation.NewText);
			}

			document.Replace(snippet.Span.Offset, primary.Range.Length, snippet.Text);
		}

		CompletionSnippetSession.Start(textArea: request.TextArea, editor, model: snippet, selectsFirstTabstop: request.SelectsFirstTabstop);
	}
}
