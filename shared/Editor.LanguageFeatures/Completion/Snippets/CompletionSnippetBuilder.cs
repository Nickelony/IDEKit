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
/// <para>
/// <see cref="SnippetPlanner"/> makes every decision about the tabstops, and this type creates the engine's element for each element of the plan.
/// </para>
/// <para>
/// The snippet inserts the text of the expansion as it stands, because the indentation and the line terminators
/// were planned before. The engine's own text element re-indents each line break and converts each tab, so the plain text between the tabstops
/// is inserted by an element of this type, and the engine's tabstop elements keep only the text that they insert unchanged.
/// </para>
/// </remarks>
internal static class CompletionSnippetBuilder
{
	/// <summary>Builds the snippet of an expansion.</summary>
	/// <param name="expansion">The expansion of the snippet text that the commit inserts.</param>
	/// <param name="indentationString">The indentation string of the text area, which the engine's tabstop element turns each tab into.</param>
	/// <returns>
	/// The snippet, or <see langword="null"/> when <see cref="SnippetPlanner.Plan"/> makes no plan for the expansion or when the default text
	/// of a tabstop holds a line break, or a tab that the engine's tabstop element would turn into another indentation string.
	/// </returns>
	internal static Snippet? Build(SnippetExpansion expansion, string indentationString)
	{
		SnippetPlan? plan = SnippetPlanner.Plan(expansion);

		if (plan is null)
			return null;

		if (plan.Elements.OfType<SnippetReplaceablePlan>().Any(replaceable => HasRewrittenCharacter(replaceable.Text, indentationString)))
			return null;

		// A mirror may come before its replaceable element, so every replaceable element exists before the first mirror is emitted.
		var replaceables = plan
			.Elements.OfType<SnippetReplaceablePlan>()
			.ToDictionary(
				static replaceable => replaceable.TabstopIndex,
				static replaceable => new SnippetReplaceableTextElement { Text = replaceable.Text }
			);

		var snippet = new Snippet();

		foreach (SnippetElementPlan elementPlan in plan.Elements)
		{
			SnippetElement element = elementPlan switch
			{
				SnippetTextPlan text => new VerbatimTextElement(text.Text),
				SnippetReplaceablePlan replaceable => replaceables[replaceable.TabstopIndex],
				SnippetMirrorPlan mirror => new SnippetBoundElement { TargetElement = replaceables[mirror.TabstopIndex] },
				SnippetCaretPlan caret => new CaretElement(caret.MovesAfterInsertion),
				_ => throw new InvalidOperationException($"The snippet plan holds an element of the unknown kind {elementPlan.GetType().Name}."),
			};

			snippet.Elements.Add(element);
		}

		return snippet;
	}

	// The engine's tabstop element breaks each line with the indentation of the snippet's line and turns each tab into the indentation string,
	// which leaves a tab as it is when the indentation string is a tab.
	private static bool HasRewrittenCharacter(string text, string indentationString)
	{
		ReadOnlySpan<char> characters = text.AsSpan();

		if (characters.IndexOfAny('\r', '\n') >= 0)
			return true;

		return !string.Equals(indentationString, "\t", StringComparison.Ordinal) && characters.Contains('\t');
	}

	/// <summary>Inserts text exactly as it stands.</summary>
	/// <remarks>
	/// The engine's text element splits its text at each line break and adds the indentation of the snippet's line after it, which would indent
	/// a second time the continuation lines that the commit already indented.
	/// </remarks>
	internal sealed class VerbatimTextElement : SnippetElement
	{
		/// <param name="text">The text to insert; never empty.</param>
		internal VerbatimTextElement(string text) => Text = text;

		/// <summary>The text to insert.</summary>
		internal string Text { get; }

		/// <inheritdoc/>
		public override void Insert(InsertionContext context)
		{
			context.Document.Insert(context.InsertionPosition, Text);
			context.InsertionPosition += Text.Length;
		}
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
