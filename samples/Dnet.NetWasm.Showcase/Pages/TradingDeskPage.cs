using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Components.Slider;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /TradingDesk — Real-time institutional trading terminal stress demo: 100K–500K streaming instruments in BlgGrid at up to
/// 120 FPS synchronized with a HiDPI Canvas candlestick/volume/EMA/VWAP chart, live order book + depth curve, recent trades
/// tape, mock order execution with mark-to-market PnL, and live LoAF main-thread blocking telemetry.
/// </summary>
internal sealed class TradingDeskPage : Component
{
    private const int DefaultRows = 100_000;
    private const int RowHeight = 36;
    private const int CandleCount = 48;
    private const int BookLevels = 6;
    private const int TapeLength = 6;
    private const string HostId = "td-grid-host";
    private const string ChartCanvasId = "td-chart-canvas";
    private const string DepthCanvasId = "td-depth-canvas";

    private static readonly (string Symbol, string Sector, string Venue, double Open)[] Flagships =
    [
        ("NVDA", "Semiconductors", "NASDAQ", 138.40),
        ("AAPL", "MegaCap Tech", "NASDAQ", 229.85),
        ("MSFT", "AI & Cloud", "NASDAQ", 442.10),
        ("BTC-USD", "Crypto Spot", "COINBASE", 96420.00),
        ("ETH-USD", "Crypto Spot", "BINANCE", 3580.50),
        ("TSLA", "Auto & Robotics", "NASDAQ", 352.20),
        ("AMZN", "AI & Cloud", "NASDAQ", 214.60),
        ("META", "AI & Cloud", "NASDAQ", 598.30),
        ("AMD", "Semiconductors", "NASDAQ", 146.75),
        ("AVGO", "Semiconductors", "NASDAQ", 174.90),
        ("SOL-USD", "Crypto Spot", "BINANCE", 228.40),
        ("GOOG", "AI & Cloud", "NASDAQ", 181.25),
        ("PLTR", "AI & Cloud", "NASDAQ", 68.90),
        ("ASML", "Semiconductors", "EUREX", 712.50),
        ("TSM", "Semiconductors", "NYSE", 196.40),
        ("JPM", "FinTech & Banks", "NYSE", 243.15),
        ("GS", "FinTech & Banks", "NYSE", 594.80),
        ("NFLX", "MegaCap Tech", "NASDAQ", 886.20),
        ("ORCL", "AI & Cloud", "NYSE", 186.30),
        ("XOM", "Energy", "NYSE", 118.45),
        ("LLY", "Biotech", "NYSE", 814.00),
        ("V", "FinTech & Banks", "NYSE", 312.60),
        ("CRM", "AI & Cloud", "NYSE", 334.70),
        ("SNOW", "AI & Cloud", "NYSE", 172.10),
    ];

    private static readonly string[] Prefixes = ["NW", "QX", "DN", "FX", "AI", "VX", "CX", "EQ", "CR", "DT"];
    private static readonly string[] Sectors = ["AI & Cloud", "Semiconductors", "Crypto Spot", "FinTech & Banks", "MegaCap Tech", "Energy", "Biotech", "Quant ETF"];
    private static readonly string[] Venues = ["NASDAQ", "NYSE", "CME", "BINANCE", "COINBASE", "EUREX", "CBOE"];

    private readonly record struct BookRow(double Price, int Size, int Cumulative, int BarPct);
    private readonly record struct TapeEntry(string Time, bool IsBuy, double Price, int Size);
    private readonly record struct TickerView(
        string Symbol, string Sector, string Venue, double Last, double Change, double ChangePct,
        double Bid, double Ask, double High, double Low, long Volume, int Direction);

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var localizer = Inject<DnetLocalizer>();
        var toasts = Inject<IToastService>();
        string T(string es, string en) => s.Culture.Language == "en" ? en : es;

        var rows = GenerateRows(DefaultRows);
        var rowCount = new Signal<int>(DefaultRows);
        var rowsPerFrame = new Signal<double>(300);
        var running = new Signal<bool>(true);
        var autoScroll = new Signal<bool>(false);
        var regime = new Signal<int>(0); // 0 = live, -1 = flash crash, +1 = bull rally

        // Live telemetry signals
        var fps = new Signal<double>(0);
        var frameMs = new Signal<double>(0);
        var updateMs = new Signal<double>(0);
        var ticksPerSec = new Signal<long>(0);
        var blockingMs = new Signal<double>(0);
        var mountedCells = new Signal<int>(0);
        var totalFrames = new Signal<long>(0);

        // Selected instrument + inspector signals
        var selectedIndex = 0;
        var selectedView = new Signal<TickerView>(ToView(rows[0]));
        var askLevels = new Signal<BookRow[]>(new BookRow[BookLevels]);
        var bidLevels = new Signal<BookRow[]>(new BookRow[BookLevels]);
        var spreadText = new Signal<string>("0.04 (0.03%)");
        var tape = new Signal<TapeEntry[]>(new TapeEntry[TapeLength]);

        // Mock order book trading positions (symbol -> (qty, avgPrice)) and O(1) index map for mark-to-market PnL
        var positions = new Dictionary<string, (int Qty, double AvgCost)>(StringComparer.Ordinal);
        var positionIndices = new Dictionary<string, int>(StringComparer.Ordinal);
        var realizedPnl = 0.0;
        var totalPnl = new Signal<double>(0);
        var activePosQty = new Signal<int>(0);
        var activePosAvg = new Signal<double>(0);

        // Rolling 48-candle OHLC + Volume buffers (mutated in-place, zero GC in rAF loop)
        var opens = new double[CandleCount];
        var highs = new double[CandleCount];
        var lows = new double[CandleCount];
        var closes = new double[CandleCount];
        var volumes = new double[CandleCount];
        var bidCumArr = new double[BookLevels];
        var askCumArr = new double[BookLevels];
        var ticksInCandle = 0;
        var tapeCounter = 0;

