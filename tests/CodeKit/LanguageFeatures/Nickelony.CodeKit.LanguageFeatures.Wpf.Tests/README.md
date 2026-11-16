# Nickelony.CodeKit.LanguageFeatures.Wpf.Tests

The test suite for `Nickelony.CodeKit.LanguageFeatures.Wpf`. It covers only the binding and controller
behavior of the package, not the neutral `Nickelony.CodeKit.Editor` or `Nickelony.CodeKit.LanguageFeatures`
behavior. It runs its UI tests on an STA thread: each UI test class carries `[STATestClass]`, and the classes
that render or show real content also carry `[TestCategory(TestCategories.InteractiveWindow)]`.

The suite spans the completion, code-action, hover, signature-help, definition-navigation, semantic-token, and
diagnostics-glue surfaces. Many of the scenarios are compiled from the shared
`tests/CodeKit/Shared/Editor.LanguageFeatures.Tests` tree; the binding-local files cover the engine-specific
pieces (the completion popup interop, the routed pointer plumbing, and the tooltip path).

See `docs/EditorBindingGuide.md` section 4 for the intentional per-binding pieces, and
`docs/EditorSharingPerBindingGuide.md` section 4 for the files that stay forked.

A `Repository` guard test checks that the suite includes the shared
`tests/CodeKit/Shared/Editor.LanguageFeatures.Tests` tree with one wildcard, so a dropped include fails the
guard instead of silently removing coverage.

## Inconclusive coverage

On a headless session, the tests that show WPF content in a window report inconclusive instead of failing;
the policy is in the
[test-support README](https://github.com/Nickelony/Toolkit/blob/main/tests/TestSupport/README.md).
