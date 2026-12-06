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
