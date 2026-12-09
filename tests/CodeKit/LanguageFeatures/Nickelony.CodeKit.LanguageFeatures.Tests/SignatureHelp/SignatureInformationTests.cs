using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class SignatureInformationTests
{
	[TestMethod]
	public void Signature_NotSpecifiedSelection_ReportsNull()
	{
		// The not-specified construction default means "this signature does not override the
		// selection"; the public property reports an actual index or null rather than a state.
		var signature = new SignatureInformation("f(a)", parameters: [new ParameterInformation("a")]);
		Assert.IsNull(signature.ActiveParameterIndex);
	}

	[TestMethod]
	public void Signature_SpecifiedIndexWithoutParameters_ReportsNull()
	{
		var signature = new SignatureInformation("f()", activeParameter: SignatureActiveParameterSelection.At(3));
		Assert.IsNull(signature.ActiveParameterIndex);
	}

	[TestMethod]
	public void Signature_SpecifiedIndexAboveRange_FallsBackToFirstParameter()
	{
		var signature = new SignatureInformation(
			"f(a, b)",
			activeParameter: SignatureActiveParameterSelection.At(5),
			parameters: [new ParameterInformation("a"), new ParameterInformation("b")]
		);

		Assert.AreEqual(0, signature.ActiveParameterIndex);
	}

	[TestMethod]
	public void Signature_ActiveParameterSelection_IsTheValueTheConstructorReceived()
	{
		var parameters = new[] { new ParameterInformation("a"), new ParameterInformation("b") };

		Assert.AreEqual(SignatureActiveParameterSelection.NotSpecified, new SignatureInformation("f(a, b)", parameters: parameters).ActiveParameterSelection);

		Assert.AreEqual(
			SignatureActiveParameterSelection.None,
			new SignatureInformation("f(a, b)", activeParameter: SignatureActiveParameterSelection.None, parameters: parameters).ActiveParameterSelection
		);

		// The index is read back as given, while ActiveParameterIndex normalizes it into the parameter range.
		var outOfRange = new SignatureInformation("f(a, b)", activeParameter: SignatureActiveParameterSelection.At(5), parameters: parameters);

		Assert.AreEqual(SignatureActiveParameterSelection.At(5), outOfRange.ActiveParameterSelection);
		Assert.AreEqual(0, outOfRange.ActiveParameterIndex);
	}

	[TestMethod]
	public void GetParameterLabelRange_ForAParameterWithARange_ReturnsThatRange()
	{
		var signature = new SignatureInformation(
			"f(first, second)",
			parameters: [new ParameterInformation("first", labelRange: new TextRange(2, 5)), new ParameterInformation("second", labelRange: new TextRange(9, 6))]
		);

		Assert.AreEqual(new TextRange(2, 5), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(9, 6), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForAPlainLabel_SearchesTheSignatureLabel()
	{
		var signature = new SignatureInformation("f(alpha, beta)", parameters: [new ParameterInformation("alpha"), new ParameterInformation("beta")]);

		Assert.AreEqual(new TextRange(2, 5), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(9, 4), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForARepeatedLabel_SearchesAfterThePreviousParameter()
	{
		var signature = new SignatureInformation("f(a, a)", parameters: [new ParameterInformation("a"), new ParameterInformation("a")]);

		Assert.AreEqual(new TextRange(2, 1), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(5, 1), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_StartsTheSearchAfterTheRangeOfThePreviousParameter()
	{
		// The first parameter names the second "x" by its range, so the search of the second one has nothing left to find.
		var signature = new SignatureInformation(
			"f(x, x)",
			parameters: [new ParameterInformation("x", labelRange: new TextRange(5, 1)), new ParameterInformation("x")]
		);

		Assert.AreEqual(new TextRange(5, 1), signature.GetParameterLabelRange(0));
		Assert.IsNull(signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_AfterAnUnlocatedParameter_KeepsTheStartOfTheSearch()
	{
		var signature = new SignatureInformation(
			"f(a, c)",
			parameters: [new ParameterInformation("a"), new ParameterInformation("missing"), new ParameterInformation("c")]
		);

		Assert.IsNull(signature.GetParameterLabelRange(1));
		Assert.AreEqual(new TextRange(5, 1), signature.GetParameterLabelRange(2));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForAFirstParameterThatIsInsideTheName_ResolvesToTheArgument()
	{
		var signature = new SignatureInformation(
			"AnimationSlot= Slot, AnimSlotFlags, ...",
			parameters: [new ParameterInformation("Slot"), new ParameterInformation("AnimSlotFlags"), new ParameterInformation("...")]
		);

		Assert.AreEqual(new TextRange(15, 4), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(21, 13), signature.GetParameterLabelRange(1));
		Assert.AreEqual(new TextRange(36, 3), signature.GetParameterLabelRange(2));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForANameEqualToTheFirstParameter_ResolvesToTheSecondOccurrence()
	{
		var signature = new SignatureInformation(
			"Slot= Slot, Flags",
			parameters: [new ParameterInformation("Slot"), new ParameterInformation("Flags")]
		);

		Assert.AreEqual(new TextRange(6, 4), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(12, 5), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForParametersThatAreASuffixAndAPrefixOfTheName_ResolveToTheArguments()
	{
		var signature = new SignatureInformation(
			"foo(oo, f)",
			parameters: [new ParameterInformation("oo"), new ParameterInformation("f")]
		);

		Assert.AreEqual(new TextRange(4, 2), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(8, 1), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForALaterParameterInsideAnEarlierArgument_ResolvesToTheWholeWord()
	{
		var signature = new SignatureInformation(
			"f(a, ba, b)",
			parameters: [new ParameterInformation("a"), new ParameterInformation("b")]
		);

		Assert.AreEqual(new TextRange(2, 1), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(9, 1), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForALabelWithPunctuationAtItsEdges_ChecksOnlyTheWordSides()
	{
		var signature = new SignatureInformation(
			"f(ax..., x..., [x])",
			parameters: [new ParameterInformation("x..."), new ParameterInformation("[x]")]
		);

		Assert.AreEqual(new TextRange(9, 4), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(15, 3), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForALabelWithoutAWholeWordMatch_FallsBackToThePlainSearch()
	{
		var signature = new SignatureInformation(
			"f(foobar)",
			parameters: [new ParameterInformation("oba")]
		);

		Assert.AreEqual(new TextRange(4, 3), signature.GetParameterLabelRange(0));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForALabelWithoutAName_ResolvesTheFirstParameterAtZero()
	{
		var signature = new SignatureInformation(
			"Slot, Flags",
			parameters: [new ParameterInformation("Slot"), new ParameterInformation("Flags")]
		);

		Assert.AreEqual(new TextRange(0, 4), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(6, 5), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForALabelWithoutANameWhoseFirstParameterRepeats_ResolvesEachInOrder()
	{
		var signature = new SignatureInformation("x, x", parameters: [new ParameterInformation("x"), new ParameterInformation("x")]);

		Assert.AreEqual(new TextRange(0, 1), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(3, 1), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForTwoParametersWithTheSamePlainLabel_ResolveToTheirOwnOccurrences()
	{
		var signature = new SignatureInformation(
			"f(x, x)",
			parameters: [new ParameterInformation("x"), new ParameterInformation("x")]
		);

		Assert.AreEqual(new TextRange(2, 1), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(5, 1), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_NamelessAssignmentLabel_KeepsBothParameters()
	{
		var signature = new SignatureInformation(
			"x = 1, y = x",
			parameters: [new ParameterInformation("x"), new ParameterInformation("y")]
		);

		Assert.AreEqual(new TextRange(0, 1), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(7, 1), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_NamelessTypedLabel_KeepsBothParameters()
	{
		var signature = new SignatureInformation(
			"T value, T other",
			parameters: [new ParameterInformation("T value"), new ParameterInformation("T other")]
		);

		Assert.AreEqual(new TextRange(0, 7), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(9, 7), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_NamelessTypeNameLabel_KeepsBothParameters()
	{
		var signature = new SignatureInformation(
			"int x, int y",
			parameters: [new ParameterInformation("int x"), new ParameterInformation("int y")]
		);

		Assert.AreEqual(new TextRange(0, 5), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(7, 5), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_NamelessAnnotatedLabel_KeepsBothParameters()
	{
		var signature = new SignatureInformation(
			"a: int, b: a",
			parameters: [new ParameterInformation("a: int"), new ParameterInformation("b: a")]
		);

		Assert.AreEqual(new TextRange(0, 6), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(8, 4), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_NamelessLabelWithSpaceBeforeComma_KeepsBothParameters()
	{
		var signature = new SignatureInformation(
			"a , a",
			parameters: [new ParameterInformation("a"), new ParameterInformation("a")]
		);

		Assert.AreEqual(new TextRange(0, 1), signature.GetParameterLabelRange(0));
		Assert.AreEqual(new TextRange(4, 1), signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForABlankLabel_ReturnsNull()
	{
		var signature = new SignatureInformation("f(a, b)", parameters: [new ParameterInformation(string.Empty), new ParameterInformation(" ")]);

		Assert.IsNull(signature.GetParameterLabelRange(0));
		Assert.IsNull(signature.GetParameterLabelRange(1));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForALabelThatIsNotInTheSignatureLabel_ReturnsNull()
	{
		var signature = new SignatureInformation("f(a)", parameters: [new ParameterInformation("value")]);

		Assert.IsNull(signature.GetParameterLabelRange(0));
	}

	[TestMethod]
	public void GetParameterLabelRange_ForAnIndexOutsideTheParameters_Throws()
	{
		var signature = new SignatureInformation("f(a)", parameters: [new ParameterInformation("a")]);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => signature.GetParameterLabelRange(-1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => signature.GetParameterLabelRange(1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SignatureInformation("f()").GetParameterLabelRange(0));
	}

	[TestMethod]
	public void Signature_Label_IsStoredAsSupplied()
	{
		// Labels are primary display text: editors render them verbatim and match parameter labels
		// into the signature label, so they are deliberately not normalized.
		var signature = new SignatureInformation("  print()  ");
		Assert.AreEqual("  print()  ", signature.Label);
	}

	[TestMethod]
	public void Signature_BlankLabel_Throws() => Assert.ThrowsExactly<ArgumentException>(() => new SignatureInformation("   "));

	[TestMethod]
	public void Signature_WhitespaceDocumentation_IsNormalizedToAbsent()
	{
		var signature = new SignatureInformation("print()", documentation: "   ");
		Assert.IsNull(signature.Documentation);
	}

	[TestMethod]
	public void Signature_PaddedDocumentation_IsTrimmed()
	{
		var signature = new SignatureInformation("print()", documentation: "  Prints a value.  ");
		Assert.AreEqual("Prints a value.", signature.Documentation);
	}

	[TestMethod]
	public void Signature_ParameterSnapshot_IsOwned()
	{
		var parameters = new List<ParameterInformation> { new("a") };
		var signature = new SignatureInformation("f(a)", parameters: parameters);

		parameters.Add(new ParameterInformation("b"));

		Assert.HasCount(1, signature.Parameters);
		Assert.AreEqual("a", signature.Parameters[0].Label);
	}

	[TestMethod]
	public void Signature_NullParameterElement_Throws()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			new SignatureInformation("f(a, b)", parameters: [new ParameterInformation("a"), null!])
		);

		Assert.AreEqual("parameters", exception.ParamName);
		Assert.Contains("index 1", exception.Message, "The error should identify the offending element.");
	}
}
