using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.InlineValues;

/// <summary>Describes the stopped debugger that inline values are listed for.</summary>
/// <remarks>
/// A later member arrives as an optional init-only property beside the positional ones, so positional construction
/// and deconstruction keep compiling.
/// </remarks>
/// <param name="FrameId">
/// The identifier of the stack frame the debugger stopped in, as the debug adapter numbers its frames.
/// </param>
/// <param name="StoppedLocation">
/// The span of the document where the debugger stopped, in the text the values are asked for.
/// </param>
public readonly record struct InlineValueContext(int FrameId, TextRange StoppedLocation);
