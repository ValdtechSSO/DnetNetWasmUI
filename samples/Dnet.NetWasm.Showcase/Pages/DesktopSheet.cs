using System;
using System.Globalization;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// A window onto the desktop's one <see cref="Workbook"/>: a 1,000,000-cell sheet rendered as a fixed pool of cells. Scrolling moves
/// the pool and rewrites its texts; every frame each visible cell compares its value and wave heat and writes its signals only
/// when they changed, so a recalculation shows up in every open sheet window at once.
/// </summary>
internal sealed class DeskSheetView : Component
{
    private const int RowHeight = 26;
    private const int ColWidth = 96;
    private const int MaxRows = 64;
    private const int MaxCols = 30;
    private const int Slots = MaxRows * MaxCols;

    // "dk-cell dk-h{heat}" plus " input" (column A) and " sel" (the selection), built once.
    private static readonly string[] CellClasses = CreateCellClasses();

    public required DeskContext Ctx { get; init; }
    public required DeskWindow Window { get; init; }

    protected override Node Build()
    {
        var ctx = Ctx;
        var book = ctx.Book;
        var window = Window;
        var localizer = Inject<DnetLocalizer>();
        var T = ctx.T;
        var scrollId = "dk-sheet-scroll-" + window.Id.ToString(CultureInfo.InvariantCulture);

        var texts = new Signal<string>[Slots];
        var heats = new Signal<int>[Slots];
        var shown = new double[Slots];
        for (var k = 0; k < Slots; k++)
        {
            texts[k] = new Signal<string>("");
            heats[k] = new Signal<int>(0);
            shown[k] = double.NaN;
        }

        var rowSlots = new Signal<int[]>([]);
        var colSlots = new Signal<int[]>([]);
        var firstRow = new Signal<int>(0);
        var firstCol = new Signal<int>(0);
        var scrollTop = new Signal<double>(0);
        var scrollLeft = new Signal<double>(0);
        var selRow = new Signal<int>(0);
        var selCol = new Signal<int>(0);
        var selValue = new Signal<string>("");
        var editText = new Signal<string>("");
        var status = new Signal<string>("");
        var visRows = 0;
        var visCols = 0;
        var lastTs = 0.0;
        var lastStatusTs = 0.0;
        var decimalSeparator = ".";
        var groupSeparator = ",";
        var cultureName = "";
        var disposed = false;
        IDisposable? frameSub = null;
        System.Runtime.InteropServices.JavaScript.JSSubscription? viewportSub = null;

        string Format(double value) => FormatFixed2(value, decimalSeparator, groupSeparator);

        void SyncCulture()
        {
            var culture = localizer.Culture;
            if (culture.Name == cultureName) return;
            cultureName = culture.Name;
            decimalSeparator = culture.DecimalSeparator;
            groupSeparator = culture.GroupSeparator;
            Array.Fill(shown, double.NaN);
        }

        int[] Range(int count)
        {
            var a = new int[count];
            for (var i = 0; i < count; i++) a[i] = i;
            return a;
        }

        void Refresh(double ts)
        {
            if (disposed || window.Minimized.Peek()) return;
            SyncCulture();
            var fr = firstRow.Peek();
            var fc = firstCol.Peek();
            var values = book.Values;
            var waves = ctx.Waves.Peek() && book.AnyWave(ts);
            long writes = 0;
            for (var i = 0; i < visRows; i++)
            {
                var r = fr + i;
                if (r >= Workbook.Rows) break;
                var rowBase = r * Workbook.Cols;
                var slotBase = i * MaxCols;
                for (var j = 0; j < visCols; j++)
                {
                    var c = fc + j;
                    if (c >= Workbook.Cols) break;
                    var k = slotBase + j;
                    var v = values[rowBase + c];
                    if (v != shown[k])
                    {
                        shown[k] = v;
                        texts[k].Value = Format(v);
                        writes++;
                    }

                    var h = waves ? book.Heat(r, c, ts) : 0;
                    if (h != heats[k].Peek())
                    {
                        heats[k].Value = h;
                        writes++;
                    }
                }
            }

            var selected = Format(book.Get(selRow.Peek(), selCol.Peek()));
            if (selected != selValue.Peek())
            {
                selValue.Value = selected;
                writes++;
            }

            if (ts - lastStatusTs >= 250)
            {
                lastStatusTs = ts;
                status.Value = string.Format(CultureInfo.InvariantCulture, "{0} {1} · {2:0.00} ms",
                    localizer.Culture.FormatInteger(book.LastRecalcCells, grouped: true), T("fórmulas", "formulas"), book.LastRecalcMs);
            }

            ctx.SignalWrites += writes;
        }

        void OnViewport(string packed)
        {
            if (disposed) return;
            var parts = packed.Split(',');
            if (parts.Length != 4) return;
            var top = double.Parse(parts[0], CultureInfo.InvariantCulture);
            var left = double.Parse(parts[1], CultureInfo.InvariantCulture);
            var width = double.Parse(parts[2], CultureInfo.InvariantCulture);
            var height = double.Parse(parts[3], CultureInfo.InvariantCulture);
            var fr = Math.Clamp((int)(top / RowHeight), 0, Workbook.Rows - 1);
            var fc = Math.Clamp((int)(left / ColWidth), 0, Workbook.Cols - 1);
            var vr = Math.Min(Math.Min(MaxRows, (int)Math.Ceiling(height / RowHeight) + 1), Workbook.Rows - fr);
            var vc = Math.Min(Math.Min(MaxCols, (int)Math.Ceiling(width / ColWidth) + 1), Workbook.Cols - fc);
            book.FocusRow = fr;
            Scheduler.Batch(() =>
            {
                scrollTop.Value = top;
                scrollLeft.Value = left;
                if (vr != visRows) rowSlots.Value = Range(vr);
                if (vc != visCols) colSlots.Value = Range(vc);
                visRows = vr;
                visCols = vc;
                firstRow.Value = fr;
                firstCol.Value = fc;
                Refresh(lastTs);
            });
        }

        void Select(int row, int col)
        {
            Scheduler.Batch(() =>
            {
                selRow.Value = row;
                selCol.Value = col;
                if (col == 0) editText.Value = Format(book.Get(row, 0));
                selValue.Value = Format(book.Get(row, col));
            });
        }

        void Apply()
        {
            var text = editText.Peek().Trim().Replace(groupSeparator == "." ? "." : ",", "", StringComparison.Ordinal).Replace(',', '.');
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return;
            book.SetInput(selRow.Peek(), value, lastTs);
        }

        void RecalculateAll()
        {
            ctx.Formulas += book.RecalculateAll();
            Array.Fill(shown, double.NaN);
        }

        OnMount(() =>
        {
            viewportSub = DesktopBrowser.ObserveViewport(scrollId, OnViewport);
            frameSub = ctx.OnFrame(ts =>
            {
                lastTs = ts;
                Refresh(ts);
            });
        });

        OnCleanup(() =>
        {
            disposed = true;
            frameSub?.Dispose();
            viewportSub?.Dispose();
        });

        Node Cell(int i, int j)
        {
            var k = i * MaxCols + j;
            return Div(Class(() =>
                {
                    var input = firstCol.Value + j == 0 ? 1 : 0;
                    var sel = selRow.Value == firstRow.Value + i && selCol.Value == firstCol.Value + j ? 1 : 0;
                    return CellClasses[heats[k].Value * 4 + input * 2 + sel];
                }),
                OnClick(() => Select(firstRow.Peek() + i, firstCol.Peek() + j)),
                Text(() => texts[k].Value));
        }

        return Div(Class("dk-sheet"),
            Div(Class("dk-fbar"),
                Span(Class("dk-fbar-ref"), Text(() => Workbook.CellName(selRow.Value, selCol.Value))),
                Span(Class("dk-fbar-fx"), "fx"),
                When(() => selCol.Value == 0, () => Div(Class("dk-fbar-edit"),
                    Input(Class("dk-fbar-input"), Attr("type", "text"), Attr("inputmode", "decimal"),
                        Attr("aria-label", () => T("Valor de ", "Value of ") + Workbook.CellName(selRow.Value, 0)),
                        Value(() => editText.Value),
                        On("input", e => editText.Value = e.Value ?? ""),
                        OnKeyDown(e => { if (e.Key == "Enter") Apply(); })),
                    Button(Type("button"), Class("dk-mini-btn"), OnClick(Apply), Text(() => T("Aplicar", "Apply"))))),
                When(() => selCol.Value != 0, () => Span(Class("dk-fbar-formula"),
                    Text(() => Workbook.Formula(selRow.Value, selCol.Value)),
                    Span(Class("dk-fbar-value"), Text(() => "= " + selValue.Value)))),
                Button(Type("button"), Class("dk-mini-btn dk-recalc"), OnClick(RecalculateAll),
                    Attr("title", () => T("Recalcular las 1.000.000 celdas", "Recalculate all 1,000,000 cells")),
                    Text(() => T("⟳ Recalcular todo", "⟳ Recalculate all")))),
            Div(Class("dk-sgrid"),
                Div(Class("dk-scorner")),
                Div(Class("dk-scolhead"),
                    Div(Class("dk-strack"), Style(() => string.Create(CultureInfo.InvariantCulture,
                            $"transform:translate3d({firstCol.Value * ColWidth - scrollLeft.Value}px,0,0)")),
                        Each(() => colSlots.Value, static j => j, j =>
                            Div(Class(() => selCol.Value == firstCol.Value + j ? "dk-chead sel" : "dk-chead"),
                                Text(() => Workbook.ColumnName(firstCol.Value + j)))))),
                Div(Class("dk-srowhead"),
                    Div(Class("dk-strack"), Style(() => string.Create(CultureInfo.InvariantCulture,
                            $"transform:translate3d(0,{firstRow.Value * RowHeight - scrollTop.Value}px,0)")),
                        Each(() => rowSlots.Value, static i => i, i =>
                            Div(Class(() => selRow.Value == firstRow.Value + i ? "dk-rhead sel" : "dk-rhead"),
                                Text(() => (firstRow.Value + i + 1).ToString(CultureInfo.InvariantCulture)))))),
                Div(Id(scrollId), Class("dk-sscroll"), Attr("tabindex", "0"),
                    Attr("aria-label", () => T("Hoja de 1.000.000 celdas", "1,000,000-cell sheet")),
                    Div(Class("dk-sspacer"), Style(string.Create(CultureInfo.InvariantCulture,
                        $"width:{Workbook.Cols * ColWidth}px;height:{Workbook.Rows * RowHeight}px"))),
                    Div(Class("dk-spane"), Style(() => string.Create(CultureInfo.InvariantCulture,
                            $"transform:translate3d({firstCol.Value * ColWidth}px,{firstRow.Value * RowHeight}px,0)")),
                        Each(() => rowSlots.Value, static i => i, i =>
                            Div(Class("dk-srow"), Each(() => colSlots.Value, static j => j, j => Cell(i, j))))))),
            Div(Class("dk-sstatus"),
                Span(Text(() => T("10.000 filas × 100 columnas · fórmulas en vivo", "10,000 rows × 100 columns · live formulas"))),
                Span(Class("dk-sstatus-recalc"), Text(() => status.Value))));
    }

