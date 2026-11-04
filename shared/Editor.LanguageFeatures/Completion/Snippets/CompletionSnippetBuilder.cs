using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
#if AVALONIAEDIT
using AvaloniaEdit.Document;
using AvaloniaEdit.Snippets;
#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Snippets;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif

/// <summary>Builds the editor's <see cref="Snippet"/> for an expanded completion snippet, so the commit can step through its tabstops.</summary>
/// <remarks>
/// <see cref="CompletionSnippetPlanner"/> makes every decision about the tabstops, and this type creates the engine's element for each element
/// of the plan.
/// </remarks>
internal static class CompletionSnippetBuilder
{
	/// <summary>Builds the snippet of an expansion.</summary>
	/// <param name="expansion">The expansion of the snippet text that the commit inserts.</param>
	/// <returns>The snippet, or <see langword="null"/> when <see cref="CompletionSnippetPlanner.Plan"/> makes no plan for the expansion.</returns>
	internal static Snippet? Build(SnippetExpansion expansion)
	{
		CompletionSnippetPlan? plan = CompletionSnippetPlanner.Plan(expansion);

		if (plan is null)
			return null;

		// A mirror may come before its replaceable element, so every replaceable element exists before the first mirror is emitted.
		Dictionary<int, SnippetReplaceableTextElement> replaceables = plan
			.Elements.OfType<CompletionSnippetReplaceablePlan>()
			.ToDictionary(
				static replaceable => replaceable.TabstopIndex,
				static replaceable => new SnippetReplaceableTextElement { Text = replaceable.Text }
			);

		var snippet = new Snippet();

		foreach (CompletionSnippetElementPlan elementPlan in plan.Elements)
		{
			SnippetElement element = elementPlan switch
			{
				CompletionSnippetTextPlan text => new SnippetTextElement { Text = text.Text },
				CompletionSnippetReplaceablePlan replaceable => replaceables[replaceable.TabstopIndex],
				CompletionSnippetMirrorPlan mirror => new SnippetBoundElement { TargetElement = replaceables[mirror.TabstopIndex] },
				CompletionSnippetCaretPlan caret => new CaretElement(caret.MovesAfterInsertion),
				_ => throw new InvalidOperationException($"The snippet plan holds an element of the unknown kind {elementPlan.GetType().Name}."),
			};

			snippet.Elements.Add(element);
		}

		return snippet;
	}

	/// <summary>Marks where the caret lands when the snippet ends with Enter.</summary>
	/// <remarks>
	/// The editor's own caret element keeps its anchor before text inserted at it, so text typed into a tabstop that ends where the caret stands
	/// would push the tabstop's end past the anchor. This element moves its anchor after inserted text when it stands where a tabstop ends.
	/// </remarks>
	internal sealed class CaretElement : SnippetElement
	{
		/// <param name="movesAfterInsertion">Whether text inserted at the caret position goes before the caret.</param>
		internal CaretElement(bool movesAfterInsertion) => MovesAfterInsertion = movesAfterInsertion;

		/// <summary>Whether text inserted at the caret position goes before the caret.</summary>
		internal bool MovesAfterInsertion { get; }

		/// <inheritdoc/>
		public override void Insert(InsertionContext context)
		{
			TextAnchor anchor = context.Document.CreateAnchor(context.InsertionPosition);

			// The rest of the snippet is inserted at this offset after the anchor exists, and an anchor that moves after inserted text would be
			// pushed past it, so the anchor takes its movement once the insertion is complete.
			anchor.MovementType = AnchorMovementType.BeforeInsertion;
			anchor.SurviveDeletion = true;

			if (MovesAfterInsertion)
				context.InsertionCompleted += (_, _) => anchor.MovementType = AnchorMovementType.AfterInsertion;

			context.Deactivated += (_, e) =>
			{
				if (e.Reason == DeactivateReason.ReturnPressed)
					context.TextArea.Caret.Offset = anchor.Offset;
			};
		}
	}
}
