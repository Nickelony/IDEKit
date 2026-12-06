using System.Text;
using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>Covers the classification of an exception onto the failure code a document operation reports.</summary>
[TestClass]
public sealed class DocumentOperationFailureTests
{
	[TestMethod]
	public void FromException_MapsTheExceptionToItsCodeOrTheCallersFallback()
	{
		(Exception Exception, string Expected)[] cases =
		[
			(new UnauthorizedAccessException(), DocumentOperationFailureCodes.AccessDenied),
			(new DecoderFallbackException(), DocumentOperationFailureCodes.InvalidEncoding),
			(new EncoderFallbackException(), DocumentOperationFailureCodes.InvalidEncoding),
			(new IOException(), "Fallback"),
			(new InvalidOperationException(), "Fallback"),
		];

		foreach ((Exception exception, string expected) in cases)
			Assert.AreEqual(expected, DocumentOperationFailure.FromException(exception, "Fallback").Code, exception.GetType().Name);
	}

	[TestMethod]
	public void FromException_KeepsTheExceptionAndItsMessage()
	{
		var exception = new IOException("The disk is full.");

		DocumentOperationFailure failure = DocumentOperationFailure.FromException(exception, DocumentOperationFailureCodes.WriteFailed);

		Assert.AreSame(exception, failure.Exception);
		Assert.AreEqual("The disk is full.", failure.Message);
	}

	[TestMethod]
	public void FromException_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentOperationFailure.FromException(null!, "Fallback"));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentOperationFailure.FromException(new IOException(), null!));
	}
}
