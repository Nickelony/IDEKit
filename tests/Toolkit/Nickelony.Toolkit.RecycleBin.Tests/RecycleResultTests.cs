namespace Nickelony.Toolkit.RecycleBin.Tests;

/// <summary>
/// Covers how what the shell reports about a delete becomes the outcome of the send, on every system, because the
/// conversion reads no shell.
/// </summary>
[TestClass]
public sealed class RecycleResultTests
{
	private const string ItemPath = @"C:\data\item.txt";
	private const string BinPath = @"C:\$Recycle.Bin\S-1-5-21-1\$R1A2B3C.txt";

	private static RecycleResult Report(
		bool wouldDeletePermanently = false,
		int error = 0,
		bool aborted = false,
		bool isStillThere = false,
		string? recycledPath = BinPath,
		bool reportedDeletedWithoutLocation = false,
		Exception? locationFailure = null
	)
	{
		return RecycleResult.FromShellReport(
			ItemPath,
			wouldDeletePermanently,
			error,
			aborted,
			isStillThere,
			recycledPath,
			reportedDeletedWithoutLocation,
			locationFailure
		);
	}

	[TestMethod]
	public void FromShellReport_AnItemThatLeftItsPlaceForTheBin_IsRecycledWithItsPlaceAndNoFailure()
	{
		RecycleResult result = Report();

		Assert.AreEqual(RecycleOutcome.Recycled, result.Outcome);
		Assert.AreEqual(BinPath, result.RecycledPath);
		Assert.IsNull(result.Failure);
	}

	[TestMethod]
	public void FromShellReport_AShellThatWouldDeleteForGood_IsRefusedWithAFailureThatNamesTheItem()
	{
		RecycleResult result = Report(wouldDeletePermanently: true, recycledPath: null);

		Assert.AreEqual(RecycleOutcome.Refused, result.Outcome);
		Assert.IsNull(result.RecycledPath);
		Assert.IsInstanceOfType<IOException>(result.Failure);
		Assert.Contains(ItemPath, result.Failure.Message);
	}

	[TestMethod]
	public void FromShellReport_ARefusalWinsOverAnErrorCodeThatItCaused()
	{
		RecycleResult result = Report(wouldDeletePermanently: true, error: unchecked((int)0x80004004), aborted: true, recycledPath: null);

		Assert.AreEqual(RecycleOutcome.Refused, result.Outcome);
	}

	[TestMethod]
	public void FromShellReport_ANegativeErrorCode_IsFailedAndKeepsTheErrorOfTheShell()
	{
		RecycleResult result = Report(error: unchecked((int)0x80070005), recycledPath: null);

		Assert.AreEqual(RecycleOutcome.Failed, result.Outcome);
		Assert.IsNull(result.RecycledPath);
		Assert.IsInstanceOfType<IOException>(result.Failure);
		Assert.IsNotNull(result.Failure.InnerException);
		Assert.Contains("0x80070005", result.Failure.Message);
	}

	[TestMethod]
	public void FromShellReport_AnAbortedOperation_IsFailedWithNoInnerError()
	{
		RecycleResult result = Report(aborted: true, recycledPath: null);

		Assert.AreEqual(RecycleOutcome.Failed, result.Outcome);
		Assert.IsNull(result.Failure?.InnerException);
	}

	[TestMethod]
	public void FromShellReport_AnItemThatIsStillInItsPlace_IsFailedWhateverThePlaceInTheBinSays()
	{
		RecycleResult result = Report(isStillThere: true);

		Assert.AreEqual(RecycleOutcome.Failed, result.Outcome);
		Assert.IsNull(result.RecycledPath);
		Assert.Contains("still there", result.Failure!.Message);
	}

	[TestMethod]
	public void FromShellReport_AnItemThatLeftWithoutAPlaceThatTheShellReportedAsDeleted_IsLocationUnknownAndSaysItMayBeDeleted()
	{
		RecycleResult result = Report(recycledPath: null, reportedDeletedWithoutLocation: true);

		Assert.AreEqual(RecycleOutcome.LocationUnknown, result.Outcome);
		Assert.IsNull(result.RecycledPath);
		Assert.Contains("deleted for good", result.Failure!.Message);
	}

	[TestMethod]
	public void FromShellReport_AnItemThatLeftWithAPlaceThatCannotBeRead_IsLocationUnknownAndKeepsWhyTheReadFailed()
	{
		var readFailure = new IOException("The shell could not name the recycled item.");

		RecycleResult result = Report(recycledPath: null, locationFailure: readFailure);

		Assert.AreEqual(RecycleOutcome.LocationUnknown, result.Outcome);
		Assert.IsNull(result.RecycledPath);
		Assert.AreSame(readFailure, result.Failure!.InnerException);
		Assert.Contains("cannot be told", result.Failure.Message);
	}

	[TestMethod]
	public void FromShellReport_APlaceThatIsEmpty_IsNoPlace()
	{
		RecycleResult result = Report(recycledPath: string.Empty);

		Assert.AreEqual(RecycleOutcome.LocationUnknown, result.Outcome);
	}

	[TestMethod]
	[DataRow(RecycleOutcome.Unknown, 0)]
	[DataRow(RecycleOutcome.Recycled, 1)]
	[DataRow(RecycleOutcome.Refused, 2)]
	[DataRow(RecycleOutcome.Failed, 3)]
	[DataRow(RecycleOutcome.LocationUnknown, 4)]
	[DataRow(RecycleOutcome.Canceled, 5)]
	public void RecycleOutcome_Member_KeepsItsValue(RecycleOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void RecycleOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(6, Enum.GetValues<RecycleOutcome>());
}
