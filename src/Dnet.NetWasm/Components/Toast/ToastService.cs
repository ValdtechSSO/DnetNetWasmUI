using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using NetWasm.UI;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces
{
    /// <summary>Shows Dnet toasts. Port of Dnet.Blazor's <c>IToastService</c>.</summary>
    public interface IToastService
    {
        /// <summary>
        /// Shows a toast in the stack for its position and theme. Custom content replaces the text; Dnet.Blazor
        /// takes a component <c>Type</c>, parameters or a <c>RenderFragment</c>, here it is built from the stack's
        /// overlay reference.
        /// </summary>
        void Show(ToastConfig toastConfig, Func<OverlayReference, Content>? content = null);

        /// <summary>Closes a stack.</summary>
        void Close(OverlayResult overlayDataResult);
    }
}

namespace Dnet.NetWasm.Components.Toast.Infrastructure.Models
{
    internal sealed class ToastEntry
    {
        internal int Id { get; set; }
        internal string? Title { get; set; }
        internal string? Text { get; set; }
        internal Func<string, string>? TextLocalizer { get; set; }
        internal ToastType ToastType { get; set; }
        internal string? TypeIconClass { get; set; }
        internal string? CloseIconClass { get; set; }
        internal string? ToastTypeColor { get; set; }
        internal string? ToastClass { get; set; }
        internal int? DurationMilliseconds { get; set; }
        internal IReadOnlyList<ToastAction> Actions { get; set; } = Array.Empty<ToastAction>();
        internal ToastStrings? Strings { get; set; }
        internal Func<OverlayReference, Content>? Content { get; set; }
    }

    internal sealed class ToastStackState
    {
        internal ToastStackState(ToastPostion position, string? themeScope, ToastConfig layout)
        {
            Position = position;
            ThemeScope = themeScope;
            LayoutConfig = layout;
            MaxVisible = Math.Max(1, layout.MaxVisible);
        }

        internal ToastPostion Position { get; }
        internal string? ThemeScope { get; }
        internal ToastConfig LayoutConfig { get; }
        internal int MaxVisible { get; }
        internal Signal<IReadOnlyList<ToastEntry>> Visible { get; } = new(Array.Empty<ToastEntry>());
        internal Queue<ToastEntry> Pending { get; } = new();
        internal int OverlayReferenceId { get; set; }
    }
}

namespace Dnet.NetWasm.Components.Toast.Infrastructure.Services
{
    using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;

    /// <summary>
    /// The default <see cref="IToastService"/>: one overlay per position and theme, at most
    /// <see cref="ToastConfig.MaxVisible"/> toasts visible, the rest queued.
    /// </summary>
    public sealed class ToastService : IToastService
    {
        private readonly IOverlayService overlayService;
        private readonly List<ToastStackState> stacks = new();
        private int nextId;

        /// <summary>Creates the service over an overlay service.</summary>
        public ToastService(IOverlayService overlayService) => this.overlayService = overlayService ?? throw new ArgumentNullException(nameof(overlayService));

        /// <inheritdoc />
        public void Show(ToastConfig toastConfig, Func<OverlayReference, Content>? content = null)
        {
            if (toastConfig is null) throw new ArgumentNullException(nameof(toastConfig));
            var entry = CreateEntry(toastConfig, content);
            var state = Find(toastConfig.ToastPostion, toastConfig.ThemeScope);
            var attach = state is null;
            state ??= new ToastStackState(toastConfig.ToastPostion, toastConfig.ThemeScope, toastConfig);
            if (attach) stacks.Add(state);

            var visible = state.Visible.Peek();
            if (visible.Count < state.MaxVisible) state.Visible.Value = new List<ToastEntry>(visible) { entry };
            else state.Pending.Enqueue(entry);

            if (attach) AttachStack(state);
        }

        /// <inheritdoc />
        public void Close(OverlayResult overlayDataResult)
        {
            if (overlayDataResult is null) throw new ArgumentNullException(nameof(overlayDataResult));
            stacks.RemoveAll(s => s.OverlayReferenceId == overlayDataResult.OverlayReferenceId);
            overlayService.Detach(overlayDataResult);
        }

