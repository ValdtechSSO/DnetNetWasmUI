using System;
using System.Collections.Generic;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.TraceViewer;

internal enum LoadPhase
{
    Idle, Reading, Ready,
}

internal sealed record ThreadInfo(int Index, long Id, string Label, double Ms, double ManagedMs);

internal sealed record TraceInfo(
    string Name, string StartUtc, double DurationMs, double Events, double Samples, double Stacks, double Frames, double CallNodes,
    double Unresolved, double Methods, double Modules, double Processors, double PointerSize, double ProcessId, double IntervalMs,
    double Gen0, double Gen1, double Gen2, double Pauses, double PauseMs, double LongestPauseMs, double AllocatedBytes, bool Complete,
    double Bytes, double ParseMs, double BuildMs, double TotalMs, ThreadInfo[] Threads);

internal sealed record ReadProgress(string Name, double Bytes, double Total, double Events, double Samples, double Methods, double Ms);

/// <summary>What the current thread, time range and mode add up to, and how long the engine took to answer.</summary>
internal sealed record Selection(double Ms, double Samples, double EngineMs);

internal sealed record MethodRow(int Id, string Name, string Module, byte Category, double SelfMs, double TotalMs, double SelfShare, double TotalShare);

internal sealed record TreeRow(int Node, int Depth, int Method, double TotalMs, double SelfMs, bool HasCallees, bool Open);

internal sealed record Neighbour(int Method, double Ms);

internal sealed record MethodDetail(int Method, Neighbour[] Callers, Neighbour[] Callees);

internal sealed record Allocation(string Type, double Bytes);

/// <summary>
/// The application's state, as signals. The engine lives in a worker: traceviewer.mjs forwards what it says as
/// (kind, text, numbers) messages, read here, and the choices the user makes go back through <see cref="TraceBrowser"/>.
/// </summary>
internal sealed class TraceStore
{
    private const char Unit = '\u001f', Record = '\u001e';
    private readonly Ui ui;

    public TraceStore(Ui ui, string theme)
    {
        this.ui = ui;
        Theme = new Signal<string>(theme == "light" ? "light" : "dark");
    }

    public Signal<string> Theme { get; }
    public Signal<LoadPhase> Phase { get; } = new(LoadPhase.Idle);
    public Signal<string> Error { get; } = new("");
    public Signal<ReadProgress?> Progress { get; } = new(null);
    public Signal<TraceInfo?> Trace { get; } = new(null);

    // ---- what the user chose
    public Signal<string?> View { get; } = new("flame");
    public Signal<int> Thread { get; } = new(-1);
    public Signal<double> RangeFrom { get; } = new(0);
    public Signal<double> RangeTo { get; } = new(0);
    public Signal<bool> ManagedOnly { get; } = new(false);
    public Signal<int> SelectedMethod { get; } = new(-1);
    public Signal<string> SearchText { get; } = new("");

    // ---- what the engine answered
    public Signal<Selection> Selection { get; } = new(new Selection(0, 0, 0));
    public Signal<List<MethodRow>> Hot { get; } = new(new List<MethodRow>());
    public Signal<List<TreeRow>> Tree { get; } = new(new List<TreeRow>());
    public Signal<MethodDetail?> Detail { get; } = new(null);
    public Signal<List<Allocation>> Allocations { get; } = new(new List<Allocation>());
    public Signal<int> SearchMatches { get; } = new(-1);
    public Signal<bool> Zoomed { get; } = new(false);

    public string[] MethodNames { get; private set; } = [];
    public string[] MethodModules { get; private set; } = [];
    public byte[] MethodCategories { get; private set; } = [];
    private Dictionary<int, MethodRow> hotById = new();

    public bool HasRange => RangeTo.Value > RangeFrom.Value;

    public string MethodName(int method) => ui.Method(method, MethodNames);

    public byte Category(int method) => method >= 0 && method < MethodCategories.Length ? MethodCategories[method] : (byte)1;

    /// <summary>The method's time in the current selection, if it has any.</summary>
    public MethodRow? Find(int method) => hotById.TryGetValue(method, out var row) ? row : null;

    public void Close()
    {
        TraceBrowser.CloseTrace();
        Phase.Value = LoadPhase.Idle;
        Trace.Value = null;
        Progress.Value = null;
        Error.Value = "";
    }

