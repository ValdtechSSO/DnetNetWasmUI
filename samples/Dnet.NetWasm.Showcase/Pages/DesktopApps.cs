using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Components.SlideToggle;
using Dnet.NetWasm.Components.Slider;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// A market window: its own BlgGrid of 10,000 instruments, ticking every frame. The load dial sets how many rows change per
/// frame; the visible rows always tick, the rest are spread over the whole set so sorting and filtering stay live.
/// </summary>
internal sealed class DeskMarketView : Component
{
    private const int RowCount = 10_000;
    private const int RowHeight = 30;

    private static readonly string[] Prefixes = ["NW", "DN", "AX", "QT", "VX", "KR", "ZN", "MX", "BL", "OR"];
    private static readonly string[] Sectors = ["Cloud", "Chips", "FinTech", "AI", "Energy", "Biotech", "Robotics", "Space"];

    public required DeskContext Ctx { get; init; }
    public required DeskWindow Window { get; init; }

    protected override Node Build()
    {
        var ctx = Ctx;
        var window = Window;
        var hostId = "dk-market-" + window.Id.ToString(CultureInfo.InvariantCulture);
        var rows = GenerateRows(RowCount, window.Id);
        GridApi<SamplePerson>? gridApi = null;
        var grid = new BlgGrid<SamplePerson>
        {
            GridData = new(rows),
            GridColumns = new(CreateColumns(api => gridApi ??= api)),
            GridOptions = new(new GridOptions<SamplePerson>
            {
                RowHeight = RowHeight,
                HeaderHeight = 40,
                Pagination = false,
                SuppressPaginationPanel = true,
                UseVirtualization = true,
                EnableSorting = true,
                EnableFilter = false,
                SuppressFilterRow = true,
                EnableGrouping = false,
                EnableMaximize = false,
                RowKeySelector = static r => r.Index!,
            }),
        };

        var disposed = false;
        var inFlight = false;
        var rng = 0x9E3779B9u ^ (uint)window.Id * 2654435761u;
        var cursor = 0;
        var touched = new HashSet<int>(512);
        var frame = 0;
        var visibleFirst = 0;
        var visibleCount = 16;
        IDisposable? frameSub = null;

        int Next()
        {
            rng ^= rng << 13;
            rng ^= rng >> 17;
            rng ^= rng << 5;
            return (int)(rng & 0x7FFF_FFFFu);
        }

        void Tick(int index)
        {
            if (!touched.Add(index)) return;
            rows[index] = NextTick(rows[index], ((Next() % 201) - 100) * 0.01, 5 + Next() % 300);
        }

        async Task Observe(Task pending)
        {
            try
            {
                await pending;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"DeskMarketView: {ex.Message}");
            }
            finally
            {
                inFlight = false;
            }
        }

        void OnFrame(double ts)
        {
            if (disposed || inFlight || window.Minimized.Peek()) return;
            var perFrame = (int)Math.Round(ctx.Load.Peek() * 3);
            if (perFrame <= 0) return;
            touched.Clear();

            // Reading the visible range measures layout, which the other windows' writes in this frame have invalidated: with many
            // markets open, reading it every frame would force one layout per market per frame. Each market reads it every 12th
            // frame, staggered by window, so a frame forces at most one or two layouts.
            if ((frame++ + window.Id) % 12 == 0)
            {
                var packed = (long)BrowserPreferences.GetGridVisibleRange(hostId, RowHeight);
                visibleFirst = (int)(packed >> 12);
                visibleCount = (int)(packed & 0xFFF);
            }

            if (gridApi?.GetRowNodes() is IList<RowNode<SamplePerson>> { Count: > 0 } view)
            {
                var end = Math.Min(view.Count, visibleFirst + (visibleCount > 0 ? visibleCount : 16));
                for (var v = Math.Clamp(visibleFirst, 0, view.Count - 1); v < end; v++)
                {
                    if (view[v].RowData is { } data) Tick((data.Index ?? 1) - 1);
                }
            }

            var remaining = perFrame - touched.Count;
            if (remaining > 0)
            {
                var step = Math.Max(1, RowCount / remaining);
                for (var i = 0; i < remaining; i++)
                {
                    Tick(cursor);
                    cursor += step;
                    if (cursor >= RowCount) cursor -= RowCount;
                }

                cursor = (cursor + 37) % RowCount;
            }

            ctx.Ticks += touched.Count;
            var task = grid.SetRowDataAsync(rows);
            if (!task.IsCompleted)
            {
                inFlight = true;
                _ = Observe(task);
            }
        }

