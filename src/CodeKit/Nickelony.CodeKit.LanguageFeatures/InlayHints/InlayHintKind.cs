namespace Nickelony.CodeKit.LanguageFeatures.InlayHints;

/// <summary>Names what an inlay hint tells, so a host can draw the kinds apart or hide one.</summary>
public enum InlayHintKind
{
	/// <summary>A hint of no kind the protocol names.</summary>
	Other,

	/// <summary>The type of an expression the source leaves implicit.</summary>
	Type,

	/// <summary>The name of the parameter an argument is passed to.</summary>
	Parameter,
}
