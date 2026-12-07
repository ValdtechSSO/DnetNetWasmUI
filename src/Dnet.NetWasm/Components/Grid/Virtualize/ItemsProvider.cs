// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.
// Dnet.Blazor's copy of Blazor's Virtualize types, as the grid uses them.
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Dnet.NetWasm.Components.Grid.Virtualize
{
    /// <summary>A function that provides items to a virtualized source.</summary>
    /// <typeparam name="TItem">The type of the context for each item in the list.</typeparam>
    /// <param name="request">The <see cref="ItemsProviderRequest"/> defining the request details.</param>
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
        public ItemsProviderRequest(int startIndex, int count, CancellationToken cancellationToken)
        {
            StartIndex = startIndex;
            Count = count;
            CancellationToken = cancellationToken;
        }
    }

    /// <summary>Represents the result of a <see cref="ItemsProviderDelegate{TItem}"/>.</summary>
    public readonly struct ItemsProviderResult<TItem>
    {
        /// <summary>The items to provide.</summary>
        public IEnumerable<TItem> Items { get; }

        /// <summary>The total item count in the source generating the items provided.</summary>
        public int TotalItemCount { get; }

        /// <summary>Instantiates a new <see cref="ItemsProviderResult{TItem}"/> instance.</summary>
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
        public PlaceholderContext(int index, float size = 0f)
        {
            Index = index;
            Size = size;
        }
    }
}
