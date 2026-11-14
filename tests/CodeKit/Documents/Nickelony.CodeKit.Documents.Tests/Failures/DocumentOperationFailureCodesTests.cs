using System.Text;
using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>Covers the classification of an exception onto the failure code a document operation reports.</summary>
[TestClass]
public sealed class DocumentOperationFailureCodesTests
{
	[TestMethod]
	public void ClassifyReadFailure_MapsTheExceptionToItsCodeOrTheCallersFallback()
	{
		(Exception Exception, string Expected)[] cases =
		[
			(new UnauthorizedAccessException(), DocumentOperationFailureCodes.AccessDenied),
			(new DecoderFallbackException(), DocumentOperationFailureCodes.InvalidEncoding),
			(new IOException(), "Fallback"),
			(new InvalidOperationException(), "Fallback"),
		];

		foreach ((Exception exception, string expected) in cases)
			Assert.AreEqual(expected, DocumentOperationFailureCodes.ClassifyReadFailure(exception, "Fallback"), exception.GetType().Name);
	}

	[TestMethod]
	public void ClassifyWriteFailure_MapsAnEncodingFailureToInvalidEncodingAndEverythingElseToWriteFailed()
	{
		(Exception Exception, string Expected)[] cases =
		[
			(new EncoderFallbackException(), DocumentOperationFailureCodes.InvalidEncoding),
			(new IOException(), DocumentOperationFailureCodes.WriteFailed),
			(new UnauthorizedAccessException(), DocumentOperationFailureCodes.WriteFailed),
		];

		foreach ((Exception exception, string expected) in cases)
			Assert.AreEqual(expected, DocumentOperationFailureCodes.ClassifyWriteFailure(exception), exception.GetType().Name);
	}

	[TestMethod]
	public void ClassifyDirectoryOperationFailure_MapsAPermissionFailureToAccessDeniedAndEverythingElseToTheOperationCode()
	{
		(Exception Exception, string Expected)[] cases =
		[
			(new UnauthorizedAccessException(), DocumentOperationFailureCodes.AccessDenied),
			(new IOException(), "OperationCode"),
			(new InvalidOperationException(), "OperationCode"),
		];

		foreach ((Exception exception, string expected) in cases)
		{
			Assert.AreEqual(
				expected,
				DocumentOperationFailureCodes.ClassifyDirectoryOperationFailure(exception, "OperationCode"),
				exception.GetType().Name
			);
		}
	}
}
