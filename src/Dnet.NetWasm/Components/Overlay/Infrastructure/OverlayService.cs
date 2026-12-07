using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using NetWasm.UI;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.Overlay.Infrastructure.Models
{
    /// <summary>
    /// A handle to an attached overlay: close it, ask it to reposition or resize, and observe its closing.
    /// Port of Dnet.Blazor's <c>OverlayReference</c>.
    /// </summary>
    public sealed class OverlayReference : IDisposable
    {
        private readonly Action<OverlayResult>? detach;
        private readonly Action<int>? requestPositionUpdate;
        private readonly Action<int>? requestConfigurationUpdate;

        /// <summary>Creates a detached reference (for tests and compatibility).</summary>
        public OverlayReference(int overlayReferenceId) => OverlayReferenceId = overlayReferenceId;

        internal OverlayReference(int id, OverlayConfig config, Action<OverlayResult> detach, Action<int> requestPositionUpdate, Action<int> requestConfigurationUpdate)
            : this(id)
        {
            Config = config;
            this.detach = detach;
            this.requestPositionUpdate = requestPositionUpdate;
            this.requestConfigurationUpdate = requestConfigurationUpdate;
        }

        /// <summary>Raised once when the overlay closes, with its result.</summary>
        public event Action<OverlayResult>? Close;

        /// <summary>Raised when the overlay is attached.</summary>
        public event Action? Attached;

        /// <summary>Raised after <see cref="Close"/>.</summary>
        public event Action<OverlayResult>? Detached;

        internal int OverlayReferenceId { get; }

        /// <summary>Whether the overlay is open.</summary>
        public bool IsAttached { get; private set; }

        /// <summary>The overlay's configuration.</summary>
        public OverlayConfig? Config { get; }

        /// <summary>The overlay's id.</summary>
        public int GetOverlayReferenceId() => OverlayReferenceId;

        internal void MarkAttached()
        {
            if (IsAttached) return;
            IsAttached = true;
            Attached?.Invoke();
        }

        internal void CloseOverlayReference(OverlayResult result)
        {
            if (!IsAttached) return;
            IsAttached = false;
            Close?.Invoke(result);
            Detached?.Invoke(result);
        }

        /// <summary>Closes the overlay.</summary>
        public void Detach(CloseReason closeReason = CloseReason.Cancel)
        {
            if (!IsAttached) return;
            detach?.Invoke(new OverlayResult { OverlayReferenceId = OverlayReferenceId, CloseReason = closeReason });
        }

        /// <summary>Closes the overlay with a result.</summary>
        public void Detach(OverlayResult result)
        {
            if (result is null) throw new ArgumentNullException(nameof(result));
            if (!IsAttached) return;
            result.OverlayReferenceId = OverlayReferenceId;
            detach?.Invoke(result);
        }

        /// <summary>Asks a connected overlay to measure and place itself again.</summary>
        public void RequestPositionUpdate()
        {
            if (IsAttached) requestPositionUpdate?.Invoke(OverlayReferenceId);
        }

        /// <summary>Changes the size limits of the open overlay.</summary>
        public void UpdateSize(OverlaySize size)
        {
            if (size is null) throw new ArgumentNullException(nameof(size));
            if (!IsAttached || Config is null) return;
            Config.Width = size.Width ?? Config.Width;
            Config.Height = size.Height ?? Config.Height;
            Config.MinWidth = size.MinWidth ?? Config.MinWidth;
            Config.MinHeight = size.MinHeight ?? Config.MinHeight;
            Config.MaxWidth = size.MaxWidth ?? Config.MaxWidth;
            Config.MaxHeight = size.MaxHeight ?? Config.MaxHeight;
            requestConfigurationUpdate?.Invoke(OverlayReferenceId);
        }

        private Action<Func<OverlayReference, Content>>? updateContent;

        /// <summary>
        /// Replaces the content of an overlay that supports it (floating panels), like Dnet.Blazor's
        /// <c>UpdateContent(Type, parameters)</c>. False when the overlay is closed or does not support it.
        /// </summary>
        public bool UpdateContent(Func<OverlayReference, Content> content)
        {
            if (content is null) throw new ArgumentNullException(nameof(content));
            if (!IsAttached || updateContent is null) return false;
            updateContent(content);
            requestConfigurationUpdate?.Invoke(OverlayReferenceId);
            return true;
        }

        internal void SetContentUpdater(Action<Func<OverlayReference, Content>> updater) => updateContent = updater ?? throw new ArgumentNullException(nameof(updater));

        /// <summary>Closes the overlay.</summary>
        public void Dispose() => Detach();
    }
}

namespace Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces
{
    /// <summary>Attaches and detaches overlays for one app. Port of Dnet.Blazor's <c>IOverlayService</c>.</summary>
    public interface IOverlayService
    {
        /// <summary>Raised when a backdrop is clicked and its overlay closes.</summary>
        event Action? OnBackdropClicked;

        /// <summary>Raised when an overlay asks to reposition.</summary>
        event Action<int>? OnPositionUpdate;

        /// <summary>Raised when an overlay's configuration changed.</summary>
        event Action<int>? OnConfigurationUpdate;

        /// <summary>
        /// Opens an overlay. Dnet.Blazor takes a <c>RenderFragment</c>; here the content is built from the
        /// overlay's reference, so it can close itself: <c>reference =&gt; new MyPanel { … }</c>.
        /// </summary>
        OverlayReference Attach(Func<OverlayReference, Content> overlayContent, OverlayConfig overlayConfig);

        /// <summary>Closes an overlay.</summary>
        void Detach(OverlayResult overlayDataResult);

        /// <summary>Closes an overlay because its backdrop was clicked.</summary>
        void BackdropClicked(OverlayResult overlayDataResult);

