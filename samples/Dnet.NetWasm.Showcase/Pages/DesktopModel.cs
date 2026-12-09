using System;
using System.Globalization;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>The kinds of window the /Desktop demo opens.</summary>
internal enum DeskApp
{
    Sheet,
    Market,
    Control,
}

/// <summary>One window on the desktop: what it shows and its minimized/maximized state. Its geometry lives in desktop.mjs.</summary>
internal sealed class DeskWindow
{
    public required int Id { get; init; }
    public required DeskApp App { get; init; }
    public required int Number { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }

    /// <summary>Distance from the desktop's right edge, or -1 to use <see cref="X"/> (-1 there scatters the window).</summary>
    public int Right { get; init; } = -1;
    public Signal<bool> Minimized { get; } = new(false);
    public Signal<bool> Maximized { get; } = new(false);
    public string DomId => "dk-win-" + Id.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// What every window shares: the load dial and the switches (signals, so the HUD, the control center and the apps follow one
/// another), the one workbook every sheet window views, the desktop's single frame loop and the HUD's counters.
/// </summary>
internal sealed class DeskContext
{
    private Action<double>[] frameHandlers = [];
    private Workbook? book;

    public required Func<string, string, string> T { get; init; }
    public Signal<double> Load { get; } = new(35);
    public Signal<bool> Glass { get; } = new(true);
    public Signal<bool> Waves { get; } = new(true);
    public Signal<bool> AutoEdit { get; } = new(true);
    public Signal<bool> Wallpaper { get; } = new(true);

    public Action<DeskApp> Open { get; set; } = _ => { };
    public Action CloseAll { get; set; } = () => { };

    /// <summary>Signal writes the apps made (only those that changed a value), formulas recalculated, grid rows ticked.</summary>
    public long SignalWrites;
    public long Formulas;
    public long Ticks;

    public Workbook Book => book ??= new Workbook();
    public bool HasBook => book is not null;

    /// <summary>Registers a per-frame callback; dispose to remove it. Called from the desktop's one requestAnimationFrame loop.</summary>
    public IDisposable OnFrame(Action<double> handler)
    {
        frameHandlers = [.. frameHandlers, handler];
        return new Unsubscribe(this, handler);
    }

    public void RunFrame(double ts)
    {
        var handlers = frameHandlers;
        for (var i = 0; i < handlers.Length; i++) handlers[i](ts);
    }

    private void Remove(Action<double> handler)
    {
        var index = Array.IndexOf(frameHandlers, handler);
        if (index < 0) return;
        var next = new Action<double>[frameHandlers.Length - 1];
        Array.Copy(frameHandlers, 0, next, 0, index);
        Array.Copy(frameHandlers, index + 1, next, index, frameHandlers.Length - index - 1);
        frameHandlers = next;
    }

    private sealed class Unsubscribe(DeskContext owner, Action<double> handler) : IDisposable
    {
        private bool done;

        public void Dispose()
        {
            if (done) return;
            done = true;
            owner.Remove(handler);
        }
    }
}

/// <summary>
/// The workbook behind every sheet window: 10,000 × 100 = 1,000,000 cells. Column A holds inputs; every other cell is a formula
/// of its left and upper neighbours, <c>=B7*g + C6*0.15</c>, so an edit in A<sub>r</sub> changes every cell from row r down.
/// Edits made in one frame are coalesced into one recalculation from the highest edited row, row by row in memory order.
/// Each edit also starts a wave that the views draw as it travels away from the edited cell.
/// </summary>
internal sealed class Workbook
{
    public const int Rows = 10_000;
    public const int Cols = 100;
    public const int Cells = Rows * Cols;
    public const double Carry = 0.15;
    public const double WaveSpeed = 0.085;   // cells per millisecond
    public const int WaveTrail = 6;
    private const int MaxWaves = 24;
    private const double WaveLifetimeMs = 2600;

    private static readonly double[] Growth = CreateGrowth();

    private readonly double[] waveStart = new double[MaxWaves];
    private readonly int[] waveRow = new int[MaxWaves];
    private int waveNext;
    private int dirtyFrom = int.MaxValue;
    private uint rng = 0xC0FFEE11u;
    private double editCredit;

    public Workbook()
    {
        for (var r = 0; r < Rows; r++) Values[r * Cols] = 100 + (r * 37 % 900) + (r % 7) * 0.25;
        for (var i = 0; i < MaxWaves; i++) waveStart[i] = double.NegativeInfinity;
        RecalculateFrom(0);
    }