    /// <summary>A message from traceviewer.mjs. It arrives outside the framework's event handlers, so writes are batched here.</summary>
    public void Receive(string kind, string text, double[] n) => Scheduler.Batch(() =>
    {
        switch (kind)
        {
            case "reading":
                Error.Value = "";
                Trace.Value = null;
                Progress.Value = new ReadProgress(text, 0, n[0], 0, 0, 0, 0);
                Phase.Value = LoadPhase.Reading;
                break;
            case "progress":
                Progress.Value = new ReadProgress(text, n[0], n[1], n[2], n[3], n[4], n[5]);
                break;
            case "names":
                MethodNames = text.Split(Record);
                MethodCategories = Array.ConvertAll(n, value => (byte)value);
                break;
            case "modules":
                MethodModules = text.Split(Record);
                break;
            case "allocations":
            {
                var types = text.Length == 0 ? [] : text.Split(Record);
                var list = new List<Allocation>(types.Length);
                for (var i = 0; i < types.Length && i < n.Length; i++) list.Add(new Allocation(types[i], n[i]));
                list.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
                Allocations.Value = list;
                break;
            }
            case "loaded":
                Loaded(text.Split(Unit), n);
                break;
            case "result":
                Result(n);
                break;
            case "tree":
                Tree.Value = ReadTree(n, 0, n.Length / 6);
                break;
            case "method":
                ReadDetail(n);
                break;
            case "pick":
                SelectedMethod.Value = (int)n[0];
                break;
            case "range":
                RangeFrom.Value = n[0];
                RangeTo.Value = n[1];
                break;
            case "thread":
                Thread.Value = (int)n[0];
                break;
            case "zoom":
                Zoomed.Value = n[0] > 0;
                break;
            case "error":
                Phase.Value = LoadPhase.Idle;
                Trace.Value = null;
                Progress.Value = null;
                Error.Value = text;
                break;
        }
    });

    private void Loaded(string[] texts, double[] n)
    {
        const int Fixed = 25;
        var threads = new ThreadInfo[(n.Length - Fixed) / 3];
        for (var i = 0; i < threads.Length; i++)
        {
            var at = Fixed + i * 3;
            threads[i] = new ThreadInfo(i, (long)n[at], texts.Length > i + 2 ? texts[i + 2] : "", n[at + 1], n[at + 2]);
        }

        // A new trace starts from the whole picture.
        View.Value = "flame";
        Thread.Value = -1;
        RangeFrom.Value = 0;
        RangeTo.Value = 0;
        ManagedOnly.Value = false;
        SelectedMethod.Value = -1;
        SearchText.Value = "";
        SearchMatches.Value = -1;
        Detail.Value = null;
        Zoomed.Value = false;
        Hot.Value = new List<MethodRow>();
        Tree.Value = new List<TreeRow>();
        hotById = new Dictionary<int, MethodRow>();
        Selection.Value = new Selection(0, 0, 0);
        Error.Value = "";
        Progress.Value = null;
        Trace.Value = new TraceInfo(texts[0], texts[1], n[0], n[1], n[2], n[3], n[4], n[5], n[6], n[7], n[8], n[9], n[10], n[11], n[12],
            n[13], n[14], n[15], n[16], n[17], n[18], n[19], n[20] > 0, n[21], n[22], n[23], n[24], threads);
        Phase.Value = LoadPhase.Ready;
    }

    // (ms, samples, engine ms, hot methods, tree rows), then the methods as triples and the tree rows as sextuples.
    private void Result(double[] n)
    {
        var total = n[0];
        int methods = (int)n[3], rows = (int)n[4];
        var hot = new List<MethodRow>(methods);
        var byId = new Dictionary<int, MethodRow>(methods);
        for (var i = 0; i < methods; i++)
        {
            var at = 5 + i * 3;
            var id = (int)n[at];
            var row = new MethodRow(id, MethodName(id), id < MethodModules.Length ? MethodModules[id] : "", Category(id), n[at + 1], n[at + 2],
                total > 0 ? n[at + 1] / total * 100 : 0, total > 0 ? n[at + 2] / total * 100 : 0);
            hot.Add(row);
            byId[id] = row;
        }

        hot.Sort((a, b) => b.SelfMs.CompareTo(a.SelfMs));
        hotById = byId;
        Selection.Value = new Selection(total, n[1], n[2]);
        Hot.Value = hot;
        Tree.Value = ReadTree(n, 5 + methods * 3, rows);
    }

    private static List<TreeRow> ReadTree(double[] n, int from, int rows)
    {
        var list = new List<TreeRow>(rows);
        for (var i = 0; i < rows; i++)
        {
            var at = from + i * 6;
            var flags = (int)n[at + 5];
            list.Add(new TreeRow((int)n[at], (int)n[at + 1], (int)n[at + 2], n[at + 3], n[at + 4], (flags & 1) != 0, (flags & 2) != 0));
        }

        return list;
    }

    // The method, then (kind, method, ms) triples: kind 0 its callers, 1 what it calls.
    private void ReadDetail(double[] n)
    {
        if ((int)n[0] != SelectedMethod.Peek()) return;
        var callers = new List<Neighbour>();
        var callees = new List<Neighbour>();
        for (var at = 1; at + 2 < n.Length; at += 3) (n[at] == 0 ? callers : callees).Add(new Neighbour((int)n[at + 1], n[at + 2]));
        Detail.Value = new MethodDetail((int)n[0], callers.ToArray(), callees.ToArray());
    }
}
