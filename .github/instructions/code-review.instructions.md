---
applyTo: "**"
excludeAgent: "coding-agent"
---

# Code review instructions

## Caliburn.Micro (C# and XAML)

When a pull request changes C# or XAML under `src/PoeLurker.UI`, load and apply the skill at `.github/skills/caliburn-micro-wpf/SKILL.md`. Flag violations of its conventions. Key rules:

- Name elements with `x:Name` matching ViewModel members instead of `{Binding}`, `Click=` handlers, or code-behind. Use explicit bindings or `cal:Message.Attach` only when a convention does not apply.
- Keep the `XxxViewModel` (`ViewModels`) / `XxxView` (`Views`) pairing. Views have no code-behind beyond `InitializeComponent` unless behavior genuinely needs a `Window` or native WPF event.
- Enable actions with `CanXxx` guards, and call `NotifyOfPropertyChange(() => CanXxx)` when their inputs change.
- Raise property changes with `Set(ref field, value)` or `NotifyOfPropertyChange`.
- Keep ViewModels free of View/UI types. Use `IViewAware` only when the ViewModel needs its window.
- When a View changes, remove ViewModel members, guards, and notifications that nothing uses anymore.
- Unsubscribe in `OnDeactivateAsync` what was subscribed in `OnActivatedAsync`.
- Show windows through `IWindowManager`. Register new services and container-resolved ViewModels in `AppBootstrapper.Configure` with a lifetime matching similar entries.

## .editorconfig (C#)

Read the repository's `.editorconfig` and flag style and naming deviations from it. Key rules:

- File-scoped namespaces; `using` directives outside the namespace; namespace matches the folder.
- Braces on control blocks; simple `using` statements.
- `var` is preferred, including for built-in types.
- Expression bodies for properties, indexers, accessors, and lambdas; block bodies for methods, constructors, operators, and local functions.
- No primary constructors.
- PascalCase for types, properties, events, and methods; interfaces start with `I`.
- Prefer collection expressions, object and collection initializers, `??`, `?.`, `is null`, compound assignment, inlined `out` variables, deconstruction, and `System.Threading.Lock`.
- Operators go at the beginning of the line when wrapping.
- 4-space indentation and CRLF line endings.
- IDE0058, IDE0065, IDE0008, IDE0040, and IDE0057 are disabled. Don't flag them.