        /// <summary>Asks an overlay to reposition.</summary>
        void RequestPositionUpdate(int overlayReferenceId);

        /// <summary>Asks an overlay to re-read its configuration.</summary>
        void RequestConfigurationUpdate(int overlayReferenceId);
    }
}

namespace Dnet.NetWasm.Components.Overlay.Infrastructure.Services
{
    using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;

    /// <summary>One attached overlay, as the <see cref="DnetOverlay"/> container renders it.</summary>
    internal sealed class OverlayEntry
    {
        internal OverlayEntry(OverlayReference reference, OverlayConfig config, Func<OverlayReference, Content> content, bool backdropHidden)
        {
            Reference = reference;
            Config = config;
            Content = content;
            BackdropHidden = backdropHidden;
        }

        internal int Id => Reference.GetOverlayReferenceId();
        internal OverlayReference Reference { get; }
        internal OverlayConfig Config { get; }
        internal Func<OverlayReference, Content> Content { get; }
        internal bool BackdropHidden { get; }
        internal int BackdropZindex { get; set; }
        internal Signal<int> PositionVersion { get; } = new(0);
        internal Signal<int> ConfigurationVersion { get; } = new(0);
    }

    /// <summary>
    /// The app's overlay service (register one with <c>AddDnet()</c>). Keeps the attached overlays in a
    /// signal that the <see cref="DnetOverlay"/> container renders, with Dnet.Blazor's z-index scheme.
    /// </summary>
    public sealed class OverlayService : IOverlayService
    {
        private readonly Signal<IReadOnlyList<OverlayEntry>> entries = new(Array.Empty<OverlayEntry>());
        private int sequence;

        /// <inheritdoc />
        public event Action? OnBackdropClicked;

        /// <inheritdoc />
        public event Action<int>? OnPositionUpdate;

        /// <inheritdoc />
        public event Action<int>? OnConfigurationUpdate;

        /// <summary>The base z-index; the <see cref="DnetOverlay"/> container sets it from its BaseZindex.</summary>
        public int BaseZindex { get; set; }

        /// <summary>The window width the container last measured (for the mobile/tablet behaviour).</summary>
        internal Signal<double> WindowWidth { get; } = new(1280);

        internal IReadOnlySignal<IReadOnlyList<OverlayEntry>> Entries => entries;

        internal IReadOnlyList<OverlayEntry> Snapshot() => entries.Peek();

        /// <summary>The number of open overlays.</summary>
        public int Count => entries.Peek().Count;

        internal DeviceType DeviceType(double width) => width <= 768 ? Enums.DeviceType.Mobile : width <= 1024 ? Enums.DeviceType.Tablet : Enums.DeviceType.Desktop;

        /// <inheritdoc />
        public OverlayReference Attach(Func<OverlayReference, Content> overlayContent, OverlayConfig overlayConfig)
        {
            if (overlayContent is null) throw new ArgumentNullException(nameof(overlayContent));
            if (overlayConfig is null) throw new ArgumentNullException(nameof(overlayConfig));

            var reference = new OverlayReference(++sequence, overlayConfig, Detach, RequestPositionUpdate, RequestConfigurationUpdate);
            overlayConfig.OverlayReferenceId = reference.GetOverlayReferenceId();

            // Dnet.Blazor's stacking: backdrop, host and pane get consecutive z-indexes above the last overlay.
            var current = entries.Peek();
            var lastIndex = 0;
            var hasBackdrop = false;
            foreach (var e in current)
            {
                lastIndex = Math.Max(lastIndex, e.Config.LastZindex);
                hasBackdrop |= e.Config.HasBackdrop;
            }

            var entry = new OverlayEntry(reference, overlayConfig, overlayContent, backdropHidden: hasBackdrop)
            {
                BackdropZindex = BaseZindex + lastIndex,
            };
            lastIndex++;
            overlayConfig.HostZindex = BaseZindex + lastIndex;
            lastIndex++;
            overlayConfig.PanelZindex = BaseZindex + lastIndex;
            lastIndex++;
            overlayConfig.LastZindex = lastIndex;

            reference.MarkAttached();
            entries.Value = new List<OverlayEntry>(current) { entry };
            return reference;
        }

        /// <inheritdoc />
        public void Detach(OverlayResult overlayDataResult)
        {
            if (overlayDataResult is null) throw new ArgumentNullException(nameof(overlayDataResult));
            var current = entries.Peek();
            OverlayEntry? found = null;
            var remaining = new List<OverlayEntry>(current.Count);
            foreach (var e in current)
            {
                if (e.Id == overlayDataResult.OverlayReferenceId) found = e;
                else remaining.Add(e);
            }

            if (found is null) return;
            entries.Value = remaining;
            found.Reference.CloseOverlayReference(overlayDataResult);
        }

        /// <inheritdoc />
        public void BackdropClicked(OverlayResult overlayDataResult)
        {
            Detach(overlayDataResult);
            OnBackdropClicked?.Invoke();
        }

        /// <inheritdoc />
        public void RequestPositionUpdate(int overlayReferenceId)
        {
            var entry = Find(overlayReferenceId);
            if (entry is null) return;
            entry.PositionVersion.Value++;
            OnPositionUpdate?.Invoke(overlayReferenceId);
        }

        /// <inheritdoc />
        public void RequestConfigurationUpdate(int overlayReferenceId)
        {
            var entry = Find(overlayReferenceId);
            if (entry is null) return;
            entry.ConfigurationVersion.Value++;
            OnConfigurationUpdate?.Invoke(overlayReferenceId);
        }

        private OverlayEntry? Find(int id)
        {
            foreach (var e in entries.Peek()) if (e.Id == id) return e;
            return null;
        }
    }
}
