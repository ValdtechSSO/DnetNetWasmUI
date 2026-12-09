using System;
using System.Runtime.InteropServices.JavaScript;

namespace RushHour.Engine;

public static partial class Transit
{
    // Station zero is Central. The second loop opens at 10,000 passengers.
    private static readonly int[][] Lines = [[0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11], [0, 12, 13, 14, 5, 15, 16, 17]];
    private static readonly int[] Loads = new int[18];
    private static byte[] locations = [];
    private static byte[] destinations = [];
    private static int[,] openRoutes = new int[0, 0], divertedRoutes = new int[0, 0];
    private static int stations, cursor;
    private static long trips, diversions;
    private static readonly int[] sample = new int[24];
    private static uint seed;

    private static int Next(int limit)
    {
        seed = unchecked(seed * 1664525u + 1013904223u);
        return (int)((seed >> 8) % limit);
    }

    private static int Destination(int from, bool closed)
    {
        var first = closed ? 1 : 0;
        var candidate = first + Next(stations - first - 1);
        return candidate >= from ? candidate + 1 : candidate;
    }

    // Breadth-first first-hop table, rebuilt only when the network expands or restarts.
    private static int[,] Routes(bool closed)
    {
        var edges = new bool[stations, stations];
        for (var l = 0; l < (stations == 12 ? 1 : 2); l++)
        {
            var line = Lines[l];
            for (var i = 0; i < line.Length; i++)
            {
                var a = line[i];
                var b = line[(i + 1) % line.Length];
                if (closed && b == 0) b = line[1]; // Trains pass Central without stopping.
                edges[a, b] = edges[b, a] = true;
            }
        }
        var result = new int[stations, stations];
        for (var start = 0; start < stations; start++)
        {
            var queue = new int[stations];
            var visited = new bool[stations];
            queue[0] = start;
            visited[start] = true;
            var tail = 1;
            for (var head = 0; head < tail; head++)
            {
                var here = queue[head];
                for (var next = 0; next < stations; next++)
                {
                    if (visited[next] || !edges[here,next] || (closed && next == 0)) continue;
                    visited[next] = true;
                    queue[tail++] = next;
                    result[start,next] = here == start ? next : result[start,here];
                }
            }
        }
        return result;
    }

    private static void Reset(int population)
    {
        stations = population < 10_000 ? 12 : 18;
        seed = 41;
        trips = diversions = 0;
        cursor = 1;
        Array.Clear(Loads);
        openRoutes = Routes(false);
        divertedRoutes = Routes(true);
        locations = new byte[population];
        destinations = new byte[population];
        for (var i = 0; i < population; i++)
        {
            var from = i == 0 ? 11 : Next(stations);
            locations[i] = (byte)from;
            destinations[i] = (byte)(i == 0 ? 1 : Destination(from, false));
            Loads[from]++;
        }
    }

    private static int Move(int id, bool closed)
    {
        int from = locations[id], to = destinations[id];
        var diverted = closed && (to == 0 || openRoutes[from,to] == 0);
        if (closed && to == 0) destinations[id] = (byte)(to = 1 + Next(stations - 1));
        if (to == from) destinations[id] = (byte)(to = Destination(from, closed));
        var next = (closed ? divertedRoutes : openRoutes)[from,to];
        Loads[from]--;
        Loads[next]++;
        locations[id] = (byte)next;
        if (diverted) diversions++;
        if (next == to)
        {
            trips++;
            destinations[id] = (byte)Destination(next, closed);
        }
        return from * Loads.Length + next;
    }

    [JSExport("advance")]
    public static string Advance(int population, int moves, bool closed, bool moveAna)
    {
        if (population is < 2 or > 1_000_000) throw new ArgumentOutOfRangeException(nameof(population));
        if (locations.Length != population) Reset(population);
        Array.Fill(sample, -1);
        var stride = Math.Max(1, moves / sample.Length);
        var sampled = 0;
        for (var i = 0; i < moves; i++)
        {
            var hop = Move(cursor++, closed);
            if (sampled < sample.Length && i % stride == 0) sample[sampled++] = hop;
            if (cursor == population) cursor = 1;
        }
        if (moveAna) Move(0, closed);
        return $"{population}|{locations[0]}|{destinations[0]}|{trips}|{diversions}|{string.Join(",", Loads)}|{string.Join(",", sample)}";
    }
}
