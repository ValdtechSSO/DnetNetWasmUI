using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.Form
{
    /// <summary>
    /// What Dnet's inputs add to a NetWasm.UI <see cref="Field{T}"/>: asynchronous validators with their
    /// pending/faulted state (the counterpart of .NET 11's <c>EditContext.RegisterAsyncFieldValidator</c>,
    /// <c>IsValidationPending</c> and <c>IsValidationFaulted</c>), and the "field changed" notification that
    /// starts them. Dnet inputs call <see cref="NotifyFieldChanged"/> when the user changes the value; call it
    /// yourself after changing a field from code if its asynchronous checks should run (Blazor's
    /// <c>NotifyFieldChanged</c>).
    /// </summary>
    /// <remarks>
    /// A check gets a <see cref="CancellationToken"/> that is cancelled when the field changes again; the answer
    /// of a check that is no longer the latest, or that finishes after the value changed, is ignored. The message
    /// a check returns is set with <see cref="FormField.SetError"/>, so it shows until the value changes. A check
    /// that throws leaves the field without that error and in the <see cref="FieldValidationState.Faulted"/>
    /// state. Client checks never replace the server's own validation.
    /// </remarks>
    public static class DnetFieldValidation
    {
        private static readonly ConditionalWeakTable<FormField, FieldState> States = new();

        /// <summary>
        /// Registers an asynchronous check for <paramref name="field"/>. It runs after every
        /// <see cref="NotifyFieldChanged"/> for the field, and from <see cref="ValidateAsync(global::NetWasm.UI.Forms.Form)"/>.
        /// Returns an object whose disposal removes the check.
        /// </summary>
        public static IDisposable AddAsync<T>(Field<T> field, Func<T, CancellationToken, Task<string?>> check)
        {
            if (field is null) throw new ArgumentNullException(nameof(field));
            if (check is null) throw new ArgumentNullException(nameof(check));
            var state = StateOf(field);
            var registration = new AsyncCheck<T>(field, state, check);
            state.Checks.Add(registration);
            return registration;
        }

        /// <summary>The state of the field's asynchronous checks. Tracked.</summary>
        public static FieldValidationState GetState(FormField field) =>
            field is null ? throw new ArgumentNullException(nameof(field)) : StateOf(field).State.Value;

        /// <summary>True while an asynchronous check of the field runs. Tracked.</summary>
        public static bool IsValidationPending(FormField field) => GetState(field) == FieldValidationState.Pending;

        /// <summary>True when the last asynchronous check of the field threw. Tracked.</summary>
        public static bool IsValidationFaulted(FormField field) => GetState(field) == FieldValidationState.Faulted;

        /// <summary>Starts the field's asynchronous checks for its current value (cancelling running ones).</summary>
        public static void NotifyFieldChanged(FormField field)
        {
            if (field is null) throw new ArgumentNullException(nameof(field));
            if (!States.TryGetValue(field, out var state)) return;
            foreach (var check in state.Checks.ToArray()) _ = check.RunAsync();
        }

        /// <summary>
        /// Runs every asynchronous check of the form's fields for their current values and waits for them.
        /// Returns <see cref="global::NetWasm.UI.Forms.Form.IsValid"/> afterwards.
        /// </summary>
        public static async Task<bool> ValidateAsync(global::NetWasm.UI.Forms.Form form)
        {
            if (form is null) throw new ArgumentNullException(nameof(form));
            var running = new List<Task>();
            foreach (var field in form.Fields)
            {
                if (!States.TryGetValue(field, out var state)) continue;
                foreach (var check in state.Checks.ToArray()) running.Add(check.RunAsync());
            }

            await Task.WhenAll(running).ConfigureAwait(true);
            return form.IsValid;
        }

        private static FieldState StateOf(FormField field) => States.GetValue(field, _ => new FieldState());

        private sealed class FieldState
        {
            internal readonly Signal<FieldValidationState> State = new(FieldValidationState.None);
            internal readonly List<IAsyncCheck> Checks = new();
            internal int Running;
            internal bool LastFaulted;

            internal void Update()
            {
                var next = Running > 0 ? FieldValidationState.Pending : LastFaulted ? FieldValidationState.Faulted : FieldValidationState.None;
                Scheduler.Batch(() => State.Value = next);
            }
        }

        private interface IAsyncCheck
        {
            Task RunAsync();
        }

        private sealed class AsyncCheck<T> : IAsyncCheck, IDisposable
        {
            private readonly Field<T> field;
            private readonly FieldState state;
            private readonly Func<T, CancellationToken, Task<string?>> check;
            private CancellationTokenSource? current;
            private bool disposed;

            internal AsyncCheck(Field<T> field, FieldState state, Func<T, CancellationToken, Task<string?>> check)
            {
                this.field = field;
                this.state = state;
                this.check = check;
            }

            public async Task RunAsync()
            {
                if (disposed) return;
                var previous = current;
                if (previous is not null)
                {
                    previous.Cancel();
                    state.Running--;
                }

                var mine = new CancellationTokenSource();
                current = mine;
                var value = field.Peek();
                state.Running++;
                state.LastFaulted = false;
                state.Update();
                string? message = null;
                var faulted = false;
                try
                {
                    try
                    {
                        message = await check(value, mine.Token).ConfigureAwait(true);
                    }
                    catch (OperationCanceledException) when (mine.IsCancellationRequested)
                    {
                        return;   // superseded by a newer check, which owns the counters now
                    }
                    catch (Exception)
                    {
                        faulted = true;
                    }

                    if (!ReferenceEquals(current, mine) || disposed) return;
                    current = null;
                    state.Running--;
                    var stale = !EqualityComparer<T>.Default.Equals(field.Peek(), value);
                    Scheduler.Batch(() =>
                    {
                        if (faulted) state.LastFaulted = true;
                        else if (!stale) field.SetError(message);
                        state.Update();
                    });
                }
                finally
                {
                    mine.Dispose();
                }
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                state.Checks.Remove(this);
                if (current is not null)
                {
                    current.Cancel();
                    current = null;
                    state.Running--;
                    state.Update();
                }
            }
        }
    }
}