    public double[] Values { get; } = new double[Cells];

    /// <summary>The first row a view looks at, so the automatic edits land where someone can see their wave.</summary>
    public int FocusRow { get; set; }

    public double LastRecalcMs { get; private set; }
    public long LastRecalcCells { get; private set; }
    public long Edits { get; private set; }

    public double Get(int row, int col) => Values[row * Cols + col];

    public void SetInput(int row, double value, double ts)
    {
        if ((uint)row >= Rows) return;
        Values[row * Cols] = value;
        Edits++;
        if (row < dirtyFrom) dirtyFrom = row;
        waveStart[waveNext] = ts;
        waveRow[waveNext] = row;
        waveNext = (waveNext + 1) % MaxWaves;
    }

    /// <summary>Edits column A at <paramref name="perSecond"/> edits a second: half near <see cref="FocusRow"/>, half anywhere.</summary>
    public void AutoEdit(double perSecond, double dtMs, double ts)
    {
        editCredit += perSecond * dtMs / 1000.0;
        var count = (int)editCredit;
        if (count <= 0) return;
        editCredit -= count;
        if (count > 64) count = 64;
        for (var i = 0; i < count; i++)
        {
            var near = (Next() & 1) == 0;
            var row = near ? Math.Clamp(FocusRow + (int)(Next() % 40) - 6, 0, Rows - 1) : (int)(Next() % Rows);
            SetInput(row, 50 + Next() % 950 + (Next() % 100) / 100.0, ts);
        }
    }

    /// <summary>Recalculates what this frame's edits made stale; returns the number of formulas evaluated.</summary>
    public long Flush()
    {
        if (dirtyFrom == int.MaxValue) return 0;
        var from = dirtyFrom;
        dirtyFrom = int.MaxValue;
        return RecalculateFrom(from);
    }

    public long RecalculateAll() => RecalculateFrom(0);

    private long RecalculateFrom(int from)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var first = from;
        var v = Values;
        var growth = Growth;
        if (from == 0)
        {
            var left = v[0];
            for (var c = 1; c < Cols; c++)
            {
                left *= growth[c];
                v[c] = left;
            }

            from = 1;
        }

        for (var r = from; r < Rows; r++)
        {
            var b = r * Cols;
            var u = b - Cols;
            var left = v[b];
            for (var c = 1; c < Cols; c++)
            {
                left = left * growth[c] + v[u + c] * Carry;
                v[b + c] = left;
            }
        }

        LastRecalcCells = (long)(Rows - first) * (Cols - 1);
        LastRecalcMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return LastRecalcCells;
    }

    /// <summary>0 (cold) to <see cref="WaveTrail"/> (the wave front) for a cell at time <paramref name="ts"/>.</summary>
    public int Heat(int row, int col, double ts)
    {
        var heat = 0;
        for (var i = 0; i < MaxWaves; i++)
        {
            var age = ts - waveStart[i];
            if (age < 0 || age > WaveLifetimeMs) continue;
            var wr = waveRow[i];
            if (row < wr) continue;
            var phase = age * WaveSpeed - ((row - wr) + col);
            if (phase < 0 || phase >= WaveTrail) continue;
            var h = WaveTrail - (int)phase;
            if (h > heat) heat = h;
        }

        return heat;
    }

    public bool AnyWave(double ts)
    {
        for (var i = 0; i < MaxWaves; i++)
        {
            var age = ts - waveStart[i];
            if (age >= 0 && age <= WaveLifetimeMs) return true;
        }

        return false;
    }

    public static string ColumnName(int col)
    {
        if (col < 26) return ((char)('A' + col)).ToString();
        return string.Concat(((char)('A' + col / 26 - 1)).ToString(), ((char)('A' + col % 26)).ToString());
    }

    public static string CellName(int row, int col) => ColumnName(col) + (row + 1).ToString(CultureInfo.InvariantCulture);

    public static string Formula(int row, int col)
    {
        if (col == 0) return "";
        var g = Growth[col].ToString("0.00", CultureInfo.InvariantCulture);
        var left = CellName(row, col - 1);
        return row == 0 ? $"={left}*{g}" : $"={left}*{g} + {CellName(row - 1, col)}*0.15";
    }

    private uint Next()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return rng;
    }

    private static double[] CreateGrowth()
    {
        var g = new double[Cols];
        for (var c = 0; c < Cols; c++) g[c] = 1 + ((c * 7 % 5) - 2) * 0.01;
        return g;
    }
}
