using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.Components.Toast.Infrastructure.Enums
{
    /// <summary>Where a toast stack appears (the spelling is Dnet.Blazor's).</summary>
    public enum ToastPostion
    {
        /// <summary>Top right.</summary>
        TopRight = 1,
        /// <summary>Top centre.</summary>
        TopCenter = 2,
        /// <summary>Top left.</summary>
        TopLeft = 3,
        /// <summary>Bottom right (default).</summary>
        BottomRight = 4,
        /// <summary>Bottom centre.</summary>
        BottomCenter = 5,
        /// <summary>Bottom left.</summary>
        BottomLeft = 6,
        /// <summary>Left, vertically centred.</summary>
        LeftCenter = 7,
        /// <summary>Right, vertically centred.</summary>
        RightCenter = 8,
    }

    /// <summary>The severity of a toast.</summary>
    public enum ToastType
    {
        /// <summary>Success (polite).</summary>
        Success = 1,
        /// <summary>Information (polite).</summary>
        Information = 2,
        /// <summary>Warning (assertive).</summary>
        Warning = 3,
        /// <summary>Danger (assertive).</summary>
        Danger = 4,
    }
}

namespace Dnet.NetWasm.Components.Toast.Infrastructure.Models
{
    using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;

    /// <summary>A button in a toast (at most two are shown).</summary>
    public sealed class ToastAction
    {
        /// <summary>The label.</summary>
        public string Label { get; set; } = string.Empty;
        /// <summary>Runs before the toast closes.</summary>
        public Func<Task>? OnClick { get; set; }
        /// <summary>A quieter look.</summary>
        public bool Quiet { get; set; }
    }

    /// <summary>The options of a toast. Port of Dnet.Blazor's <c>ToastConfig</c> (same defaults and spellings).</summary>
    public sealed class ToastConfig
    {
        private int? duration;

        internal bool DurationWasSet { get; private set; }
        /// <summary>The title.</summary>
        public string? Title { get; set; }
        /// <summary>The message.</summary>
        public string? Text { get; set; }
        /// <summary>Translates title, text and action labels with the app's catalog.</summary>
        public Func<string, string>? TextLocalizer { get; set; }
        /// <summary>The severity.</summary>
        public ToastType ToastType { get; set; } = ToastType.Information;
        /// <summary>The icon class for the severity.</summary>
        public string? ToastTypeIconClass { get; set; }
        /// <summary>The close icon class.</summary>
        public string? ToastCloseIconClass { get; set; }
        /// <summary>An accent colour (<c>--_accent</c>).</summary>
        public string? ToastTypeColor { get; set; }
        /// <summary>Extra classes for the toast.</summary>
        public string? ToastClass { get; set; }
        /// <summary>Extra classes for the stack's pane.</summary>
        public string? PanelClass { get; set; }
        /// <summary>Extra inline style for the stack's pane.</summary>
        public string? PanelStyle { get; set; }
        /// <summary>The theme the stack keeps.</summary>
        public string? ThemeScope { get; set; }
        /// <summary>Whether a backdrop is shown.</summary>
        public bool HasBackdrop { get; set; }
        /// <summary>A transparent backdrop.</summary>
        public bool HasTransparentBackdrop { get; set; }
        /// <summary>Extra backdrop classes.</summary>
        public string? BackdropClass { get; set; }
        /// <summary>The stack width in px.</summary>
        public int Width { get; set; } = 392;
        /// <summary>The pane height in px (0: auto).</summary>
        public int Height { get; set; }
        /// <summary>Kept for API compatibility.</summary>
        public int Margin { get; set; } = 8;
        /// <summary>The stack position.</summary>
        public ToastPostion ToastPostion { get; set; } = ToastPostion.BottomRight;
        /// <summary>Left offset in px.</summary>
        public int? OffsetLeft { get; set; } = 15;
        /// <summary>Right offset in px.</summary>
        public int? OffsetRight { get; set; } = 15;
        /// <summary>Top offset in px.</summary>
        public int? OffsetTop { get; set; } = 15;
        /// <summary>Bottom offset in px.</summary>
        public int? OffsetBottom { get; set; } = 15;
        /// <summary>Seconds before closing (when <see cref="Duration"/> is not set).</summary>
        public int ExcutionTime { get; set; } = 5;
        /// <summary>Kept for API compatibility.</summary>
        public bool ShowExcutionTime { get; set; }
        /// <summary>Milliseconds before closing; null or ≤ 0 keeps the toast open.</summary>
        public int? Duration
        {
            get => duration;
            set { duration = value; DurationWasSet = true; }
        }
        /// <summary>Toasts shown at once per stack; the rest wait.</summary>
        public int MaxVisible { get; set; } = 4;
        /// <summary>Up to two actions.</summary>
        public IReadOnlyList<ToastAction>? Actions { get; set; }
        /// <summary>Text overrides.</summary>
        public ToastStrings? Strings { get; set; }

        internal int? GetDurationMilliseconds()
        {
            if (DurationWasSet) return duration is > 0 ? duration : null;
            return ExcutionTime > 0 ? checked(ExcutionTime * 1000) : null;
        }
    }
}

namespace Dnet.NetWasm.Components.Toast
{
    /// <summary>Toast text overrides, per instance or registered app-wide. Port of Dnet.Blazor's <c>ToastStrings</c>.</summary>
    public sealed record ToastStrings
    {
        private string? closeLabel;

        /// <summary>The defaults.</summary>
        public static ToastStrings Default { get; } = new();

        /// <summary>The close button's accessible name.</summary>
        public string CloseLabel { get => closeLabel ?? "Close notification"; init => closeLabel = value; }

        internal static string ResolveCloseLabel(ToastStrings? instance, ToastStrings? registered, DnetLocalizer localizer) =>
            instance?.closeLabel ?? registered?.closeLabel ?? localizer["Toast.CloseNotification"];
    }
}