        internal void CompleteClose(ToastStackState state, int entryId)
        {
            var visible = new List<ToastEntry>(state.Visible.Peek());
            if (visible.RemoveAll(e => e.Id == entryId) == 0) return;
            if (state.Pending.Count > 0) visible.Add(state.Pending.Dequeue());
            state.Visible.Value = visible;
            if (visible.Count == 0 && state.Pending.Count == 0)
            {
                stacks.Remove(state);
                overlayService.Detach(new OverlayResult { OverlayReferenceId = state.OverlayReferenceId });
            }
        }

        private ToastStackState? Find(ToastPostion position, string? theme)
        {
            foreach (var s in stacks) if (s.Position == position && s.ThemeScope == theme) return s;
            return null;
        }

        private void AttachStack(ToastStackState state)
        {
            var config = state.LayoutConfig;
            var overlayConfig = new OverlayConfig
            {
                HasBackdrop = config.HasBackdrop,
                HasTransparentBackdrop = config.HasTransparentBackdrop,
                BackdropClass = config.BackdropClass,
                Width = "auto",
                Height = config.Height > 0 ? config.Height.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px" : "auto",
                MaxWidth = "100vw",
                MaxHeight = "100dvh",
                PanelClass = config.PanelClass,
                PanelStyle = config.PanelStyle,
                ThemeScope = config.ThemeScope,
                GlobalPositionStrategy = BuildPositionStrategy(config),
                RestoreFocus = false,
                ComponentType = ComponentType.Toast,
            };
            var reference = overlayService.Attach(r => new DnetToastStack { Service = this, State = state, Width = config.Width, Reference = r }, overlayConfig);
            state.OverlayReferenceId = reference.GetOverlayReferenceId();
            reference.Detached += _ => stacks.Remove(state);
        }

        private ToastEntry CreateEntry(ToastConfig config, Func<OverlayReference, Content>? content)
        {
            var actions = new List<ToastAction>();
            if (config.Actions is not null)
            {
                foreach (var a in config.Actions)
                {
                    if (actions.Count == 2) break;
                    if (!string.IsNullOrWhiteSpace(a.Label)) actions.Add(a);
                }
            }

            return new ToastEntry
            {
                Id = ++nextId,
                Title = config.Title,
                Text = config.Text,
                TextLocalizer = config.TextLocalizer,
                ToastType = config.ToastType,
                TypeIconClass = config.ToastTypeIconClass,
                CloseIconClass = config.ToastCloseIconClass,
                ToastTypeColor = config.ToastTypeColor,
                ToastClass = config.ToastClass,
                DurationMilliseconds = config.GetDurationMilliseconds(),
                Actions = actions,
                Strings = config.Strings,
                Content = content,
            };
        }

        internal static GlobalPositionStrategyBuilder BuildPositionStrategy(ToastConfig config)
        {
            var strategy = new GlobalPositionStrategyBuilder();
            string Px(int? value) => Math.Max(0, value.GetValueOrDefault()).ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
            switch (config.ToastPostion)
            {
                case ToastPostion.BottomCenter: strategy.Bottom(Px(config.OffsetBottom)); strategy.CenterHorizontally(""); break;
                case ToastPostion.BottomLeft: strategy.Bottom(Px(config.OffsetBottom)); strategy.Left(Px(config.OffsetLeft)); break;
                case ToastPostion.TopCenter: strategy.Top(Px(config.OffsetTop)); strategy.CenterHorizontally(""); break;
                case ToastPostion.TopRight: strategy.Top(Px(config.OffsetTop)); strategy.Right(Px(config.OffsetRight)); break;
                case ToastPostion.TopLeft: strategy.Top(Px(config.OffsetTop)); strategy.Left(Px(config.OffsetLeft)); break;
                case ToastPostion.LeftCenter: strategy.Left(Px(config.OffsetLeft)); strategy.CenterVertically(""); break;
                case ToastPostion.RightCenter: strategy.Right(Px(config.OffsetRight)); strategy.CenterVertically(""); break;
                default: strategy.Bottom(Px(config.OffsetBottom)); strategy.Right(Px(config.OffsetRight)); break;
            }

            return strategy;
        }
    }
}
