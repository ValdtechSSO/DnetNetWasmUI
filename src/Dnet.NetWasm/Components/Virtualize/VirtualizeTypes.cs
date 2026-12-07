// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Port of ASP.NET Core 11.0.0's Virtualize types (src/Components/Web/src/Virtualization), unchanged but for the namespace.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Dnet.NetWasm.Components.Virtualize
{
    /// <summary>A function that provides items to a virtualized source.</summary>
    /// <typeparam name="TItem">The type of the context for each item in the list.</typeparam>
    /// <param name="request">The <see cref="ItemsProviderRequest"/> defining the request details.</param>
    /// <returns>A <see cref="ValueTask"/> whose result is a <see cref="ItemsProviderResult{TItem}"/> upon successful completion.</returns>
    public delegate ValueTask<ItemsProviderResult<TItem>> ItemsProviderDelegate<TItem>(ItemsProviderRequest request);

    /// <summary>Represents a request to an <see cref="ItemsProviderDelegate{TItem}"/>.</summary>
    public readonly struct ItemsProviderRequest
    {
        /// <summary>The start index of the data segment requested.</summary>
        public int StartIndex { get; }

        /// <summary>The requested number of items to be provided. The actual number of provided items does not need to match this value.</summary>
        public int Count { get; }

        /// <summary>The <see cref="System.Threading.CancellationToken"/> used to relay cancellation of the request.</summary>
        public CancellationToken CancellationToken { get; }

        /// <summary>Constructs a new <see cref="ItemsProviderRequest"/> instance.</summary>
        /// <param name="startIndex">The start index of the data segment requested.</param>
        /// <param name="count">The requested number of items to be provided.</param>
        /// <param name="cancellationToken">The <see cref="System.Threading.CancellationToken"/> used to relay cancellation of the request.</param>
        public ItemsProviderRequest(int startIndex, int count, CancellationToken cancellationToken)
        {
            StartIndex = startIndex;
            Count = count;
            CancellationToken = cancellationToken;
        }
    }

    /// <summary>Represents the result of a <see cref="ItemsProviderDelegate{TItem}"/>.</summary>
    /// <typeparam name="TItem">The type of the context for each item in the list.</typeparam>
    public readonly struct ItemsProviderResult<TItem>
    {
        /// <summary>The items to provide.</summary>
        public IEnumerable<TItem> Items { get; }

        /// <summary>The total item count in the source generating the items provided.</summary>
        public int TotalItemCount { get; }

        /// <summary>Instantiates a new <see cref="ItemsProviderResult{TItem}"/> instance.</summary>
        /// <param name="items">The items to provide.</param>
        /// <param name="totalItemCount">The total item count in the source generating the items provided.</param>
        public ItemsProviderResult(IEnumerable<TItem> items, int totalItemCount)
        {
            Items = items;
            TotalItemCount = totalItemCount;
        }
    }

    /// <summary>Contains context for a placeholder in a virtualized list.</summary>
    public readonly struct PlaceholderContext
    {
        /// <summary>The item index of the placeholder.</summary>
        public int Index { get; }

        /// <summary>The size of the placeholder in pixels.</summary>
        public float Size { get; }

        /// <summary>Constructs a new <see cref="PlaceholderContext"/> instance.</summary>
        /// <param name="index">The item index of the placeholder.</param>
        /// <param name="size">The size of the placeholder in pixels.</param>
        public PlaceholderContext(int index, float size = 0f)
        {
            Index = index;
            Size = size;
        }
    }

    /// <summary>Controls how the viewport behaves at the edges of the list when new items arrive. Flags can be combined to pin both edges.</summary>
    [Flags]
    public enum VirtualizeAnchorMode
    {
        /// <summary>No edge pinning. The viewport stays at its current scroll position regardless of item changes.</summary>
        None = 0,

        /// <summary>
        /// Pins the viewport to the start of the list. When the user is at or near the top and new items arrive at the start, the
        /// viewport stays at the top showing the newest items.
        /// </summary>
        Start = 1,

        /// <summary>
        /// Pins the viewport to the end of the list. When the user is at or near the bottom and new items arrive at the end, the
        /// viewport auto-scrolls to show them. If the user has scrolled away, auto-scroll disengages until they return to the bottom.
        /// </summary>
        End = 2,
    }

    internal enum ViewportFillDirection
    {
        Covered = 0,
        Before = 1,
        After = 2,
    }

    internal enum SpacerVisibilityReason
    {
        /// <summary>The user scrolled the spacer into view.</summary>
        UserScroll = 0,

        /// <summary>A scroll the component itself performed (initial positioning, ScrollToItemAsync, or an anchor restore).</summary>
        ProgrammaticScroll = 1,

        /// <summary>The spacer is visible at rest because the rendered window does not cover the viewport.</summary>
        ViewportFill = 2,

        /// <summary>Not a real spacer-visibility event: refines the item-size estimate from the rendered window.</summary>
        RenderedContentMeasurement = 3,
    }
}
