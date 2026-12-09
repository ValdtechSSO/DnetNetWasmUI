using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Paginator
{
    /// <summary>Page navigation: page input, first/previous/next/last buttons and range. Port of <c>DnetPaginator</c>.</summary>
    public sealed partial class DnetPaginator
    {
        /// <summary>Raised with page 1.</summary>
        public Action<int>? OnGoToFirstPage { get; set; }
        /// <summary>Raised with the previous page.</summary>
        public Action<int>? OnGoToPreviousPage { get; set; }
        /// <summary>Raised with the next page.</summary>
        public Action<int>? OnGoToNextPage { get; set; }
        /// <summary>Raised with the last page.</summary>
        public Action<int>? OnGoToLastPage { get; set; }
        /// <summary>Raised with a page typed in the input.</summary>
        public Action<int>? OnGoToSpecificPage { get; set; }
        /// <summary>The current page.</summary>
        public Prop<int> CurrentPage { get; set; } = 0;
        /// <summary>Items per page.</summary>
        public Prop<int> PageSize { get; set; } = 0;
        /// <summary>Total items.</summary>
        public Prop<int> TotalItems { get; set; } = 0;
        /// <summary>Disables the controls.</summary>
        public Prop<bool> Disabled { get; set; } = false;
        /// <summary>The navigation's accessible name.</summary>
        public Prop<string?> PaginationLabel { get; set; } = (string?)null;
        /// <summary>The "Page" text.</summary>
        public Prop<string?> PageText { get; set; } = (string?)null;
        /// <summary>The "of" text.</summary>
        public Prop<string?> OfText { get; set; } = (string?)null;
        /// <summary>The page input's label.</summary>
        public Prop<string?> PageInputLabel { get; set; } = (string?)null;
        /// <summary>The first-page button's label.</summary>
        public Prop<string?> FirstPageLabel { get; set; } = (string?)null;
        /// <summary>The previous-page button's label.</summary>
        public Prop<string?> PreviousPageLabel { get; set; } = (string?)null;
        /// <summary>The next-page button's label.</summary>
        public Prop<string?> NextPageLabel { get; set; } = (string?)null;
        /// <summary>The last-page button's label.</summary>
        public Prop<string?> LastPageLabel { get; set; } = (string?)null;
        /// <summary>Grid zone of the page input.</summary>
        public int PageNumberZone { get; set; } = 2;
        /// <summary>Grid zone of the buttons.</summary>
        public int ControlsZone { get; set; } = 3;
        /// <summary>Grid zone of the range.</summary>
        public int RangeZone { get; set; } = 4;
        /// <summary>One grid row instead of two.</summary>
        public bool OneRow { get; set; }
        /// <summary>Column gap in pixels.</summary>
        public int GridGap { get; set; } = 20;

        internal static string RangeLabel(int page, int pageSize, int length, string of)
        {
            var c = CultureInfo.InvariantCulture;
            if (length == 0 || pageSize == 0) return "0 " + of + " " + Math.Max(length, 0).ToString(c);
            length = Math.Max(length, 0);
            var startIndex = (page - 1) * pageSize;
            var endIndex = startIndex < length ? Math.Min(startIndex + pageSize, length) : startIndex + pageSize;
            return (startIndex + 1).ToString(c) + " - " + endIndex.ToString(c) + " " + of + " " + length.ToString(c);
        }

        private readonly Signal<int> current = new(0);
        private DnetLocalizer localizer = null!;
        private CancellationTokenSource? filter;
        private bool alive = true;
        private string containerStyle = null!;

        partial void OnInit()
        {
            localizer = DnetLocalization.Resolve();
            containerStyle = "grid-template-rows: var(--dnet-paginator-rows, repeat(" + (OneRow ? "1" : "2") + ", 1fr)); grid-column-gap: "
                + Number(GridGap) + "px;";
            OnCleanup(() =>
            {
                alive = false;
                filter?.Cancel();
                filter = null;
            });

            // A new CurrentPage, PageSize or TotalItems from the parent resets the shown page (OnParametersSet).
            new Effect(() =>
            {
                var page = Normalize(CurrentPage.Value, Pages());
                Scheduler.Batch(() => current.Value = page);
            });
        }

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        private int Pages() => PageSize.Value > 0 ? (int)Math.Ceiling((double)TotalItems.Value / PageSize.Value) : 0;

        private static int Normalize(int page, int pages) => pages == 0 ? 0 : Math.Max(1, Math.Min(page, pages));

        private bool HasNext() => current.Value != Pages();

        private bool HasPrevious() => current.Value != 1 && current.Value != 0;

        private bool ShowFirst() => current.Value > 1;

        private bool ShowLast() => current.Value < Pages();

        private string Of() => OfText.Value ?? localizer["Paginator.Of"];

        private void Go(int page, Action<int>? callback)
        {
            current.Value = page;
            callback?.Invoke(page);
        }

        private void First()
        {
            var page = current.Peek();
            if (Disabled.Value || page == 1 || page == 0) return;
            Go(1, OnGoToFirstPage);
        }

        private void Previous()
        {
            var page = current.Peek();
            if (Disabled.Value || page == 1 || page == 0) return;
            Go(page - 1, OnGoToPreviousPage);
        }

        private void Next()
        {
            var page = current.Peek();
            if (Disabled.Value || page == Pages() || page == 0) return;
            Go(page + 1, OnGoToNextPage);
        }

        private void Last()
        {
            var page = current.Peek();
            var pages = Pages();
            if (Disabled.Value || page == pages || page == 0) return;
            Go(pages, OnGoToLastPage);
        }

        private void Specific()
        {
            if (Disabled.Value) return;
            var pages = Pages();
            var page = Normalize(current.Peek(), pages);
            current.Value = page;
            if (1 <= page && page <= pages) OnGoToSpecificPage?.Invoke(page);
        }

        private void PageTyped(DomEvent e)
        {
            if (int.TryParse(e.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var page)) current.Value = page;
        }

        private async void Debounce()
        {
            filter?.Cancel();
            var mine = filter = new CancellationTokenSource();
            try
            {
                try
                {
                    await Task.Delay(250, mine.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (alive && ReferenceEquals(filter, mine))
                {
                    filter = null;
                    Scheduler.Batch(Specific);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
            }
            finally
            {
                if (ReferenceEquals(filter, mine)) filter = null;
                mine.Dispose();
            }
        }
    }
}
