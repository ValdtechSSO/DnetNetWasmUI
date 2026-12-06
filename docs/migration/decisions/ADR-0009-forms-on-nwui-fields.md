# ADR-0009: Dnet inputs bind to NetWasm.UI fields with Dnet.Blazor's validation semantics

- **Status:** accepted (2026-12-06)

## Context

Dnet.Blazor's form controls (`DnetFormField`, `DnetInputText`, `DnetInputTextArea`, `DnetInputNumber<T>`,
`DnetInputDate<T>`, and later Select, Autocomplete and the pickers) sit on Blazor's `EditContext`:

- `ValueExpression` and `FieldIdentifier`, built from expression trees;
- `DataAnnotationsValidator`, which uses reflection;
- `IsModified` and `NotifyFieldChanged`;
- validation message stores;
- `FieldCssClass`;
- .NET 11's asynchronous field validators (`RegisterAsyncFieldValidator`, `IsValidationPending`,
  `IsValidationFaulted`), which Dnet 6.1 surfaces as a pending spinner and a "could not check" status.

NetWasm.UI 0.19 has none of these. Its `NetWasm.UI.Forms` offers:

- `Form`, with submit, `SubmitAttempted` and `Reset`;
- `Field<T>`, with a reactive value, synchronous `Validator<T>` delegates, `Touched`, `Dirty`, `Error`,
  `ShowError` and `SetError` for external messages;
- `Validators` (Required, Email, …).

## Decision

1. **Binding.** Every Dnet input supports two modes.
   - With a NetWasm.UI `Field<T>` (the `Field` property), it takes part in form validation.
   - Without one, it works standalone: `Value` (`Signal<T>`), `DefaultValue` and `ValueChanged`, the
     convention of the other ported controls.
   - `ValueChanged` fires once per change the user makes, never for values written from code.
2. **"Modified" is `Touched`, set on user change.**
   - A change the user makes marks the field touched, as Blazor's `NotifyFieldChanged` marks it modified.
     Blur does not mark it, so a field the user only tabs through stays untouched.
   - `Field.Reset()` and `Form.Reset()` clear it, which corresponds to a new `EditContext`.
   - Values written from code mark nothing. That matches Dnet.Blazor, which is tested by
     `InputFormFieldSyncTests` there and by `FormTests` here.
3. **Validation display follows Dnet.Blazor.**
   - Blazor validates a field only after it changes or the form validates, so before that there are no
     messages. NetWasm.UI's `ShowError` (touched, or submit attempted) is that moment.
   - The input class is `modified valid|invalid` or `valid|invalid` from `Touched` and `ShowError`.
     `aria-invalid="true"` is set while `ShowError` is true.
   - The form field shows `ErrorContent` only while the field has an error and the user changed it
     (`hasErrors && IsModified` in Dnet.Blazor). After a submit, untouched invalid fields get the
     `invalid` class and `aria-invalid`, but no message in the field, as in Dnet.Blazor.
4. **Parsing errors.**
   - Number and date inputs keep the rejected text, report the localized message with
     `Field.SetError` and mark the field touched.
   - The message names the field with `DisplayName`, or with the surrounding form field's label. Blazor
     uses the model's display name or property name, which need reflection.
   - The message is retranslated when the library's culture changes.
5. **Rules are explicit.** `DnetValidators` gives the DataAnnotations rules the Dnet models use, with
   their default messages: Required, Range, RegularExpression, EmailAddress and StringLength. They are
   listed on each field, because attributes cannot be read without reflection.
   `RegularExpression` uses `Regex`, so only apps that call it pay for it.
6. **Asynchronous checks** (`DnetFieldValidation.AddAsync`).
   - They run after each user change (`NotifyFieldChanged`) and from `ValidateAsync(form)`.
   - Each run gets a cancellation token that is cancelled by the next change.
   - Stale answers are ignored. That covers answers from a check that is no longer the latest, and
     answers that arrive after the value changed.
   - An answer is applied with `SetError`, so it lasts until the value changes.
   - A check that throws leaves the field in `Faulted` without an error.
   - The state is reactive (`GetState`): inputs set `aria-busy`, and the form field shows the pending
     indicator and "Comprobando…", or the faulted status. Client checks never replace server validation.
7. **Form field channel.** The form field to input channel keeps Dnet.Blazor's
   `IFormEventService`/`FormEventService`.
   - Each form field creates one and provides it through a context; Blazor cascades it.
   - Select, Autocomplete and the pickers will report through it the same way.

## Consequences

- Forms are written NetWasm.UI's way, with fields and validators instead of a model with attributes.
  The migration guide maps each DataAnnotations attribute to a `DnetValidators` rule.
- Dnet inputs do not register with `Form.Submit`'s "focus the first invalid field". NetWasm.UI only
  exposes that through `FieldAttributes`, which also sets the field's own `id` and blur-touched
  semantics. Blazor's `EditForm` does not move focus on an invalid submit either.
- Attributes the caller passes are applied before the component's own (B-03). A caller cannot keep
  its own `aria-invalid`/`aria-busy` against the component's: Dnet.Blazor leaves them alone; the port
  manages them.
- `DateOnly`/`TimeOnly` are not available to the `netstandard2.1` library. `DnetInputDate` supports
  `DateTime` and `DateTimeOffset` (nullable or not) until a .NET target is added.
