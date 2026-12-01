---
name: caliburn-micro-wpf
description: Use when creating, modifying, or cleaning up WPF Views and related ViewModels, bindings, actions, or service registration with Caliburn.Micro. Applies Caliburn.Micro naming and binding conventions (including view-driven ViewModel cleanup) instead of manual bindings or code-behind.
---

# Caliburn.Micro WPF Conventions

## Rules for the assistant
1. Prefer conventions: name elements with `x:Name` matching ViewModel members instead of writing `{Binding}`, `Click=` handlers, or code-behind.
2. Respect the `XxxViewModel` / `XxxView` pairing in `src/PoeLurker.UI/ViewModels` and `src/PoeLurker.UI/Views`.
3. Prefer a `CanXxx` guard for enabling actions. Bind `IsEnabled` explicitly only for state that is not an action guard.
4. Add explicit bindings or `cal:Message.Attach` only when a convention does not apply; explicit bindings are never overwritten.
5. When a View is not found, the "{type} not found." text shows the expected name; fix the naming or namespace.
6. Keep ViewModels free of View/UI types; use `IViewAware` only when the ViewModel genuinely needs its window (as overlays deriving from `PoeOverlayBase` do).
7. When a View changes, remove ViewModel members, guards, and notifications that no View or caller uses anymore.

## View / ViewModel resolution
- `ViewModels.XxxViewModel` resolves to `Views.XxxView`; the locator removes "Model" from the full type name.
- Views need no code-behind beyond `InitializeComponent`. Keep code-behind for behavior that genuinely requires a `Window` or native WPF event.
- If a ViewModel implements `IViewAware`, its cached view is reused.

## Action conventions
- Element `x:Name` equal to a ViewModel method name calls that method on the element's default event (Button -> Click, TextBox -> TextChanged, Selector -> SelectionChanged). `Task`-returning methods are supported.
  ```xml
  <Button x:Name="Save" Content="Save" />
  ```
- Method parameters bind by name from other elements: `Login(string username, string password)` reads elements named `Username` and `Password`.
- Guards: a `CanSave` property (or `bool CanSave(...)` method) enables/disables the control. Call `NotifyOfPropertyChange(() => CanSave)` when its inputs change.
- Explicit syntax for other events or arguments: `cal:Message.Attach="[Event MouseUp] = [Action Open($dataContext)]"`. Special values: `$eventArgs`, `$dataContext`, `$source`, `$view`, `$executionContext`, `$this`.

## Property binding conventions
- Element `x:Name` equal to a ViewModel property name binds the element's default property: `TextBox` -> `Text`, `TextBlock` -> `Text`, `ContentControl`/`Label` -> `Content`, `CheckBox`/`ToggleButton` -> `IsChecked`, `Slider`/`ProgressBar` -> `Value`, `ItemsControl`/`ListBox`/`ComboBox` -> `ItemsSource`, `Image` -> `Source`, `Expander` -> `IsExpanded`.
- Deep paths use underscores: `x:Name="Customer_FirstName"` binds `Customer.FirstName`.
- A `bool` bound to `Visibility` by convention is converted with `BooleanToVisibilityConverter`.
- `ItemsControl` without `ItemTemplate`, `DisplayMemberPath`, or `ItemTemplateSelector` renders each item ViewModel through its View.
- Selectors named `Items` also bind `SelectedItem` to `ActiveItem`, `SelectedItem`, or `CurrentItem` (first found).
- `ContentControl` without a template binds `cal:View.Model`, so `<ContentControl x:Name="ActiveItem" />` renders the ViewModel through its View.

## Screens and composition
- Derive from `Screen` for activated ViewModels, `PropertyChangedBase` for plain models, and `Conductor<T>` for hosts.
- Use `Set(ref field, value)` or `NotifyOfPropertyChange(() => Prop)` for property changes.
- Compose with `<ContentControl x:Name="SomeVm" />` or `cal:View.Model="{Binding SomeVm}"`.
- Show windows through `IWindowManager` (`ShowWindowAsync`).
- Unsubscribe events in `OnDeactivateAsync` when subscribing in `OnActivatedAsync`.

## Registration
`src/PoeLurker.UI/AppBootstrapper.cs` configures a `SimpleContainer` in `Configure` (`Singleton` / `PerRequest`) and starts with `DisplayRootViewForAsync<ShellViewModel>()`. Register new services or ViewModels resolved from the container there, matching the lifetime of similar entries.

Reference: https://caliburnmicro.com/documentation/conventions
