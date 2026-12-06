using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Projects the editor's signature-help trigger context onto the protocol payload
/// that a <c>textDocument/signatureHelp</c> request carries.
/// </summary>
internal static class SignatureHelpContextConversion
{
	/// <summary>
	/// Projects an editor-side trigger context into the protocol payload, or reports <see langword="null"/>
	/// when the caller supplied no context.
	/// </summary>
	internal static SignatureHelpContextPayload? ToProtocol(SignatureHelpContext? context)
	{
		if (context is null)
			return null;

		return new SignatureHelpContextPayload(
			TriggerKind: SignatureHelpTriggerKindConversion.ToProtocol(context.TriggerKind),
			IsRetrigger: context.IsRetrigger,
			TriggerCharacter: context.TriggerCharacter?.ToString(),
			ActiveSignatureHelp: ToProtocolResponse(context.ActiveSignatureHelp)
		);
	}

	/// <summary>Rebuilds the visible signature-help payload as a spec-shaped <c>SignatureHelp</c> object.</summary>
	/// <remarks>
	/// Parameter labels are forwarded as label text, so the offset range the editor model
	/// may carry is dropped, and documentation keeps its markup kind. Each signature writes its own active-parameter
	/// selection, and the payload-level index carries the effective selection of the active signature.
	/// </remarks>
	private static SignatureHelpPayload? ToProtocolResponse(SignatureHelpInformation? activeSignatureHelp)
	{
		if (activeSignatureHelp is null)
			return null;

		IReadOnlyList<SignatureInformation> signatures = activeSignatureHelp.Signatures;
		var signaturePayloads = new SignatureInformationPayload[signatures.Count];

		for (int i = 0; i < signatures.Count; i++)
		{
			SignatureInformation signature = signatures[i];
			IReadOnlyList<ParameterInformation> parameters = signature.Parameters;
			ParameterInformationPayload[]? parameterPayloads = parameters.Count > 0 ? new ParameterInformationPayload[parameters.Count] : null;

			if (parameterPayloads is not null)
			{
				for (int j = 0; j < parameters.Count; j++)
				{
					ParameterInformation parameter = parameters[j];

					parameterPayloads[j] = new ParameterInformationPayload
					{
						Label = SignatureHelpParameterLabelPayload.FromText(parameter.Label),

						Documentation = parameter.Documentation is { } parameterDocumentation
							? new MarkupContentPayload
							{
								Kind = MarkupKindConversion.ToProtocol(parameterDocumentation.Kind),
								Value = parameterDocumentation.Value,
							}
							: null,
					};
				}
			}

			signaturePayloads[i] = new SignatureInformationPayload
			{
				Label = signature.Label,

				Documentation = signature.Documentation is { } signatureDocumentation
					? new MarkupContentPayload
					{
						Kind = MarkupKindConversion.ToProtocol(signatureDocumentation.Kind),
						Value = signatureDocumentation.Value,
					}
					: null,

				ActiveParameter = ToProtocol(signature.ActiveParameterSelection),
				Parameters = parameterPayloads,
			};
		}

		return new SignatureHelpPayload
		{
			ActiveSignature = activeSignatureHelp.ActiveSignatureIndex,

			// A null effective index is written as an explicit JSON null: that is the LSP 3.18
			// "no active parameter" state, while an omitted property would tell the server to fall
			// back to the first parameter. A pre-3.18 schema that types the property as uinteger
			// would treat the explicit null as absent.
			ActiveParameter = activeSignatureHelp.ActiveParameterIndex is int activeParameter
				? SignatureHelpActiveParameterPayload.FromIndex(activeParameter)
				: SignatureHelpActiveParameterPayload.Null,

			Signatures = signaturePayloads,
		};
	}

	// An unspecified selection stays absent, so the payload-level index applies to the signature as the server sent it.
	private static SignatureHelpActiveParameterPayload ToProtocol(SignatureActiveParameterSelection selection)
	{
		if (selection.Index is int index)
			return SignatureHelpActiveParameterPayload.FromIndex(index);

		return selection.IsNone ? SignatureHelpActiveParameterPayload.Null : SignatureHelpActiveParameterPayload.Absent;
	}
}