        OnMount(() => frameSub = ctx.OnFrame(OnFrame));
        OnCleanup(() =>
        {
            disposed = true;
            frameSub?.Dispose();
        });

        return Div(Id(hostId), Class("dk-market"), grid);
    }

    private static SamplePerson NextTick(SamplePerson row, double delta, int volume)
    {
        var open = (row.Age ?? 10000) / 100.0;
        var last = Math.Max(1.0, Math.Round((row.Sales ?? open) + delta, 2));
        var copy = row.Copy();
        copy.Sales = last;
        copy.MetricC = Math.Round(last - open, 2);
        copy.MetricD = open > 0 ? Math.Round((last - open) / open * 100.0, 2) : 0;
        copy.LongMetric += volume;
        copy.IntMetricA += 1;
        copy.IntMetricB = delta > 0 ? 1 : delta < 0 ? -1 : 0;
        return copy;
    }

    private static List<SamplePerson> GenerateRows(int count, int seed)
    {
        var list = new List<SamplePerson>(count);
        for (var i = 0; i < count; i++)
        {
            var id = i + 1;
            var openCents = 1500 + ((i + seed * 131) * 73 % 48000) + (i % 99);
            list.Add(new SamplePerson
            {
                Index = id,
                PersonId = Prefixes[(i + seed) % Prefixes.Length] + id.ToString("D5", CultureInfo.InvariantCulture),
                Company = Sectors[(i * 7 + seed) % Sectors.Length],
                Age = openCents,
                Sales = openCents / 100.0,
                MetricC = 0,
                MetricD = 0,
                LongMetric = 10_000L + (i * 137L % 900_000L),
                IntMetricA = 0,
                IntMetricB = 0,
            });
        }

        return list;
    }

    private static List<GridColumn<SamplePerson>> CreateColumns(Action<GridApi<SamplePerson>> captureApi)
    {
        static string Trend(CellParams<SamplePerson> p) => p.RowData!.IntMetricB switch
        {
            > 0 => "color:#16a34a;font-weight:600;font-variant-numeric:tabular-nums;",
            < 0 => "color:#dc2626;font-weight:600;font-variant-numeric:tabular-nums;",
            _ => "font-variant-numeric:tabular-nums;",
        };

        static string Signed(CellParams<SamplePerson> p) => p.RowData!.MetricC switch
        {
            > 0 => "color:#16a34a;font-variant-numeric:tabular-nums;",
            < 0 => "color:#dc2626;font-variant-numeric:tabular-nums;",
            _ => "font-variant-numeric:tabular-nums;",
        };

        var cols = new List<GridColumn<SamplePerson>>(6);
        void Add(string header, string field, int width, Func<SamplePerson, object> read, CellDataType type,
            bool isDecimal = false, Func<CellParams<SamplePerson>, string>? style = null)
        {
            var id = cols.Count + 1;
            cols.Add(new GridColumn<SamplePerson>
            {
                ColumnId = id,
                ColumnOrder = id,
                HeaderName = header,
                DataField = field,
                Width = width,
                Height = RowHeight,
                CellDataFn = id == 1
                    ? p => { if (p.GridApi is not null) captureApi(p.GridApi); return read(p.RowData!); }
                    : p => read(p.RowData!),
                CellStyleFn = style,
                CellDataType = type,
                IsDecimalCellDataType = isDecimal,
                Sortable = true,
                EnableSimpleFilter = false,
                EnableAdvancedFilter = false,
            });
        }

        Add("Symbol", "Symbol", 120, static r => r.PersonId, CellDataType.Text);
        Add("Sector", "Sector", 110, static r => r.Company, CellDataType.Text);
        Add("Last", "Last", 110, static r => r.Sales!, CellDataType.Number, isDecimal: true, style: Trend);
        Add("Chg %", "ChangePct", 100, static r => r.MetricD, CellDataType.Number, isDecimal: true, style: Signed);
        Add("Volume", "Volume", 120, static r => r.LongMetric, CellDataType.Number);
        Add("Ticks", "Ticks", 90, static r => r.IntMetricA, CellDataType.Number);
        return cols;
    }
}

