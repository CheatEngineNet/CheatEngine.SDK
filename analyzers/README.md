# SDK diagnostics

Look up a warning or error by its `CESDK` identifier in the [diagnostic index](docs/README.md).
Each page explains what triggered the diagnostic, shows a fix and describes when suppression is safe.

## Contributing a rule

1. Implement the diagnostic in [CheatEngine.SDK.Analyzers](../src/CheatEngine.SDK.Analyzers/).
   Put automated fixes in [CheatEngine.SDK.Analyzers.CodeFixes](../src/CheatEngine.SDK.Analyzers.CodeFixes/).
2. Cover the diagnostic and its fix in the [analyzer tests](../tests/CheatEngine.SDK.Analyzers.Tests/).
3. Add a page under `docs/` named after the diagnostic ID and link it from the index.
   Keep existing URLs stable. Installed SDK versions open these pages directly from compiler messages.
