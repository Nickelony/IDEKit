namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>Verifies the defaults and validation of <see cref="ProcessRunnerOptions"/>.</summary>
[TestClass]
public sealed class ProcessRunnerOptionsTests
{
	[TestMethod]
	public void StopGracePeriod_Default_IsTwoSeconds() => Assert.AreEqual(TimeSpan.FromSeconds(2), new ProcessRunnerOptions().StopGracePeriod);

	[TestMethod]
	public void StopGracePeriod_Zero_IsAccepted() => Assert.AreEqual(TimeSpan.Zero, new ProcessRunnerOptions { StopGracePeriod = TimeSpan.Zero }.StopGracePeriod);

	[TestMethod]
	public void StopGracePeriod_NegativeValue_IsRejected() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProcessRunnerOptions { StopGracePeriod = TimeSpan.FromMilliseconds(-1) });

	[TestMethod]
	public void StopGracePeriod_ExceedingInt32Milliseconds_IsRejected() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProcessRunnerOptions { StopGracePeriod = TimeSpan.FromDays(30) });

	[TestMethod]
	public void TerminationConfirmationGracePeriod_Default_IsFiveSeconds() =>
		Assert.AreEqual(TimeSpan.FromSeconds(5), new ProcessRunnerOptions().KillConfirmationGracePeriod);

	[TestMethod]
	public void OutputDrainGracePeriod_Default_IsFiveSeconds() =>
		Assert.AreEqual(TimeSpan.FromSeconds(5), new ProcessRunnerOptions().OutputDrainGracePeriod);

	[TestMethod]
	public void TerminationConfirmationGracePeriod_NegativeValue_IsRejected() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProcessRunnerOptions { KillConfirmationGracePeriod = TimeSpan.FromMilliseconds(-1) });

	[TestMethod]
	public void OutputDrainGracePeriod_NegativeValue_IsRejected() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProcessRunnerOptions { OutputDrainGracePeriod = TimeSpan.FromMilliseconds(-1) });

	[TestMethod]
	public void TerminationConfirmationGracePeriod_Int32MillisecondsMaximum_IsAccepted()
	{
		var options = new ProcessRunnerOptions { KillConfirmationGracePeriod = TimeSpan.FromMilliseconds(int.MaxValue) };
		Assert.AreEqual(TimeSpan.FromMilliseconds(int.MaxValue), options.KillConfirmationGracePeriod);
	}

	[TestMethod]
	public void OutputDrainGracePeriod_Int32MillisecondsMaximum_IsAccepted()
	{
		var options = new ProcessRunnerOptions { OutputDrainGracePeriod = TimeSpan.FromMilliseconds(int.MaxValue) };
		Assert.AreEqual(TimeSpan.FromMilliseconds(int.MaxValue), options.OutputDrainGracePeriod);
	}

	[TestMethod]
	public void TerminationConfirmationGracePeriod_ExceedingInt32Milliseconds_IsRejected() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProcessRunnerOptions { KillConfirmationGracePeriod = TimeSpan.FromDays(30) });

	[TestMethod]
	public void OutputDrainGracePeriod_ExceedingInt32Milliseconds_IsRejected() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProcessRunnerOptions { OutputDrainGracePeriod = TimeSpan.FromDays(30) });

	[TestMethod]
	public void KillDescendantsWithRun_Default_IsOff()
	{
		Assert.IsFalse(new ProcessRunnerOptions().KillDescendantsWithRun);
		Assert.IsFalse(ProcessRunnerOptions.Default.KillDescendantsWithRun);
	}

	[TestMethod]
	public void MaxCapturedCharactersPerStream_Defaults_AreTenMillionCharacters()
	{
		Assert.AreEqual(10_000_000, new ProcessRunnerOptions().MaxCapturedCharactersPerStream);
		Assert.AreEqual(10_000_000, ProcessRunnerOptions.Default.MaxCapturedCharactersPerStream);
	}

	[TestMethod]
	public void MaxCapturedCharactersPerStream_Null_RemovesTheBound()
	{
		var options = new ProcessRunnerOptions { MaxCapturedCharactersPerStream = null };
		Assert.IsNull(options.MaxCapturedCharactersPerStream);
	}

	[TestMethod]
	public void MaxCapturedCharactersPerStream_NegativeValue_IsRejected() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProcessRunnerOptions { MaxCapturedCharactersPerStream = -1 });

	[TestMethod]
	public void MaxCapturedCharactersPerStream_Zero_IsAccepted()
	{
		var options = new ProcessRunnerOptions { MaxCapturedCharactersPerStream = 0 };
		Assert.AreEqual(0, options.MaxCapturedCharactersPerStream);
	}

	[TestMethod]
	public void GracePeriods_Zero_AreAccepted()
	{
		var options = new ProcessRunnerOptions { KillConfirmationGracePeriod = TimeSpan.Zero, OutputDrainGracePeriod = TimeSpan.Zero };

		Assert.AreEqual(TimeSpan.Zero, options.KillConfirmationGracePeriod);
		Assert.AreEqual(TimeSpan.Zero, options.OutputDrainGracePeriod);
	}
}