        // Simulation state
        var seed = 0x5A17C391u;
        int NextRand()
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return (int)(seed & 0x7FFFFFFF);
        }

        void SeedCandles(SamplePerson row)
        {
            var last = row.Sales ?? 100.0;
            var open = (row.Age ?? 10000) / 100.0;
            var stepVol = Math.Max(0.05, last * 0.0022);
            var cur = open;
            for (var i = 0; i < CandleCount; i++)
            {
                var pull = (last - cur) * ((i + 1.0) / CandleCount) * 0.25;
                var move = (((NextRand() % 201) - 100) / 100.0) * stepVol + pull;
                var o = cur;
                var c = i == CandleCount - 1 ? last : Math.Max(0.5, Math.Round(o + move, 2));
                var wickUp = ((NextRand() % 100) / 100.0) * stepVol * 0.7;
                var wickDn = ((NextRand() % 100) / 100.0) * stepVol * 0.7;
                opens[i] = o;
                closes[i] = c;
                highs[i] = Math.Round(Math.Max(o, c) + wickUp, 2);
                lows[i] = Math.Max(0.1, Math.Round(Math.Min(o, c) - wickDn, 2));
                volumes[i] = 200 + (NextRand() % 1800);
                cur = c;
            }

            ticksInCandle = 0;
        }

        void RebuildBookAndTape(SamplePerson row, bool pushTrade, int activeRegime)
        {
            var bid = row.MetricA;
            var ask = row.MetricB;
            var last = row.Sales ?? 100.0;
            var tickStep = last >= 10_000 ? 5.0 : last >= 500 ? 0.25 : 0.02;
            var spreadMult = activeRegime != 0 ? 2.2 : 1.0;

            var asks = new BookRow[BookLevels];
            var bids = new BookRow[BookLevels];
            var askCum = 0;
            var bidCum = 0;

            for (var i = 0; i < BookLevels; i++)
            {
                var aSize = 40 + (NextRand() % 420) + (activeRegime < 0 ? 260 : 0);
                var bSize = 40 + (NextRand() % 420) + (activeRegime > 0 ? 260 : 0);
                askCum += aSize;
                bidCum += bSize;
                askCumArr[i] = askCum;
                bidCumArr[i] = bidCum;
                asks[i] = new BookRow(Math.Round(ask + i * tickStep * spreadMult, 2), aSize, askCum, 0);
                bids[i] = new BookRow(Math.Max(0.01, Math.Round(bid - i * tickStep * spreadMult, 2)), bSize, bidCum, 0);
            }

            var maxCum = Math.Max(1, Math.Max(askCum, bidCum));
            // Display asks highest-to-lowest above the spread (standard exchange ladder).
            var asksDisplay = new BookRow[BookLevels];
            for (var i = 0; i < BookLevels; i++)
            {
                var src = asks[BookLevels - 1 - i];
                asksDisplay[i] = src with { BarPct = Math.Max(6, (int)Math.Round(src.Cumulative * 100.0 / maxCum)) };
            }

            for (var i = 0; i < BookLevels; i++)
            {
                bids[i] = bids[i] with { BarPct = Math.Max(6, (int)Math.Round(bids[i].Cumulative * 100.0 / maxCum)) };
            }

            var spread = Math.Max(0.01, ask - bid);
            var spreadPct = last > 0 ? (spread / last) * 100.0 : 0;

            TapeEntry[]? nextTape = null;
            if (pushTrade)
            {
                var current = tape.Peek();
                nextTape = new TapeEntry[TapeLength];
                var now = DateTime.UtcNow;
                var isBuy = activeRegime != 0 ? activeRegime > 0 : row.IntMetricB >= 0;
                nextTape[0] = new TapeEntry(
                    now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                    isBuy,
                    last,
                    10 + (NextRand() % 490));
                for (var i = 1; i < TapeLength; i++) nextTape[i] = current[i - 1];
            }

            Scheduler.Batch(() =>
            {
                selectedView.Value = ToView(row);
                askLevels.Value = asksDisplay;
                bidLevels.Value = bids;
                spreadText.Value = string.Format(CultureInfo.InvariantCulture, "{0:0.00} ({1:0.000}%)", spread, spreadPct);
                if (nextTape is not null) tape.Value = nextTape;
            });
        }

        void UpdatePnlSignals()
        {
            var unrealized = 0.0;
            var activeSym = rows[selectedIndex].PersonId;
            var activeQty = 0;
            var activeAvg = 0.0;
            if (positions.Count > 0)
            {
                // Lookup active symbol position directly; sum PnL across held positions.
                foreach (var kv in positions)
                {
                    if (kv.Value.Qty == 0) continue;
                    if (kv.Key == activeSym)
                    {
                        activeQty = kv.Value.Qty;
                        activeAvg = kv.Value.AvgCost;
                    }
                }
            }

            // Compute unrealized PnL for active positions by scanning our small position-index map.
            var mapQty = activeQty;
            var mapAvg = activeAvg;
            var totalUnrealized = 0.0;
            foreach (var kv in positionIndices)
            {
                var idx = kv.Value;
                if ((uint)idx >= (uint)rows.Count) continue;
                if (!positions.TryGetValue(kv.Key, out var pos) || pos.Qty == 0) continue;
                var mark = rows[idx].Sales ?? pos.AvgCost;
                totalUnrealized += (mark - pos.AvgCost) * pos.Qty;
            }

            unrealized = totalUnrealized;
            Scheduler.Batch(() =>
            {
                totalPnl.Value = Math.Round(realizedPnl + unrealized, 2);
                activePosQty.Value = mapQty;
                activePosAvg.Value = mapAvg;
            });
        }

        // Seed initial state for row 0 (NVDA)
        SeedCandles(rows[0]);
        {
            var initTape = new TapeEntry[TapeLength];
            var basePrice = rows[0].Sales ?? 138.4;
            var now = DateTime.UtcNow;
            for (var i = 0; i < TapeLength; i++)
            {
                initTape[i] = new TapeEntry(
                    now.AddSeconds(-i * 2).ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                    (i & 1) == 0,
                    Math.Round(basePrice + ((i & 1) == 0 ? 0.04 : -0.03) * i, 2),
                    50 + i * 35);
            }

            tape.Value = initTape;
        }
        RebuildBookAndTape(rows[0], pushTrade: false, activeRegime: 0);

        GridApi<SamplePerson>? gridApi = null;
        var columns = CreateColumns(api => gridApi = api);
        var options = new GridOptions<SamplePerson>
        {
            HeaderHeight = 48,
            RowHeight = RowHeight,
            GridClass = "cvs-bl-grid",
            UseVirtualization = true,
            SuppressPaginationPanel = true,
            SuppressFilterRow = false,
            EnableFilter = true,
            EnableAdvancedFilter = true,
            EnableGrouping = true,
            EnableMaximize = true,
            CheckboxSelectionColumn = false,
            SuppressRowClickSelection = false,
            RowSelectionType = RowSelectionType.Single,
            RowKeySelector = static r => r.Index ?? 0,
        };

        void SelectInstrument(RowNode<SamplePerson> node)
        {
            if (node.IsGroup || node.RowData is null) return;
            var idx = (node.RowData.Index ?? 1) - 1;
            if ((uint)idx >= (uint)rows.Count || idx == selectedIndex) return;
            selectedIndex = idx;
            SeedCandles(rows[selectedIndex]);
            RebuildBookAndTape(rows[selectedIndex], pushTrade: true, activeRegime: regime.Peek());
            UpdatePnlSignals();
            DrawCanvases(rows[selectedIndex]);
        }

        void DrawCanvases(SamplePerson row)
        {
            var dark = BrowserPreferences.IsDarkTheme();
            BrowserPreferences.DrawTradingChart(
                ChartCanvasId, opens, highs, lows, closes, volumes,
                row.MetricA, row.MetricB, row.Sales ?? 0, dark);
            BrowserPreferences.DrawOrderBookDepth(DepthCanvasId, bidCumArr, askCumArr, dark);
        }

        var grid = new BlgGrid<SamplePerson>
        {
            GridData = new(() => rows),
            GridColumns = new(columns),
            GridOptions = new(options),
            OnRowClicked = SelectInstrument,
        };

        var disposed = false;
        var updateInFlight = false;
        var strideCursor = 0;
        var shockFramesRemaining = 0;
        var shockDirection = 0;
        var updatedIndices = new HashSet<int>(2048);

        var lastTs = 0.0;
        var windowStartTs = 0.0;
        var lastInspectorTs = 0.0;
        var windowFrames = 0;
        var windowRowsUpdated = 0L;
        var windowUpdateMsSum = 0.0;
        var blockingAccumMs = 0.0;

        JSSubscription? frameSub = null;
        JSSubscription? blockingSub = null;

        SamplePerson ApplyTick(SamplePerson row, int activeRegime)
        {
            var last = row.Sales ?? 100.0;
            var volScale = Math.Max(0.01, last * 0.0014);
            double delta;
            if (activeRegime < 0)
            {
                // Flash crash: sharp downward pressure + high volatility
                delta = -(((NextRand() % 140) + 15) / 100.0) * volScale * 2.4;
            }
            else if (activeRegime > 0)
            {
                // Bull rally: sharp upward breakout
                delta = (((NextRand() % 140) + 15) / 100.0) * volScale * 2.4;
            }
            else
            {
                delta = (((NextRand() % 201) - 100) / 100.0) * volScale;
            }

            var nextPrice = Math.Max(0.50, Math.Round(last + delta, 2));
            var open = (row.Age ?? 10000) / 100.0;
            var change = Math.Round(nextPrice - open, 2);
            var changePct = open > 0 ? Math.Round(change / open * 100.0, 2) : 0;
            var halfSpread = Math.Max(0.01, Math.Round(nextPrice * (activeRegime != 0 ? 0.00045 : 0.00018), 2));
            var volumeDelta = (activeRegime != 0 ? 80 : 15) + (NextRand() % (activeRegime != 0 ? 900 : 320));

            return new SamplePerson
            {
                Index = row.Index,
                PersonId = row.PersonId,
                Company = row.Company,
                Gender = row.Gender,
                Age = row.Age,
                Sales = nextPrice,
                MetricA = Math.Max(0.01, Math.Round(nextPrice - halfSpread, 2)),
                MetricB = Math.Round(nextPrice + halfSpread, 2),
                MetricC = change,
                MetricD = changePct,
                MetricE = Math.Max(row.MetricE, nextPrice),
                MetricF = row.MetricF <= 0 ? nextPrice : Math.Min(row.MetricF, nextPrice),
                LongMetric = row.LongMetric + volumeDelta,
                IntMetricA = row.IntMetricA + 1,
                IntMetricB = nextPrice > last ? 1 : nextPrice < last ? -1 : 0,
            };
        }

        void UpdateSelectedCandle(SamplePerson row, int activeRegime)
        {
            var price = row.Sales ?? 100.0;
            var volTick = (activeRegime != 0 ? 180 : 40) + (NextRand() % 140);
            ticksInCandle++;
            if (ticksInCandle >= 16)
            {
                Array.Copy(opens, 1, opens, 0, CandleCount - 1);
                Array.Copy(highs, 1, highs, 0, CandleCount - 1);
                Array.Copy(lows, 1, lows, 0, CandleCount - 1);
                Array.Copy(closes, 1, closes, 0, CandleCount - 1);
                Array.Copy(volumes, 1, volumes, 0, CandleCount - 1);
                var prevClose = closes[CandleCount - 2];
                opens[CandleCount - 1] = prevClose;
                closes[CandleCount - 1] = price;
                highs[CandleCount - 1] = Math.Max(prevClose, price);
                lows[CandleCount - 1] = Math.Min(prevClose, price);
                volumes[CandleCount - 1] = volTick;
                ticksInCandle = 0;
            }
            else
            {
                var lastIdx = CandleCount - 1;
                closes[lastIdx] = price;
                if (price > highs[lastIdx]) highs[lastIdx] = price;
                if (price < lows[lastIdx]) lows[lastIdx] = price;
                volumes[lastIdx] += volTick;
            }
        }

        int ApplyBatchUpdates(int count, int activeRegime, out Task updateTask)
        {
            var total = rows.Count;
            if (total == 0)
            {
                updateTask = Task.CompletedTask;
                return 0;
            }

            updatedIndices.Clear();

            // 1. Always tick the selected instrument so the live chart, order book & depth stay at full refresh rate.
            if ((uint)selectedIndex < (uint)total && updatedIndices.Add(selectedIndex))
            {
                rows[selectedIndex] = ApplyTick(rows[selectedIndex], activeRegime);
                UpdateSelectedCandle(rows[selectedIndex], activeRegime);
            }

            // 2. Always tick every viewport-visible row regardless of active sort, filter or grouping.
            var packedRange = (long)BrowserPreferences.GetGridVisibleRange(HostId, RowHeight);
            var visibleStart = (int)(packedRange >> 12);
            var visibleCount = (int)(packedRange & 0xFFF);
            var viewRows = gridApi?.GetRowNodes() as IList<RowNode<SamplePerson>>;
            if (viewRows is { Count: > 0 })
            {
                var start = Math.Clamp(visibleStart, 0, viewRows.Count - 1);
                var span = visibleCount > 0 ? visibleCount + 1 : 24;
                var end = Math.Min(viewRows.Count, start + span);
                for (var v = start; v < end; v++)
                {
                    var node = viewRows[v];
                    if (node.IsGroup || node.RowData is null) continue;
                    var dataIdx = (node.RowData.Index ?? 0) - 1;
                    if ((uint)dataIdx >= (uint)total || !updatedIndices.Add(dataIdx)) continue;
                    rows[dataIdx] = ApplyTick(rows[dataIdx], activeRegime);
                }
            }

            // 3. Distribute remaining batch budget across the entire 50K-500K market.
            var remaining = count - updatedIndices.Count;
            if (remaining > 0)
            {
                var step = Math.Max(1, total / Math.Max(1, remaining));
                var cursor = strideCursor % total;
                for (var i = 0; i < remaining; i++)
                {
                    if (updatedIndices.Add(cursor))
                        rows[cursor] = ApplyTick(rows[cursor], activeRegime);
                    cursor += step;
                    if (cursor >= total) cursor -= total;
                }

                strideCursor = (strideCursor + 97) % total;
            }

            updateTask = grid.SetRowDataAsync(rows);
            return updatedIndices.Count;
        }

        void ReportError(Exception ex)
        {
            Console.Error.WriteLine($"TradingDeskPage: {ex}");
            if (!disposed && running.Peek())
                Scheduler.Batch(() => running.Value = false);
        }

        async Task ObservePendingFrameAsync(Task pendingTask, long startTicks, int appliedRows)
        {
            try
            {
                await pendingTask;
                if (!disposed)
                {
                    if (autoScroll.Peek()) BrowserPreferences.ScrollGridBy(HostId, 10);
                    var elapsedMs = Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds;
                    windowUpdateMsSum += elapsedMs;
                    windowRowsUpdated += appliedRows;
                    windowFrames++;
                }
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
            finally
            {
                updateInFlight = false;
            }
        }

        void OnFrame(double ts)
        {
            if (disposed) return;

            if (lastTs <= 0)
            {
                lastTs = ts;
                windowStartTs = ts;
                lastInspectorTs = ts;
                DrawCanvases(rows[selectedIndex]);
                return;
            }

            var dt = ts - lastTs;
            lastTs = ts;
            if (dt <= 0 || dt > 1000) return;

            if (running.Peek() && !updateInFlight)
            {
                var activeRegime = 0;
                if (shockFramesRemaining > 0)
                {
                    shockFramesRemaining--;
                    activeRegime = shockDirection;
                    if (shockFramesRemaining == 0 && regime.Peek() != 0)
                        Scheduler.Batch(() => regime.Value = 0);
                }

                var batch = Math.Max(50, (int)Math.Round(rowsPerFrame.Peek()));
                var startTicks = Stopwatch.GetTimestamp();
                var applied = ApplyBatchUpdates(batch, activeRegime, out var updateTask);
                if (updateTask.IsCompleted)
                {
                    if (updateTask.IsFaulted)
                    {
                        ReportError(updateTask.Exception!);
                    }
                    else
                    {
                        if (autoScroll.Peek()) BrowserPreferences.ScrollGridBy(HostId, 10);
                        windowUpdateMsSum += Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds;
                        windowRowsUpdated += applied;
                        windowFrames++;
                    }
                }
                else
                {
                    updateInFlight = true;
                    _ = ObservePendingFrameAsync(updateTask, startTicks, applied);
                }

                // Redraw Candlestick + Depth Canvas smoothly on every single rAF frame!
                DrawCanvases(rows[selectedIndex]);

                // Update DOM Order Book + Tape + PnL at ~16 Hz to keep DOM ultra-light while visually liquid.
                if (ts - lastInspectorTs >= 62)
                {
                    lastInspectorTs = ts;
                    tapeCounter++;
                    RebuildBookAndTape(rows[selectedIndex], pushTrade: (tapeCounter & 1) == 0, activeRegime: activeRegime);
                    if (positions.Count > 0) UpdatePnlSignals();
                }
            }

            // Telemetry HUD window (~200 ms)
            var elapsedWindow = ts - windowStartTs;
            if (elapsedWindow >= 200)
            {
                var diag = grid.GetDiagnostics();
                var seconds = elapsedWindow / 1000.0;
                var measuredFps = running.Peek() ? windowFrames / seconds : 0;
                var avgFrameMs = windowFrames > 0 ? elapsedWindow / windowFrames : 0;
                var avgUpdateMs = windowFrames > 0 ? windowUpdateMsSum / windowFrames : 0;
                var tps = running.Peek() ? (long)Math.Round(windowRowsUpdated / seconds) : 0L;
                var framesAdded = windowFrames;

                windowStartTs = ts;
                windowFrames = 0;
                windowRowsUpdated = 0;
                windowUpdateMsSum = 0;

                Scheduler.Batch(() =>
                {
                    fps.Value = measuredFps;
                    frameMs.Value = avgFrameMs;
                    updateMs.Value = avgUpdateMs;
                    ticksPerSec.Value = tps;
                    blockingMs.Value = blockingAccumMs;
                    mountedCells.Value = diag.MountedCellCount;
                    totalFrames.Value = totalFrames.Peek() + framesAdded;
                });
            }
        }

        void TriggerShock(int dir)
        {
            shockDirection = dir;
            shockFramesRemaining = 140; // ~1.2s at 120Hz or ~2.3s at 60Hz
            Scheduler.Batch(() =>
            {
                running.Value = true;
                regime.Value = dir;
            });

            if (dir < 0)
            {
                toasts.Show(new ToastConfig
                {
                    Title = T("Alerta: Flash Crash", "Alert: Flash Crash"),
                    Text = T(
                        "Oleada bajista sincronizada inyectada en todo el mercado con ampliación de spreads.",
                        "Synchronized selloff wave injected across the market with widened order book spreads."),
                    ToastType = ToastType.Danger,
                    ToastPostion = ToastPostion.BottomRight,
                    Duration = 4000,
                });
            }
            else
            {
                toasts.Show(new ToastConfig
                {
                    Title = T("Rally Alcista", "Bull Rally"),
                    Text = T(
                        "Impulso alcista sincronizado con pico de volumen en los instrumentos activos.",
                        "Synchronized upward breakout with elevated volume across active instruments."),
                    ToastType = ToastType.Success,
                    ToastPostion = ToastPostion.BottomRight,
                    Duration = 4000,
                });
            }
        }

        void PlaceMockOrder(bool isBuy)
        {
            const int orderQty = 100;
            var row = rows[selectedIndex];
            var fillPrice = isBuy ? row.MetricB : row.MetricA;
            var sym = row.PersonId;
            positionIndices[sym] = selectedIndex;

            positions.TryGetValue(sym, out var cur);
            var signedQty = isBuy ? orderQty : -orderQty;
            var nextQty = cur.Qty + signedQty;
            double nextAvg;
            if (cur.Qty == 0 || Math.Sign(cur.Qty) == Math.Sign(signedQty))
            {
                var notional = Math.Abs(cur.Qty) * cur.AvgCost + orderQty * fillPrice;
                nextAvg = nextQty == 0 ? 0 : notional / Math.Abs(nextQty);
            }
            else
            {
                var closed = Math.Min(Math.Abs(cur.Qty), orderQty);
                realizedPnl += (fillPrice - cur.AvgCost) * closed * Math.Sign(cur.Qty);
                nextAvg = nextQty == 0 ? 0 : (Math.Sign(nextQty) == Math.Sign(cur.Qty) ? cur.AvgCost : fillPrice);
            }

            if (nextQty == 0) positions.Remove(sym);
            else positions[sym] = (nextQty, Math.Round(nextAvg, 2));

            UpdatePnlSignals();

            var sideLabel = isBuy ? "BUY" : "SELL";
            toasts.Show(new ToastConfig
            {
                Title = $"{sideLabel} {orderQty} {sym}",
                Text = string.Format(
                    CultureInfo.InvariantCulture,
                    T("Orden ejecutada @ ${0:0.00} en {1}", "Order filled @ ${0:0.00} on {1}"),
                    fillPrice,
                    row.Gender),
                ToastType = isBuy ? ToastType.Success : ToastType.Warning,
                ToastPostion = ToastPostion.BottomRight,
                Duration = 3500,
            });
        }

        async Task SwitchUniverseAsync(int nextCount)
        {
            if (disposed || updateInFlight) return;
            updateInFlight = true;
            try
            {
                rows = GenerateRows(nextCount);
                selectedIndex = 0;
                shockFramesRemaining = 0;
                positions.Clear();
                positionIndices.Clear();
                realizedPnl = 0;
                blockingAccumMs = 0;

                SeedCandles(rows[0]);
                Scheduler.Batch(() =>
                {
                    rowCount.Value = nextCount;
                    regime.Value = 0;
                    blockingMs.Value = 0;
                    totalPnl.Value = 0;
                    activePosQty.Value = 0;
                    activePosAvg.Value = 0;
                });

                await grid.SetRowDataAsync(rows);
                if (!disposed)
                {
                    RebuildBookAndTape(rows[0], pushTrade: true, activeRegime: 0);
                    DrawCanvases(rows[0]);
                    var mounted = grid.GetDiagnostics().MountedCellCount;
                    Scheduler.Batch(() => mountedCells.Value = mounted);
                }
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
            finally
            {
                updateInFlight = false;
            }
        }

        OnMount(() =>
        {
            mountedCells.Value = grid.GetDiagnostics().MountedCellCount;
            DrawCanvases(rows[selectedIndex]);
            blockingSub = BrowserPreferences.ObserveBlockingTime(delta => blockingAccumMs += delta);
            frameSub = BrowserPreferences.SubscribeFrames(OnFrame);
        });

        OnCleanup(() =>
        {
            disposed = true;
            frameSub?.Dispose();
            frameSub = null;
            blockingSub?.Dispose();
            blockingSub = null;
        });

        Node SizeButton(string id, string label, int target) =>
            Button(Type("button"), Id(id),
                Class(() => rowCount.Value == target ? "grid-perf-btn active" : "grid-perf-btn"),
                OnClick(() => _ = SwitchUniverseAsync(target)),
                label);

        var levelIndices = new int[BookLevels];
        for (var i = 0; i < BookLevels; i++) levelIndices[i] = i;
        var tapeIndices = new int[TapeLength];
        for (var i = 0; i < TapeLength; i++) tapeIndices[i] = i;

        var content = Div(Class("td-shell"),
            // Top Telemetry HUD
            Div(Class("td-hud"),
                Div(Id("td-status-badge"),
                    Class(() => !running.Value ? "td-status-card paused"
                        : regime.Value < 0 ? "td-status-card crash"
                        : regime.Value > 0 ? "td-status-card rally"
                        : "td-status-card"),
                    Span(Class("td-dot")),
                    Span(Text(() => !running.Value ? T("Pausado", "Paused")
                        : regime.Value < 0 ? "FLASH CRASH"
                        : regime.Value > 0 ? "BULL RALLY"
                        : "LIVE STREAM"))),
                Div(Class(() => fps.Value >= 55 ? "td-kpi td-kpi-up" : "td-kpi td-kpi-warn"),
                    Span(Class("td-kpi-label"), "FPS"),
                    Span(Id("td-fps-value"), Class("td-kpi-value"), Text(() => fps.Value.ToString("0.0", CultureInfo.InvariantCulture)))),
                Kpi(() => T("Frame / C#", "Frame / C#"),
                    () => string.Format(CultureInfo.InvariantCulture, "{0:0.0} / {1:0.00} ms", frameMs.Value, updateMs.Value),
                    "td-frame-ms"),
                Kpi(() => T("Ticks / seg", "Ticks / sec"),
                    () => localizer.Culture.FormatInteger(ticksPerSec.Value, grouped: true),
                    "td-ticks-sec"),
                Div(Class(() => blockingMs.Value <= 1.0 ? "td-kpi td-kpi-up" : "td-kpi td-kpi-warn"),
                    Span(Class("td-kpi-label"), Text(() => T("Bloqueo hilo", "Blocking"))),
                    Span(Id("td-blocking-ms"), Class("td-kpi-value"),
                        Text(() => string.Format(CultureInfo.InvariantCulture, "{0:0.0} ms", blockingMs.Value)))),
                Kpi(() => T("Celdas DOM", "DOM Cells"),
                    () => localizer.Culture.FormatInteger(mountedCells.Value, grouped: true),
                    "td-mounted-cells"),
                Div(Class(() => totalPnl.Value > 0 ? "td-kpi td-kpi-up" : totalPnl.Value < 0 ? "td-kpi td-kpi-down" : "td-kpi"),
                    Span(Class("td-kpi-label"), Text(() => T("PnL Sesión", "Session PnL"))),
                    Span(Id("td-session-pnl"), Class("td-kpi-value"),
                        Text(() => (totalPnl.Value >= 0 ? "+$" : "-$") + Math.Abs(totalPnl.Value).ToString("N2", CultureInfo.InvariantCulture))))),

            // Interactive Stress Control Bar (DnetButton + DnetSlider + Universe presets)
            Div(Class("td-controls"),
                Div(Class("td-control-group"),
                    new DnetButton
                    {
                        Size = DnetButtonSize.Small,
                        Variant = new(() => running.Value ? DnetButtonVariant.Filled : DnetButtonVariant.Outlined),
                        OnClick = () => running.Value = !running.Peek(),
                        Attributes = [Id("td-toggle-run")],
                        ChildContent = new Slot(() => Text(() => running.Value ? T("Pausar", "Pause") : T("Reanudar", "Resume"))),
                    },
                    new DnetButton
                    {
                        Size = DnetButtonSize.Small,
                        Variant = DnetButtonVariant.Outlined,
                        OnClick = () => TriggerShock(-1),
                        Attributes = [Id("td-flash-crash"), Class("td-btn-crash")],
                        ChildContent = new Slot(() => Text(() => "⚡ Flash Crash")),
                    },
                    new DnetButton
                    {
                        Size = DnetButtonSize.Small,
                        Variant = DnetButtonVariant.Outlined,
                        OnClick = () => TriggerShock(1),
                        Attributes = [Id("td-bull-rally"), Class("td-btn-rally")],
                        ChildContent = new Slot(() => Text(() => "▲ Bull Rally")),
                    },
                    new DnetButton
                    {
                        Size = DnetButtonSize.Small,
                        Variant = new(() => autoScroll.Value ? DnetButtonVariant.Filled : DnetButtonVariant.Outlined),
                        OnClick = () => autoScroll.Value = !autoScroll.Peek(),
                        Attributes = [Id("td-auto-scroll")],
                        ChildContent = new Slot(() => Text(() => autoScroll.Value ? "Auto-Scroll: ON" : "Auto-Scroll: OFF")),
                    },
                    new DnetButton
                    {
                        Size = DnetButtonSize.Small,
                        Variant = DnetButtonVariant.Outlined,
                        OnClick = () => _ = SwitchUniverseAsync(rowCount.Peek()),
                        Attributes = [Id("td-reset")],
                        ChildContent = new Slot(() => Text(() => T("Reiniciar", "Reset"))),
                    }),
                Div(Class("td-control-group"),
                    Span(Class("td-control-label"), Text(() => T("Mercado:", "Universe:"))),
                    SizeButton("td-size-50k", "50K", 50_000),
                    SizeButton("td-size-100k", "100K", 100_000),
                    SizeButton("td-size-250k", "250K", 250_000),
                    SizeButton("td-size-500k", "500K", 500_000)),
                Div(Class("td-slider-wrap"),
                    Span(Class("td-control-label"), Text(() => T("Carga:", "Load:"))),
                    new DnetSlider
                    {
                        Value = rowsPerFrame,
                        Min = 50,
                        Max = 2000,
                        Step = 50,
                        Color = DnetSliderColor.Primary,
                        AriaLabel = new(() => T("Ticks por frame", "Ticks per frame")),
                        Attributes = [Id("td-intensity-slider")],
                    },
                    Span(Id("td-intensity-readout"), Class("td-slider-readout"),
                        Text(() => string.Format(CultureInfo.InvariantCulture, "{0:N0}/f", rowsPerFrame.Value))))),

            // Split Workspace: Left BlgGrid Blotter + Right Live Terminal Inspector
            Div(Class("td-workspace"),
                Div(Class("td-grid-pane"),
                    Div(Id(HostId), Class("td-grid-host"), grid)),

                El("aside", Class("td-inspector"), Attr("aria-label", () => T("Inspector de instrumento activo", "Active instrument inspector")),
                    // 1. Selected Ticker + Candlestick Canvas
                    Section(Class("td-panel"),
                        Div(Class("td-ticker-head"),
                            Div(
                                Div(Id("td-active-symbol"), Class("td-ticker-symbol"), Text(() => selectedView.Value.Symbol)),
                                Div(Class("td-ticker-meta"), Text(() => $"{selectedView.Value.Sector} · {selectedView.Value.Venue}"))),
                            Div(Class("td-ticker-price-col"),
                                Div(Id("td-active-price"),
                                    Class(() => selectedView.Value.Direction > 0 ? "td-ticker-price up" : selectedView.Value.Direction < 0 ? "td-ticker-price down" : "td-ticker-price"),
                                    Text(() => "$" + selectedView.Value.Last.ToString("N2", CultureInfo.InvariantCulture))),
                                Span(Class(() => selectedView.Value.Change >= 0 ? "td-ticker-delta up" : "td-ticker-delta down"),
                                    Text(() => string.Format(
                                        CultureInfo.InvariantCulture,
                                        "{0}{1:0.00} ({0}{2:0.00}%)",
                                        selectedView.Value.Change >= 0 ? "+" : "",
                                        selectedView.Value.Change,
                                        selectedView.Value.ChangePct))))),
                        El("canvas", Id(ChartCanvasId), Class("td-chart-canvas"),
                            Attr("aria-label", () => T("Gráfico de velas y volumen en tiempo real", "Real-time candlestick and volume chart"))),
                        Div(Class("td-mini-stats"),
                            Div(Span(Class("td-mini-stat-label"), "High"),
                                Span(Class("td-mini-stat-val"), Text(() => "$" + selectedView.Value.High.ToString("N2", CultureInfo.InvariantCulture)))),
                            Div(Span(Class("td-mini-stat-label"), "Low"),
                                Span(Class("td-mini-stat-val"), Text(() => "$" + selectedView.Value.Low.ToString("N2", CultureInfo.InvariantCulture)))),
                            Div(Span(Class("td-mini-stat-label"), "Volume"),
                                Span(Class("td-mini-stat-val"), Text(() => localizer.Culture.FormatInteger(selectedView.Value.Volume, grouped: true)))))),

                    // 2. Order Book Ladder + Market Depth Curve
                    Section(Class("td-panel"),
                        Div(Class("td-section-head"),
                            Span(Text(() => T("Libro de Órdenes (L2)", "Order Book (L2)"))),
                            Span(Text(() => T("Profundidad en vivo", "Live Depth")))),
                        Div(Class("td-book-cols"),
                            Span(Text(() => T("Precio", "Price"))),
                            Span(Text(() => T("Tamaño", "Size"))),
                            Span(Text(() => T("Acum.", "Total")))),
                        Div(Class("td-book-rows"),
                            Each(() => levelIndices, static i => i, i =>
                                Div(Class("td-book-row ask"),
                                    Span(Class("td-book-bar"), Style(() => "width:" + askLevels.Value[i].BarPct.ToString(CultureInfo.InvariantCulture) + "%")),
                                    Span(Class("td-book-price"), Text(() => askLevels.Value[i].Price.ToString("0.00", CultureInfo.InvariantCulture))),
                                    Span(Text(() => askLevels.Value[i].Size.ToString(CultureInfo.InvariantCulture))),
                                    Span(Text(() => askLevels.Value[i].Cumulative.ToString(CultureInfo.InvariantCulture)))))),
                        Div(Class("td-book-spread"),
                            Span("SPREAD"),
                            Span(Id("td-spread-val"), Text(() => spreadText.Value))),
                        Div(Class("td-book-rows"),
                            Each(() => levelIndices, static i => i, i =>
                                Div(Class("td-book-row bid"),
                                    Span(Class("td-book-bar"), Style(() => "width:" + bidLevels.Value[i].BarPct.ToString(CultureInfo.InvariantCulture) + "%")),
                                    Span(Class("td-book-price"), Text(() => bidLevels.Value[i].Price.ToString("0.00", CultureInfo.InvariantCulture))),
                                    Span(Text(() => bidLevels.Value[i].Size.ToString(CultureInfo.InvariantCulture))),
                                    Span(Text(() => bidLevels.Value[i].Cumulative.ToString(CultureInfo.InvariantCulture)))))),
                        El("canvas", Id(DepthCanvasId), Class("td-depth-canvas"),
                            Attr("aria-label", () => T("Curva de profundidad del libro de órdenes", "Order book cumulative depth curve")))),

                    // 3. Quick Order Execution Ticket + Live Tape
                    Section(Class("td-panel"),
                        Div(Class("td-section-head"),
                            Span(Text(() => T("Ejecución Rápida", "Quick Execution"))),
                            Span(Id("td-active-pos"), Text(() => activePosQty.Value == 0
                                ? T("Sin posición", "Flat")
                                : string.Format(CultureInfo.InvariantCulture, "{0:+#;-#} @ ${1:0.00}", activePosQty.Value, activePosAvg.Value)))),
                        Div(Class("td-ticket-actions"),
                            new DnetButton
                            {
                                Size = DnetButtonSize.Small,
                                Variant = DnetButtonVariant.Filled,
                                OnClick = () => PlaceMockOrder(isBuy: true),
                                Attributes = [Id("td-buy-btn"), Class("td-btn-buy")],
                                ChildContent = new Slot(() => Text(() => T("COMPRAR 100", "BUY 100"))),
                            },
                            new DnetButton
                            {
                                Size = DnetButtonSize.Small,
                                Variant = DnetButtonVariant.Filled,
                                OnClick = () => PlaceMockOrder(isBuy: false),
                                Attributes = [Id("td-sell-btn"), Class("td-btn-sell")],
                                ChildContent = new Slot(() => Text(() => T("VENDER 100", "SELL 100"))),
                            }),
                        Div(Class("td-section-head"),
                            Span(Text(() => T("Cinta de Ejecuciones", "Recent Trades"))),
                            Span(Text(() => selectedView.Value.Symbol))),
                        Div(Class("td-tape"),
                            Each(() => tapeIndices, static i => i, i =>
                                Div(Class("td-tape-row"),
                                    Span(Text(() => tape.Value[i].Time)),
                                    Span(Class(() => tape.Value[i].IsBuy ? "td-tape-buy" : "td-tape-sell"),
                                        Text(() => tape.Value[i].Price.ToString("0.00", CultureInfo.InvariantCulture))),
                                    Span(Text(() => tape.Value[i].Size.ToString(CultureInfo.InvariantCulture))))))))),

            Span(Id("td-frames-counter"), Style("display:none"), Text(() => totalFrames.Value.ToString(CultureInfo.InvariantCulture))));

        return new DemoPage
        {
            Actions = new Slot(() => new DemoInsightButton { Insight = DemoInsights.TradingDesk }.Render()),
            Id = "demo-trading-desk",
            Fill = true,
            Title = () => T("Terminal de Trading en Tiempo Real", "Live Real-Time Trading Terminal"),
            Category = () => T("Demos de Alto Estrés", "High-Stress Demos"),
            Description = () => T(
                "100.000–500.000 instrumentos transmitiendo hasta 120 FPS en C# AOT + NetWasm.UI: haz clic en cualquier fila para cambiar el gráfico de velas, libro de órdenes L2, curva de profundidad y lanzar órdenes o shocks de mercado sin bloquear el hilo principal.",
                "100,000–500,000 instruments streaming at up to 120 FPS in C# AOT + NetWasm.UI: click any row to switch the live candlestick chart, L2 order book, depth curve, and trigger mock orders or market shocks with zero main-thread blocking."),
            Badge = () => "C# AOT · 120 FPS",
            ChildContent = new Slot(() => content),
        }.Render();
    }

    private static TickerView ToView(SamplePerson r) => new(
        r.PersonId, r.Company, r.Gender, r.Sales ?? 0, r.MetricC, r.MetricD,
        r.MetricA, r.MetricB, r.MetricE, r.MetricF, r.LongMetric, r.IntMetricB);

    private static Node Kpi(Func<string> label, Func<string> value, string valueId) =>
        Div(Class("td-kpi"),
            Span(Class("td-kpi-label"), Text(label)),
            Span(Id(valueId), Class("td-kpi-value"), Text(value)));

    private static List<SamplePerson> GenerateRows(int count)
    {
        var list = new List<SamplePerson>(count);
        for (var i = 0; i < count; i++)
        {
            var id = i + 1;
            string symbol;
            string sector;
            string venue;
            double open;

            if (i < Flagships.Length)
            {
                var f = Flagships[i];
                symbol = f.Symbol;
                sector = f.Sector;
                venue = f.Venue;
                open = f.Open;
            }
            else
            {
                symbol = Prefixes[i % Prefixes.Length] + id.ToString("D5", CultureInfo.InvariantCulture);
                sector = Sectors[i % Sectors.Length];
                venue = Venues[i % Venues.Length];
                open = (1800 + (i * 83 % 52000) + (i % 97)) / 100.0;
            }

            var halfSpread = Math.Max(0.01, Math.Round(open * 0.00018, 2));
            list.Add(new SamplePerson
            {
                Index = id,
                PersonId = symbol,
                Company = sector,
                Gender = venue,
                Age = (int)Math.Round(open * 100.0),
                Sales = open,
                MetricA = Math.Max(0.01, Math.Round(open - halfSpread, 2)),
                MetricB = Math.Round(open + halfSpread, 2),
                MetricC = 0,
                MetricD = 0,
                MetricE = open,
                MetricF = open,
                LongMetric = 25_000L + (i * 193L % 1_800_000L),
                IntMetricA = 0,
                IntMetricB = 0,
            });
        }

        return list;
    }

    private static List<GridColumn<SamplePerson>> CreateColumns(Action<GridApi<SamplePerson>> captureApi)
    {
        static string TrendStyle(CellParams<SamplePerson> p) => p.RowData!.IntMetricB switch
        {
            > 0 => "color:#10b981;font-weight:700;font-variant-numeric:tabular-nums;",
            < 0 => "color:#ef4444;font-weight:700;font-variant-numeric:tabular-nums;",
            _ => "font-weight:600;font-variant-numeric:tabular-nums;",
        };

        static string SignedStyle(CellParams<SamplePerson> p) => p.RowData!.MetricC switch
        {
            > 0 => "color:#10b981;font-weight:600;font-variant-numeric:tabular-nums;",
            < 0 => "color:#ef4444;font-weight:600;font-variant-numeric:tabular-nums;",
            _ => "font-variant-numeric:tabular-nums;",
        };

        static string TabularStyle(CellParams<SamplePerson> _) => "font-variant-numeric:tabular-nums;";

        var cols = new List<GridColumn<SamplePerson>>(12);
        void Add(string header, string field, int width, Func<SamplePerson, object> read,
            CellDataType type = CellDataType.Number, bool sortable = true, bool filter = true,
            bool group = false, bool isDecimal = false, Func<CellParams<SamplePerson>, string>? styleFn = null)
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
                CellStyleFn = styleFn,
                CellDataType = type,
                IsDecimalCellDataType = isDecimal,
                Sortable = sortable,
                EnableSimpleFilter = filter,
                EnableAdvancedFilter = filter,
                ShowGroupingButtons = group,
            });
        }

        Add("Symbol", "Symbol", 175, static r => r.PersonId, CellDataType.Text, styleFn: static _ => "font-weight:700;");
        Add("Last", "Last", 165, static r => r.Sales!, CellDataType.Number, isDecimal: true, styleFn: TrendStyle);
        Add("Change", "Change", 160, static r => r.MetricC, CellDataType.Number, isDecimal: true, styleFn: SignedStyle);
        Add("Chg %", "ChangePct", 155, static r => r.MetricD, CellDataType.Number, isDecimal: true, styleFn: SignedStyle);
        Add("Bid", "Bid", 160, static r => r.MetricA, CellDataType.Number, isDecimal: true, styleFn: TabularStyle);
        Add("Ask", "Ask", 160, static r => r.MetricB, CellDataType.Number, isDecimal: true, styleFn: TabularStyle);
        Add("Volume", "Volume", 185, static r => r.LongMetric, CellDataType.Number, styleFn: TabularStyle);
        Add("Sector", "Sector", 215, static r => r.Company, CellDataType.Text, group: true);
        Add("Venue", "Venue", 195, static r => r.Gender, CellDataType.Text, group: true);
        Add("High", "High", 160, static r => r.MetricE, CellDataType.Number, isDecimal: true, styleFn: TabularStyle);
        Add("Low", "Low", 160, static r => r.MetricF, CellDataType.Number, isDecimal: true, styleFn: TabularStyle);
        Add("Ticks", "Ticks", 155, static r => r.IntMetricA, CellDataType.Number, styleFn: TabularStyle);
        return cols;
    }
}
