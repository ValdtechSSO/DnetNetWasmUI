using System;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using NetWasm.UI;

namespace Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces
{
    /// <summary>Opens Dnet dialogs. Port of Dnet.Blazor's <c>IDialogService</c>.</summary>
    public interface IDialogService
    {
        /// <summary>
        /// Opens a dialog with the given content. Dnet.Blazor takes a component <c>Type</c> and a parameter
        /// dictionary; NetWasm has no reflection, so the content is built here:
        /// <c>Open(reference =&gt; new MyForm { OnSaved = () =&gt; reference.Detach(CloseReason.Ok) }, config)</c>.
        /// </summary>
        OverlayReference Open(Func<OverlayReference, Content> content, DialogConfig dialogConfig);

        /// <summary>Closes a dialog.</summary>
        void Close(OverlayResult overlayDataResult);
    }
}

namespace Dnet.NetWasm.Components.Dialog.Infrastructure.Services
{
    using Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces;

    /// <summary>The default <see cref="IDialogService"/>: a centred, modal overlay that blocks document scroll.</summary>
    public sealed class DialogService : IDialogService
    {
        private readonly IOverlayService overlayService;

        /// <summary>Creates the service over an overlay service.</summary>
        public DialogService(IOverlayService overlayService) => this.overlayService = overlayService ?? throw new ArgumentNullException(nameof(overlayService));

        /// <inheritdoc />
        public OverlayReference Open(Func<OverlayReference, Content> content, DialogConfig dialogConfig)
        {
            if (content is null) throw new ArgumentNullException(nameof(content));
            if (dialogConfig is null) throw new ArgumentNullException(nameof(dialogConfig));

            var overlayConfig = new OverlayConfig
            {
                HasBackdrop = dialogConfig.HasBackdrop,
                HasTransparentBackdrop = dialogConfig.HasTransparentBackdrop,
                DisableBackdropClick = dialogConfig.DisableBackdropClick,
                CloseOnEscape = dialogConfig.CloseOnEscape,
                ScrollStrategy = OverlayScrollStrategy.Block,
                Role = "dialog",
                AriaModal = true,
                TrapFocus = dialogConfig.TrapFocus,
                RestoreFocus = dialogConfig.RestoreFocus,
                InitialFocusSelector = dialogConfig.InitialFocusSelector,
                Width = dialogConfig.Width,
                Height = dialogConfig.Height,
                MaxHeight = dialogConfig.MaxHeight,
                MaxWidth = dialogConfig.MaxWidth,
                PanelClass = dialogConfig.PanelClass,
                PanelStyle = dialogConfig.PanelStyle,
                ThemeScope = dialogConfig.ThemeScope,
                GlobalPositionStrategy = new GlobalPositionStrategyBuilder().CenterVertically("").CenterHorizontally(""),
                ComponentType = ComponentType.Dialog,
            };

            var reference = overlayService.Attach(r => new DnetDialog
            {
                Reference = r,
                Title = dialogConfig.Title ?? string.Empty,
                DialogClass = dialogConfig.DialogClass ?? string.Empty,
                TextLocalizer = dialogConfig.TextLocalizer,
                LocalizedTitleKey = dialogConfig.LocalizedTitleKey,
                ChildContent = new Slot(() => content(r)),
            }, overlayConfig);
            dialogConfig.OverlayReferenceId = reference.GetOverlayReferenceId();
            return reference;
        }

        /// <inheritdoc />
        public void Close(OverlayResult overlayDataResult) => overlayService.Detach(overlayDataResult);
    }
}

namespace Dnet.NetWasm.Components.Dialog
{
    using Dnet.NetWasm.Infrastructure;
    using Dnet.NetWasm.Localization;
    using static global::NetWasm.UI.Html;

    /// <summary>The Dnet dialog frame: title, close icon and content. Port of Dnet.Blazor's <c>DnetDialog</c>.</summary>
    public sealed class DnetDialog : Component
    {
        /// <summary>The overlay that hosts the dialog.</summary>
        public OverlayReference? Reference { get; set; }

        /// <summary>The title.</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>Extra classes for the container.</summary>
        public string DialogClass { get; set; } = string.Empty;

        /// <summary>Translates the title with the app's own catalog.</summary>
        public Func<string, string>? TextLocalizer { get; set; }

        internal string? LocalizedTitleKey { get; set; }

        /// <summary>The dialog content.</summary>
        public Slot? ChildContent { get; set; }

        /// <summary>Closes the dialog (the close icon does this).</summary>
        public void CloseDialog() => Reference?.Detach(CloseReason.Cancel);

        /// <inheritdoc />
        protected override Node Build()
        {
            var localizer = DnetLocalization.Resolve();
            return Div(Class(DnetClasses.Join("dnet-dialog-container", string.IsNullOrEmpty(DialogClass) ? null : DialogClass)),
                Div(Class("dnet-dialog-header"),
                    H1(Class("dnet-dialog-title"), Text(() => LocalizedTitleKey is null ? TextLocalizer?.Invoke(Title) ?? Title : localizer[LocalizedTitleKey])),
                    Span(OnClick(CloseDialog), Class("dnet-dialog-icon-wrapper"),
                        Span(Class("dnet-dialog-icon dnet-dialog-close-icon"), Attr("unselectable", "on")))),
                Div(Class("dnet-dialog-content"), ChildContent is null ? Spread() : ChildContent));
        }
    }
}
