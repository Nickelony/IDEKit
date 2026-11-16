using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A public type sits in the root namespace of a package with feature namespaces only when the whole package uses
/// it and its name carries the package concept, or when it belongs to the host-facing surface that the package's main
/// audience imports.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class RootNamespaceGuardTests
{
	private const string Guard = nameof(RootNamespaceGuardTests);

	// The folders of the families whose packages may declare a namespace per feature folder. A package that declares one flat namespace has no
	// feature namespaces.
	private static readonly string[] s_familyFolders = ["src/CodeKit", "src/Toolkit"];

	// A public type in the root namespace of a package that also has feature namespaces, keyed by its qualified name. An entry that ends in *
	// covers every type whose qualified name starts with the text before the star.
	private static readonly AllowList s_rootTypes = new(
		"root-namespace types",

		(
			"Nickelony.CodeKit.Text.*",
			"The root namespace is the text model of the package: the snapshots, positions, ranges, line rules and scanners that every namespace below it builds on."
		),

		(
			"Nickelony.CodeKit.Markdown.MarkdownRenderTheme",
			"The host-facing surface: the options, theme, pipeline and seams that a host composes, while the content model and the render plan sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Markdown.MarkdownThickness",
			"The host-facing surface: the options, theme, pipeline and seams that a host composes, while the content model and the render plan sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Markdown.IMarkdownHighlightingCatalog",
			"The host-facing surface: the options, theme, pipeline and seams that a host composes, while the content model and the render plan sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Markdown.MarkdownFlowDirection",
			"The host-facing surface: the options, theme, pipeline and seams that a host composes, while the content model and the render plan sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Markdown.MarkdownWideContentMode",
			"The host-facing surface: the options, theme, pipeline and seams that a host composes, while the content model and the render plan sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Markdown.MarkdownCodeBlockFocusMode",
			"The host-facing surface: the options, theme, pipeline and seams that a host composes, while the content model and the render plan sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Markdown.MarkdownHighlightingResolver",
			"The host-facing surface: the options, theme, pipeline and seams that a host composes, while the content model and the render plan sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Markdown.MarkdownHyperlinkActivator",
			"The host-facing surface: the options, theme, pipeline and seams that a host composes, while the content model and the render plan sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Markdown.MarkdownRenderOptions",
			"The host-facing surface: the options, theme, pipeline and seams that a host composes, while the content model and the render plan sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Markdown.MarkdownRenderPipeline",
			"The host-facing surface: the options, theme, pipeline and seams that a host composes, while the content model and the render plan sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Documents.Views.ApplyRequestedEventArgs",
			"The view contract: a host implements it once, and every Coordination type reaches a view through it."
		),

		(
			"Nickelony.CodeKit.Documents.Views.IDocument*",
			"The view contract: the interfaces a host implements once, and every Coordination type reaches a view through them."
		),

		(
			"Nickelony.CodeKit.Documents.Views.DocumentTextViewBase",
			"The view contract's implementation for an editor: a host derives its text view from it instead of implementing the contract."
		),

		(
			"Nickelony.CodeKit.Documents.Views.DocumentView*",
			"The view contract: the results, outcomes and identity changes that a view exchanges with every Coordination type."
		),

		(
			"Nickelony.CodeKit.Documents.Views.DocumentViewOperationFailureCodes",
			"The failure codes of the view contract: a view reports them, and every Coordination type reports them for a view."
		),

		(
			"Nickelony.CodeKit.Documents.Document*",
			"The host-facing surface: the keys, snapshots, requests and results of the document store, which a host imports first, while the failure, file-system, reload and replacement types sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Documents.IDocument*",
			"The host-facing surface: the store and its reader, which a host imports first, while the failure, file-system, reload and replacement types sit in their own namespaces."
		),

		(
			"Nickelony.CodeKit.Editor.CodeEditor",
			"The contract of one editor, which the editing, navigation, formatting, indentation and context namespaces all read, and the name carries the package concept."
		),

		(
			"Nickelony.CodeKit.Editor.TextEditedEventArgs",
			"The payload of the text-edited event of CodeEditor, which sits beside the contract that raises it."
		),

		(
			"Nickelony.CodeKit.Editor.Wpf.TextEditorAdapter",
			"The one adapter that gives the contract of the editor package over the engine's control, and the host-facing way to reach the control."
		),

		(
			"Nickelony.CodeKit.Editor.Wpf.TextEditorExtensions",
			"The extension that gets the adapter of a control, which every host with a control calls first."
		),

		(
			"Nickelony.CodeKit.Editor.Avalonia.TextEditorAdapter",
			"The one adapter that gives the contract of the editor package over the engine's control, and the host-facing way to reach the control."
		),

		(
			"Nickelony.CodeKit.Editor.Avalonia.TextEditorExtensions",
			"The extension that gets the adapter of a control, which every host with a control calls first."
		),

		(
			"Nickelony.CodeKit.Editor.Wpf.TextAreaExtensions",
			"The hit test from a point to a text offset that hover, document links and pointer navigation all call, and no slice of the package owns it."
		),

		(
			"Nickelony.CodeKit.Editor.Avalonia.TextAreaExtensions",
			"The hit test from a point to a text offset that hover, document links and pointer navigation all call, and no slice of the package owns it."
		),

		(
			"Nickelony.CodeKit.Editor.Wpf.EditorResourceKeys",
			"The keys and the theme addresses of the whole package, which a host overrides or includes without importing a slice."
		),

		(
			"Nickelony.CodeKit.Editor.Avalonia.EditorResourceKeys",
			"The keys and the theme addresses of the whole package, which a host overrides or includes without importing a slice."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures.Wpf.LanguageFeaturesResourceKeys",
			"The keys and the theme addresses of the whole package, which a host overrides or includes without importing a slice."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures.Avalonia.LanguageFeaturesResourceKeys",
			"The keys and the theme addresses of the whole package, which a host overrides or includes without importing a slice."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures.Wpf.FeaturePopupChrome",
			"The frame that the hover and the signature help both show, which belongs to no feature slice and whose keys sit in the holder of the package."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures.Avalonia.FeaturePopupChrome",
			"The frame that the hover and the signature help both show, which belongs to no feature slice and whose keys sit in the holder of the package."
		),

		(
			"Nickelony.CodeKit.Documents.DocumentStoreOptions",
			"One value serves every component of the package that compares document identities, and the name carries the package concept."
		),

		(
			"Nickelony.Toolkit.NativeIcons.Icon*",
			"The icon model and the codecs and writers of the icon targets are the surface a build tool imports first, while the lookup of file icons and the installer sit in the Host namespace."
		),

		(
			"Nickelony.Toolkit.NativeIcons.Icns*",
			"The .icns codec is part of the surface a build tool imports first, while the lookup of file icons and the installer sit in the Host namespace."
		),

		(
			"Nickelony.Toolkit.NativeIcons.RasterImage",
			"Every icon target decodes, scales and encodes through the pixels of one image, and the name carries the package concept."
		),

		(
			"Nickelony.Toolkit.NativeIcons.PngCodec",
			"Every icon target reads and writes PNG images through it, and the name carries the package concept."
		),

		(
			"Nickelony.Toolkit.NativeIcons.Executable*",
			"The reader and the writer of the icon group of a Windows executable are part of the surface a build tool imports first."
		),

		("Nickelony.Toolkit.NativeIcons.AppBundle*", "The writer of the icon of a macOS bundle is part of the surface a build tool imports first."),

		(
			"Nickelony.Toolkit.NativeIcons.ApplicationIcon*",
			"The one-call writer of the icon of an application is the surface a build tool imports first."
		),

		(
			"Nickelony.Toolkit.DragAndDrop.Drag*",
			"The host-facing surface: the hub, the session, the payload, the options and the source policy that a host composes, while the coordinators and the facts an adapter reads sit in the Adapters namespace."
		),

		(
			"Nickelony.Toolkit.DragAndDrop.Drop*",
			"The host-facing surface: the request, decision, position and result that a policy exchanges with a target, while the coordinators and the facts an adapter reads sit in the Adapters namespace."
		),

		(
			"Nickelony.Toolkit.DragAndDrop.Transfer*",
			"The host-facing surface: the effects and the outcome of a drop, which every policy returns and every adapter hands to the system."
		),

		(
			"Nickelony.Toolkit.DragAndDrop.InputModifiers",
			"The keys held during a press or a drag, which a policy reads and a tree list takes for its selection, so the package owns the one enum."
		),

		(
			"Nickelony.Toolkit.DragAndDrop.List*",
			"The host-facing surface: the built-in policies of an items control and their options, which a host sets on a list box or a tree view."
		),

		(
			"Nickelony.Toolkit.DragAndDrop.IDragSourcePolicy",
			"The source policy a host implements once; the coordinators of the Adapters namespace reach a control through it."
		),

		(
			"Nickelony.Toolkit.DragAndDrop.IDropPolicy",
			"The target policy a host implements once; the coordinators of the Adapters namespace reach a control through it."
		)
	);

	[TestMethod]
	public void APublicTypeInTheRootNamespaceOfAPackageWithFeatureNamespacesIsListed()
	{
		List<string> violations = [];

		foreach (
			ProjectFile project in s_familyFolders
				.SelectMany(RepositoryModel.SourceProjectsUnder)
				.Where(project => !RepositoryModel.IsFlatNamespacePath(project.RelativePath))
		)
		{
			bool hasFeatureNamespaces = false;
			List<string> rootTypes = [];

			foreach (string path in project.Sources)
			{
				SyntaxNode root = RepositoryModel.Source(path).Tree([.. project.DefineConstants]).GetRoot();

				foreach (BaseNamespaceDeclarationSyntax declaration in root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
				{
					string name = declaration.Name.ToString();

					if (name.StartsWith(project.Name + ".", StringComparison.Ordinal))
						hasFeatureNamespaces = true;
					else if (name == project.Name)
						rootTypes.AddRange(PublicTypeNames(declaration));
				}
			}

			if (!hasFeatureNamespaces)
				continue;

			foreach (string type in rootTypes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
			{
				string qualified = project.Name + "." + type;

				if (!s_rootTypes.Allows(qualified))
				{
					violations.Add(
						s_rootTypes.Rejection($"{qualified} is public in the root namespace of a package with feature namespaces.", Guard)
					);
				}
			}
		}

		violations.AddRange(s_rootTypes.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Root-namespace types:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	private static IEnumerable<string> PublicTypeNames(BaseNamespaceDeclarationSyntax declaration)
	{
		foreach (MemberDeclarationSyntax member in declaration.Members)
		{
			switch (member)
			{
				case BaseTypeDeclarationSyntax type when type.Modifiers.Any(SyntaxKind.PublicKeyword):
					yield return type.Identifier.ValueText;
					break;

				case DelegateDeclarationSyntax @delegate when @delegate.Modifiers.Any(SyntaxKind.PublicKeyword):
					yield return @delegate.Identifier.ValueText;
					break;
			}
		}
	}
}
