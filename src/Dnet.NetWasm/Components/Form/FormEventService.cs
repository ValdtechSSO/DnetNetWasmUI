using System;

namespace Dnet.NetWasm.Components.Form
{
    /// <summary>
    /// The channel between a <see cref="DnetFormField"/> and the input inside it: the input reports its value,
    /// focus, error, disabled state, character count and asynchronous validation state; the field asks it to
    /// clear and reports clicks on its suffix. Same members as Dnet.Blazor's <c>IFormEventService</c>; each form
    /// field creates its own instance (Dnet.Blazor registers it as transient) and provides it to its content.
    /// </summary>
    public interface IFormEventService
    {
        /// <summary>The input has (or no longer has) a validation error the field should show.</summary>
        event Action<bool>? OnError;
        /// <summary>The label should be raised (focus, or a value).</summary>
        event Action<bool>? OnFocus;
        /// <summary>The value the field shows, as text.</summary>
        event Action<string?>? OnCurrentValue;
        /// <summary>The field's clear button was pressed.</summary>
        event Action? OnClearContent;
        /// <summary>A combined event (kept for compatibility).</summary>
        event Action<FormEventData>? OnFormEventRaised;
        /// <summary>The field's suffix was clicked.</summary>
        event Action? OnSufixContentClicked;
        /// <summary>The input was disabled or enabled.</summary>
        event Action<bool>? OnDisabled;
        /// <summary>Character count and maximum (text areas).</summary>
        event Action<Tuple<int, int>>? OnCharCount;
        /// <summary>An asynchronous validator started or stopped checking the field, or could not check it.</summary>
        event Action<FieldValidationState>? OnValidationState;

        /// <summary>Raises <see cref="OnError"/>.</summary>
        void RaiseError(bool hasError);
        /// <summary>Raises <see cref="OnFocus"/>.</summary>
        void RaiseFocus(bool hasFocus);
        /// <summary>Raises <see cref="OnCurrentValue"/>.</summary>
        void RaiseCurrentValue(string? currentValue);
        /// <summary>Raises <see cref="OnClearContent"/>.</summary>
        void RaiseClearContent();
        /// <summary>Raises <see cref="OnFormEventRaised"/>.</summary>
        void FormRaiseEvent(string error, bool hasFocus, object currentValue);
        /// <summary>Raises <see cref="OnSufixContentClicked"/>.</summary>
        void RaiseSufixContentClicked();
        /// <summary>Raises <see cref="OnDisabled"/>.</summary>
        void RaiseDisabledEvent(bool isDisabled);
        /// <summary>Raises <see cref="OnCharCount"/>.</summary>
        void RaiseCharCountEvent(Tuple<int, int> countData);
        /// <summary>Raises <see cref="OnValidationState"/>.</summary>
        void RaiseValidationState(FieldValidationState state);
    }

    /// <summary>The default <see cref="IFormEventService"/>.</summary>
    public class FormEventService : IFormEventService
    {
        /// <inheritdoc />
        public event Action<bool>? OnError;
        /// <inheritdoc />
        public event Action<bool>? OnFocus;
        /// <inheritdoc />
        public event Action<string?>? OnCurrentValue;
        /// <inheritdoc />
        public event Action? OnClearContent;
        /// <inheritdoc />
        public event Action<FormEventData>? OnFormEventRaised;
        /// <inheritdoc />
        public event Action? OnSufixContentClicked;
        /// <inheritdoc />
        public event Action<bool>? OnDisabled;
        /// <inheritdoc />
        public event Action<Tuple<int, int>>? OnCharCount;
        /// <inheritdoc />
        public event Action<FieldValidationState>? OnValidationState;

        /// <inheritdoc />
        public void RaiseError(bool hasError) => OnError?.Invoke(hasError);
        /// <inheritdoc />
        public void RaiseFocus(bool hasFocus) => OnFocus?.Invoke(hasFocus);
        /// <inheritdoc />
        public void RaiseCurrentValue(string? currentValue) => OnCurrentValue?.Invoke(currentValue);
        /// <inheritdoc />
        public void RaiseClearContent() => OnClearContent?.Invoke();
        /// <inheritdoc />
        public void FormRaiseEvent(string error, bool hasFocus, object currentValue) => OnFormEventRaised?.Invoke(new FormEventData(error, hasFocus, currentValue));
        /// <inheritdoc />
        public void RaiseSufixContentClicked() => OnSufixContentClicked?.Invoke();
        /// <inheritdoc />
        public void RaiseDisabledEvent(bool isDisabled) => OnDisabled?.Invoke(isDisabled);
        /// <inheritdoc />
        public void RaiseValidationState(FieldValidationState state) => OnValidationState?.Invoke(state);
        /// <inheritdoc />
        public void RaiseCharCountEvent(Tuple<int, int> countData) => OnCharCount?.Invoke(countData);
    }

    /// <summary>Payload of <see cref="IFormEventService.OnFormEventRaised"/>.</summary>
    public class FormEventData
    {
        /// <summary>Creates the payload.</summary>
        public FormEventData(string error, bool hasFocus, object currentValue)
        {
            Error = error;
            HasFocus = hasFocus;
            CurrentValue = currentValue;
        }

        /// <summary>The error text.</summary>
        public string Error { get; set; }
        /// <summary>Whether the input has the focus.</summary>
        public bool HasFocus { get; set; }
        /// <summary>The current value.</summary>
        public object CurrentValue { get; set; }
    }
}
