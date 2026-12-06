namespace Nickelony.Toolkit.MessageBox;

/// <summary>The set of preset buttons a message box shows, named as the Windows message box names them.</summary>
/// <remarks>The set is closed because it mirrors the preset button sets of the Windows message box.</remarks>
public enum MessageBoxButtons
{
	/// <summary>One OK button.</summary>
	OK = 0,

	/// <summary>OK and Cancel.</summary>
	OKCancel = 1,

	/// <summary>Abort, Retry and Ignore.</summary>
	AbortRetryIgnore = 2,

	/// <summary>Yes, No and Cancel.</summary>
	YesNoCancel = 3,

	/// <summary>Yes and No.</summary>
	YesNo = 4,

	/// <summary>Retry and Cancel.</summary>
	RetryCancel = 5,

	/// <summary>Cancel, Try Again and Continue.</summary>
	CancelTryContinue = 6,
}
