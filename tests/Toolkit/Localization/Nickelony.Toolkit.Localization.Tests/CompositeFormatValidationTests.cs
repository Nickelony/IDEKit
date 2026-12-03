using System.ComponentModel;
using System.Reflection;

namespace Nickelony.Toolkit.Localization.Tests;

[TestClass]
public sealed class CompositeFormatValidationTests
{
	[TestMethod]
	public void Validate_AFormatThatUsesFewerArgumentsThanTheCallSupplies_ReturnsTheTextUnchanged()
	{
		Assert.AreEqual("{0} of {1}", CompositeFormatValidation.Validate("{0} of {1}", "Counter", 2));
		Assert.AreEqual("{1} only", CompositeFormatValidation.Validate("{1} only", "Counter", 2));
		Assert.AreEqual("no placeholder", CompositeFormatValidation.Validate("no placeholder", "Counter", 2));
		Assert.AreEqual("{0:N0} items", CompositeFormatValidation.Validate("{0:N0} items", "Counter", 1));
	}

	[TestMethod]
	public void Validate_AnIndexAtOrPastTheArgumentCount_ThrowsAnArgumentExceptionNamingTheParameter()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.Validate("{1} of {0}", "Counter", 1));

		Assert.AreEqual("Counter", exception.ParamName);
		Assert.IsInstanceOfType<FormatException>(exception.InnerException);
	}

	[TestMethod]
	public void Validate_AnUnclosedBrace_ThrowsAnArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.Validate("{0", "Counter", 1));

	[TestMethod]
	public void Validate_NoArguments_RefusesEveryPlaceholder()
	{
		Assert.AreEqual("plain", CompositeFormatValidation.Validate("plain", "Text", 0));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.Validate("{0}", "Text", 0));
	}

	[TestMethod]
	public void Validate_ANegativeCount_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CompositeFormatValidation.Validate("{0}", "Text", -1));

	[TestMethod]
	public void Validate_ANullTextOrName_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CompositeFormatValidation.Validate(null!, "Text", 1));
		Assert.ThrowsExactly<ArgumentNullException>(() => CompositeFormatValidation.Validate("{0}", null!, 1));
	}

	[TestMethod]
	public void Validate_TheCountForm_JudgesASpecifierByAnInteger()
	{
		Assert.AreEqual("{0:X}", CompositeFormatValidation.Validate("{0:X}", "Counter", 1));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.Validate("{0:t}", "Counter", 1));
	}

	[TestMethod]
	public void Validate_AnIntegerCountAndAnExplicitCastOfACharacter_BindToTheCountForm()
	{
		Assert.AreEqual("{62}", CompositeFormatValidation.Validate("{62}", "Counter", (int)'?'));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.Validate("{63}", "Counter", (int)'?'));
		Assert.AreEqual("{0} {1}", CompositeFormatValidation.Validate("{0} {1}", "Counter", 2));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.Validate("{2}", "Counter", 2));
	}

	[TestMethod]
	[DataRow(typeof(char))]
	[DataRow(typeof(byte))]
	[DataRow(typeof(sbyte))]
	[DataRow(typeof(short))]
	[DataRow(typeof(ushort))]
	public void Validate_ACountOfASmallerKind_IsAnObsoleteErrorThatEditorsHide(Type countType)
	{
		MethodInfo? method = typeof(CompositeFormatValidation).GetMethod(nameof(CompositeFormatValidation.Validate), [typeof(string), typeof(string), countType]);

		Assert.IsNotNull(method);

		ObsoleteAttribute? obsolete = method.GetCustomAttribute<ObsoleteAttribute>();

		Assert.IsNotNull(obsolete);
		Assert.IsTrue(obsolete.IsError);
		StringAssert.Contains(obsolete.Message, nameof(CompositeFormatValidation.ValidateWithSamples));
		StringAssert.Contains(obsolete.Message, "int");
		Assert.AreEqual(EditorBrowsableState.Never, method.GetCustomAttribute<EditorBrowsableAttribute>()?.State);
	}

	[TestMethod]
	[DataRow(typeof(char))]
	[DataRow(typeof(byte))]
	[DataRow(typeof(sbyte))]
	[DataRow(typeof(short))]
	[DataRow(typeof(ushort))]
	public void ValidatePlural_ACountOfASmallerKind_IsAnObsoleteErrorThatEditorsHide(Type countType)
	{
		MethodInfo? method = typeof(CompositeFormatValidation).GetMethod(nameof(CompositeFormatValidation.ValidatePlural), [typeof(PluralText), typeof(string), countType]);

		Assert.IsNotNull(method);

		ObsoleteAttribute? obsolete = method.GetCustomAttribute<ObsoleteAttribute>();

		Assert.IsNotNull(obsolete);
		Assert.IsTrue(obsolete.IsError);
		StringAssert.Contains(obsolete.Message, "int");
		Assert.AreEqual(EditorBrowsableState.Never, method.GetCustomAttribute<EditorBrowsableAttribute>()?.State);
	}

	[TestMethod]
	public void ValidatePlural_TheIntegerCount_IsTheOnlyCountFormWithoutAnObsoleteMarker()
	{
		MethodInfo[] countForms = [.. typeof(CompositeFormatValidation)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Where(method => method.Name == nameof(CompositeFormatValidation.ValidatePlural) && method.GetCustomAttribute<ObsoleteAttribute>() is null)];

		Assert.HasCount(1, countForms);
		Assert.AreEqual(typeof(int), countForms[0].GetParameters()[2].ParameterType);
	}

	[TestMethod]
	public void Validate_TheIntegerCount_IsTheOnlyCountFormWithoutAnObsoleteMarker()
	{
		MethodInfo[] countForms = [.. typeof(CompositeFormatValidation)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Where(method => method.Name == nameof(CompositeFormatValidation.Validate) && method.GetCustomAttribute<ObsoleteAttribute>() is null)];

		Assert.HasCount(1, countForms);
		Assert.AreEqual(typeof(int), countForms[0].GetParameters()[2].ParameterType);
	}

	[TestMethod]
	public void ValidateWithSamples_SamplesOfAFloatingPointNumber_RefuseAnIntegerSpecifierAndAcceptItsOwn()
	{
		Assert.AreEqual("{0:F2}", CompositeFormatValidation.ValidateWithSamples("{0:F2}", "Ratio", 1.5));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.ValidateWithSamples("{0:X}", "Ratio", 1.5));
	}

	[TestMethod]
	public void ValidateWithSamples_SamplesOfADate_AcceptADateSpecifier()
	{
		Assert.AreEqual("{0:t} {1}", CompositeFormatValidation.ValidateWithSamples("{0:t} {1}", "Moment", new DateTime(2026, 11, 22), "name"));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.ValidateWithSamples("{0:t} {2}", "Moment", new DateTime(2026, 11, 22), "name"));
	}

	[TestMethod]
	public void ValidateWithSamples_OneSampleOfAKindThatConvertsToAnInteger_IsASampleAndNeverTheCount()
	{
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.ValidateWithSamples("{5}", "Letter", '?'));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.ValidateWithSamples("{150}", "Small", (byte)200));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.ValidateWithSamples("{1}", "Small", (short)1));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.ValidateWithSamples("{1}", "Small", (sbyte)1));
		Assert.AreEqual("{0}", CompositeFormatValidation.ValidateWithSamples("{0}", "Number", 0));
		Assert.AreEqual("{0} {0:X}", CompositeFormatValidation.ValidateWithSamples("{0} {0:X}", "Small", (ushort)1));
	}

	[TestMethod]
	public void ValidateWithSamples_AnEnumSample_RefusesASpecifierThatAnEnumRejects()
	{
		Assert.AreEqual("{0:G} {0:D}", CompositeFormatValidation.ValidateWithSamples("{0:G} {0:D}", "Day", DayOfWeek.Monday));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.ValidateWithSamples("{0:N0}", "Day", DayOfWeek.Monday));
	}

	[TestMethod]
	public void ValidateWithSamples_ANullSampleArray_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => CompositeFormatValidation.ValidateWithSamples("{0}", "Text", (object?[])null!));
}
