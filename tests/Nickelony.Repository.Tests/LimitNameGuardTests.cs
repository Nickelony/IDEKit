using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A member that holds a maximum is named <c>Max{Quantity}{Unit}</c>, as .NET writes <c>MaxDepth</c>,
/// so every limit sits under one prefix. No numeric or <c>TimeSpan</c> field, property or record parameter spells
/// out <c>Maximum</c> or <c>UpperBound</c> as a word, or ends in <c>Limit</c>, and one that holds <c>Max</c> as a word
/// starts with it, after the <c>Default</c> of a default limit and the prefix of a private field.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class LimitNameGuardTests
{
	private const string Guard = nameof(LimitNameGuardTests);

	// A name with the whole word `Maximum` or `UpperBound`, at the start of the name or at a camel hump, or with `Limit` as its last word.
	// A word followed by a lower-case letter is part of a longer word and does not count.
	private static readonly Regex s_retiredWord = new(
		"(?:Maximum|UpperBound|(?<![A-Za-z])(?:maximum|upperBound))(?![a-z])|Limit$",
		RegexOptions.CultureInvariant,
		TimeSpan.FromSeconds(5)
	);

	// A name with the whole word `Max`, at the start of the name or at a camel hump: `Max` followed by a lower-case letter is part of a longer word.
	private static readonly Regex s_maxWord = new("(?:Max|(?<![A-Za-z])max)(?![a-z])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));

	// A name that starts with the word `Max`, once the prefix of a private or static field and the `Default` of a default limit are set aside.
	private static readonly Regex s_startsWithMax = new(
		"^(?:_|[st]_)?(?:Default|default)?(?:Max|max)(?![a-z])",
		RegexOptions.CultureInvariant,
		TimeSpan.FromSeconds(5)
	);

	private static readonly HashSet<SyntaxKind> s_numericKeywords =
	[
		SyntaxKind.ByteKeyword,
		SyntaxKind.SByteKeyword,
		SyntaxKind.ShortKeyword,
		SyntaxKind.UShortKeyword,
		SyntaxKind.IntKeyword,
		SyntaxKind.UIntKeyword,
		SyntaxKind.LongKeyword,
		SyntaxKind.ULongKeyword,
		SyntaxKind.FloatKeyword,
		SyntaxKind.DoubleKeyword,
		SyntaxKind.DecimalKeyword,
	];

	// A member whose name has a retired word, keyed "{path}: {type}.{member}", where a prefix entry covers every member of a type.
	private static readonly AllowList s_names = new(
		"member names with a retired limit word",

		(
			"src/Toolkit/Subprocess/Nickelony.Toolkit.Subprocess.Windows/KillOnCloseJobObject.cs: KillOnCloseJobObject.JobObjectBasicLimitInformation.*",
			"The fields mirror the members of the native JOBOBJECT_BASIC_LIMIT_INFORMATION structure and keep their names, as M6 allows for a name that mirrors a native member."
		),

		(
			"src/Toolkit/ColorPicker/Nickelony.Toolkit.ColorPicker.Wpf/ColorSliderAutomationPeer.cs: ColorSliderAutomationPeer.Maximum",
			"The member implements IRangeValueProvider.Maximum of UI Automation, whose name the interface fixes, as M6 allows for a name that mirrors a platform member."
		),

		(
			"src/Toolkit/ColorPicker/Nickelony.Toolkit.ColorPicker.Avalonia/ColorSliderAutomationPeer.cs: ColorSliderAutomationPeer.Maximum",
			"The member implements IRangeValueProvider.Maximum of UI Automation, whose name the interface fixes, as M6 allows for a name that mirrors a platform member."
		),

		(
			"src/Toolkit/Nickelony.Toolkit.NumericUpDown.Wpf/NumericUpDownAutomationPeer.cs: NumericUpDownAutomationPeer.Maximum",
			"The member implements IRangeValueProvider.Maximum of UI Automation, whose name the interface fixes, as M6 allows for a name that mirrors a platform member."
		),

		(
			"src/Toolkit/Nickelony.Toolkit.NumericUpDown.Wpf/NumericUpDown.cs: NumericUpDown.Maximum",
			"The property is the Maximum of RangeBase, Slider and the numeric up-down of every UI toolkit, as M6 allows for a name that mirrors a framework member."
		)
	);

	[TestMethod]
	public void AMaximumIsNamedMaxAndItsQuantity()
	{
		HashSet<string> offenders = new(StringComparer.Ordinal);
		int read = 0;

		foreach (ProductFile file in ProductSyntax.Files())
		{
			foreach (SyntaxToken identifier in NumericMembers(file.Root))
			{
				read++;

				if (!IsMisnamedLimit(identifier.ValueText) || OwnerOf(identifier) is not { } owner)
					continue;

				offenders.Add($"{file.Path}: {ProductSyntax.NameOf(owner)}.{identifier.ValueText}");
			}
		}

		Assert.IsGreaterThan(0, read, "The guard read no numeric member, so it checks nothing.");

		List<string> violations = [];

		foreach (string offender in offenders.Order(StringComparer.Ordinal).Where(offender => !s_names.Allows(offender)))
		{
			violations.Add(
				s_names.Rejection(
					$"{offender} holds a limit under a retired word, or holds Max after another word. Name it Max{{Quantity}}{{Unit}}, such as MaxFrameBytes.",
					Guard
				)
			);
		}

		violations.AddRange(s_names.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Limit names:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	private static bool IsMisnamedLimit(string name) => s_retiredWord.IsMatch(name) || (s_maxWord.IsMatch(name) && !s_startsWithMax.IsMatch(name));

	private static TypeDeclarationSyntax? OwnerOf(SyntaxToken identifier) =>
		identifier.Parent?.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();

	/// <summary>
	/// The identifiers of the fields, properties and positional record parameters of a numeric or <c>TimeSpan</c> type
	/// that a file declares.
	/// </summary>
	private static IEnumerable<SyntaxToken> NumericMembers(SyntaxNode root)
	{
		foreach (SyntaxNode node in root.DescendantNodes())
		{
			switch (node)
			{
				case VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Parent: FieldDeclarationSyntax } declaration } variable
					when IsNumeric(declaration.Type):
					yield return variable.Identifier;
					break;

				case PropertyDeclarationSyntax property when IsNumeric(property.Type):
					yield return property.Identifier;
					break;

				case ParameterSyntax { Parent.Parent: RecordDeclarationSyntax, Type: { } type } positional when IsNumeric(type):
					yield return positional.Identifier;
					break;
			}
		}
	}

	private static bool IsNumeric(TypeSyntax type)
	{
		TypeSyntax underlying = type is NullableTypeSyntax nullable ? nullable.ElementType : type;

		return underlying switch
		{
			PredefinedTypeSyntax predefined => s_numericKeywords.Contains(predefined.Keyword.Kind()),
			IdentifierNameSyntax { Identifier.ValueText: "TimeSpan" } => true,
			_ => false,
		};
	}
}
