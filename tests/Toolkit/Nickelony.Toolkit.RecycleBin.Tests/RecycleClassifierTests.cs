namespace Nickelony.Toolkit.RecycleBin.Tests;

/// <summary>
/// Covers how what the shell reports about a delete becomes the outcome of the send, on every system, because the
/// classification reads no shell.
/// </summary>
[TestClass]
public sealed class RecycleClassifierTests
{
	private const string ItemPath = @"C:\data\item.txt";
	private const string BinPath = @"C:\$Recycle.Bin\S-1-5-21-1\$R1A2B3C.txt";

	private static RecycleResult Classify(
		bool wouldDeletePermanently = false,
		int error = 0,
		bool aborted = false,
		bool isStillThere = false,
		string? recycledPath = BinPath,
		bool reportedDeletedWithoutLocation = false,
		Exception? locationFailure = null
	)
	{
		return RecycleClassifier.Classify(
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
	public void Classify_AnItemThatLeftItsPlaceForTheBin_IsRecycledWithItsPlaceAndNoFailure()
	{
		RecycleResult result = Classify();

		Assert.AreEqual(RecycleOutcome.Recycled, result.Outcome);
		Assert.AreEqual(BinPath, result.RecycledPath);
		Assert.IsNull(result.Failure);
	}

	[TestMethod]
	public void Classify_AShellThatWouldDeleteForGood_IsRefusedWithAFailureThatNamesTheItem()
	{
		RecycleResult result = Classify(wouldDeletePermanently: true, recycledPath: null);

		Assert.AreEqual(RecycleOutcome.Refused, result.Outcome);
		Assert.IsNull(result.RecycledPath);
		Assert.IsInstanceOfType<IOException>(result.Failure);
		Assert.Contains(ItemPath, result.Failure.Message);
	}

	[TestMethod]
	public void Classify_ARefusalWinsOverAnErrorCodeThatItCaused()
	{
		RecycleResult result = Classify(wouldDeletePermanently: true, error: unchecked((int)0x80004004), aborted: true, recycledPath: null);

		Assert.AreEqual(RecycleOutcome.Refused, result.Outcome);
	}

	[TestMethod]
	public void Classify_ANegativeErrorCode_IsFailedAndKeepsTheErrorOfTheShell()
	{
		RecycleResult result = Classify(error: unchecked((int)0x80070005), recycledPath: null);

		Assert.AreEqual(RecycleOutcome.Failed, result.Outcome);
		Assert.IsNull(result.RecycledPath);
		Assert.IsInstanceOfType<IOException>(result.Failure);
		Assert.IsNotNull(result.Failure.InnerException);
		Assert.Contains("0x80070005", result.Failure.Message);
	}

	[TestMethod]
	public void Classify_AnAbortedOperation_IsFailedWithNoInnerError()
	{
		RecycleResult result = Classify(aborted: true, recycledPath: null);

		Assert.AreEqual(RecycleOutcome.Failed, result.Outcome);
		Assert.IsNull(result.Failure?.InnerException);
	}

	[TestMethod]
	public void Classify_AnItemThatIsStillInItsPlace_IsFailedWhateverThePlaceInTheBinSays()
	{
		RecycleResult result = Classify(isStillThere: true);

		Assert.AreEqual(RecycleOutcome.Failed, result.Outcome);
		Assert.IsNull(result.RecycledPath);
		Assert.Contains("still there", result.Failure!.Message);
	}

	[TestMethod]
	public void Classify_AnItemThatLeftWithoutAPlaceThatTheShellReportedAsDeleted_IsLocationUnknownAndSaysItMayBeDeleted()
	{
		RecycleResult result = Classify(recycledPath: null, reportedDeletedWithoutLocation: true);

		Assert.AreEqual(RecycleOutcome.LocationUnknown, result.Outcome);
		Assert.IsNull(result.RecycledPath);
		Assert.Contains("deleted for good", result.Failure!.Message);
	}

	[TestMethod]
	public void Classify_AnItemThatLeftWithAPlaceThatCannotBeRead_IsLocationUnknownAndKeepsWhyTheReadFailed()
	{
		var readFailure = new IOException("The shell could not name the recycled item.");

		RecycleResult result = Classify(recycledPath: null, locationFailure: readFailure);

		Assert.AreEqual(RecycleOutcome.LocationUnknown, result.Outcome);
		Assert.IsNull(result.RecycledPath);
		Assert.AreSame(readFailure, result.Failure!.InnerException);
		Assert.Contains("cannot be told", result.Failure.Message);
	}

	[TestMethod]
	public void Classify_APlaceThatIsEmpty_IsNoPlace()
	{
		RecycleResult result = Classify(recycledPath: string.Empty);

		Assert.AreEqual(RecycleOutcome.LocationUnknown, result.Outcome);
	}

	[TestMethod]
	[DataRow(RecycleOutcome.Unknown, 0)]
	[DataRow(RecycleOutcome.Recycled, 1)]
	[DataRow(RecycleOutcome.Refused, 2)]
	[DataRow(RecycleOutcome.Failed, 3)]
	[DataRow(RecycleOutcome.LocationUnknown, 4)]
	public void RecycleOutcome_Member_KeepsItsValue(RecycleOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void RecycleOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(5, Enum.GetValues<RecycleOutcome>());
}