/// <summary>
/// The control center: Dnet components bound to the desktop's shared signals. Moving its slider moves the HUD's, and the other
/// way round, because both write the same <see cref="Signal{T}"/>.
/// </summary>
internal sealed class DeskControlView : Component
{
    public required DeskContext Ctx { get; init; }

    protected override Node Build()
    {
        var ctx = Ctx;
        var T = ctx.T;

        Node Toggle(Signal<bool> value, Func<string> title, Func<string> detail) =>
            Div(Class("dk-cc-row"),
                Div(Class("dk-cc-text"),
                    Span(Class("dk-cc-title"), Text(title)),
                    Span(Class("dk-cc-detail"), Text(detail))),
                new DnetSlideToggle { Value = value, Variant = DnetSlideToggleVariant.Lens });

        Node Command(Func<string> label, Action run, string id) =>
            new DnetButton
            {
                Size = DnetButtonSize.Small,
                Variant = DnetButtonVariant.Outlined,
                OnClick = run,
                Attributes = [Id(id)],
                ChildContent = new Slot(() => Text(label)),
            }.Render();

        return Div(Class("dk-cc"),
            Div(Class("dk-cc-card"),
                Div(Class("dk-cc-head"),
                    Span(Class("dk-cc-title"), Text(() => T("Carga del sistema", "System load"))),
                    Span(Class("dk-cc-big"), Text(() => ((int)ctx.Load.Value).ToString(CultureInfo.InvariantCulture) + "%"))),
                new DnetSlider
                {
                    Value = ctx.Load,
                    Min = 0,
                    Max = 100,
                    Step = 1,
                    Color = DnetSliderColor.Primary,
                    AriaLabel = new(() => T("Carga del sistema", "System load")),
                },
                Span(Class("dk-cc-detail"), Text(() => string.Format(CultureInfo.InvariantCulture,
                    T("{0:N0} ediciones/s en la hoja · {1:N0} filas/frame por mercado", "{0:N0} sheet edits/s · {1:N0} rows/frame per market"),
                    DesktopPage.EditsPerSecond(ctx.Load.Value), Math.Round(ctx.Load.Value * 3))))),
            Div(Class("dk-cc-card"),
                Toggle(ctx.AutoEdit, () => T("Edición automática", "Auto-editing"), () => T("Cambia la columna A sin parar", "Keeps changing column A")),
                Toggle(ctx.Waves, () => T("Onda de recálculo", "Recalculation wave"), () => T("Pinta la propagación celda a celda", "Paints the propagation cell by cell")),
                Toggle(ctx.Glass, () => T("Efecto cristal", "Glass effect"), () => T("Desenfoque detrás de las ventanas", "Blur behind the windows")),
                Toggle(ctx.Wallpaper, () => T("Fondo animado", "Animated wallpaper"), () => T("Auroras en movimiento", "Moving auroras"))),
            Div(Class("dk-cc-actions"),
                Command(() => T("+5 hojas", "+5 sheets"), () => { for (var i = 0; i < 5; i++) ctx.Open(DeskApp.Sheet); }, "dk-cc-sheets"),
                Command(() => T("+5 mercados", "+5 markets"), () => { for (var i = 0; i < 5; i++) ctx.Open(DeskApp.Market); }, "dk-cc-markets"),
                Command(() => T("Cerrar todo", "Close all"), () => ctx.CloseAll(), "dk-cc-close")));
    }
}
