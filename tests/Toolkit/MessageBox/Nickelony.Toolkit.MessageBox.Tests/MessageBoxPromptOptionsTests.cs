namespace Nickelony.Toolkit.MessageBox.Tests;

[TestClass]
public sealed class MessageBoxPromptOptionsTests
{
	[TestMethod]
	public void Default_AsksForAnEmptyFieldWithNoHintAndNoCheck()
	{
		MessageBoxPromptOptions options = MessageBoxPromptOptions.Default;

		Assert.AreEqual(string.Empty, options.InitialValue);
		Assert.IsNull(options.Placeholder);
		Assert.IsNull(options.Validate);
		Assert.AreEqual("Clear", options.ClearLabel);
	}

	[TestMethod]
	public void AWithExpression_ChangesOneOptionAndKeepsTheDefault()
	{
		Func<string, string?> check = text => text.Length == 0 ? "Enter a name." : null;

		MessageBoxPromptOptions options = MessageBoxPromptOptions.Default with
		{
			InitialValue = "Notes",
			Placeholder = "File name",
			Validate = check,
		};

		Assert.AreEqual("Notes", options.InitialValue);
		Assert.AreEqual("File name", options.Placeholder);
		Assert.AreSame(check, options.Validate);
		Assert.AreEqual(string.Empty, MessageBoxPromptOptions.Default.InitialValue);
	}

	[TestMethod]
	public void TheInitialValue_RejectsNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = MessageBoxPromptOptions.Default with { InitialValue = null! });

	[TestMethod]
	public void TheClearLabel_RejectsNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = MessageBoxPromptOptions.Default with { ClearLabel = null! });

	[TestMethod]
	public void TheResult_CarriesTheOutcomeOfTheButtonAndTheTextOfAnAcceptedPrompt()
	{
		var accepted = new MessageBoxPromptResult(MessageBoxOutcome.OK, "Notes");
		var canceled = new MessageBoxPromptResult(MessageBoxOutcome.Cancel, Text: null);

		Assert.AreEqual("Notes", accepted.Text);
		Assert.IsNull(canceled.Text);
		Assert.AreNotEqual(accepted, canceled);
	}
}