    /// <summary>Two decimals with the culture's separators, without allocating anything but the result.</summary>
    internal static string FormatFixed2(double value, string decimalSeparator, string groupSeparator)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "—";
        var negative = value < 0;
        var cents = (long)Math.Round(Math.Abs(value) * 100, MidpointRounding.AwayFromZero);
        var whole = cents / 100;
        var fraction = (int)(cents % 100);
        Span<char> buffer = stackalloc char[40];
        var pos = buffer.Length;
        buffer[--pos] = (char)('0' + fraction % 10);
        buffer[--pos] = (char)('0' + fraction / 10);
        for (var i = decimalSeparator.Length - 1; i >= 0; i--) buffer[--pos] = decimalSeparator[i];
        var digits = 0;
        do
        {
            if (digits > 0 && digits % 3 == 0)
                for (var i = groupSeparator.Length - 1; i >= 0; i--) buffer[--pos] = groupSeparator[i];
            buffer[--pos] = (char)('0' + whole % 10);
            whole /= 10;
            digits++;
        }
        while (whole > 0 && pos > 4);

        if (negative) buffer[--pos] = '-';
        return new string(buffer[pos..]);
    }

    private static string[] CreateCellClasses()
    {
        var classes = new string[(Workbook.WaveTrail + 1) * 4];
        for (var h = 0; h <= Workbook.WaveTrail; h++)
        {
            for (var input = 0; input < 2; input++)
            {
                for (var sel = 0; sel < 2; sel++)
                {
                    classes[h * 4 + input * 2 + sel] = "dk-cell dk-h" + h.ToString(CultureInfo.InvariantCulture)
                        + (input == 1 ? " input" : "") + (sel == 1 ? " sel" : "");
                }
            }
        }

        return classes;
    }
}
