using System;
using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using System.Text;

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
    private static readonly int[] flows = new int[18 * 18];   // hops over each directed track this call
    private static readonly StringBuilder output = new(4096);
    // Where the city works and where it sleeps: mornings pull passengers downtown, evenings send them home.
    private static readonly int[] Downtown = [0, 1, 5, 11, 15];
    private static readonly int[] Homes = [3, 4, 7, 8, 9, 13, 14, 16, 17];
    private static uint seed;
    private static double hour = 7;

    private static int Next(int limit)
    {
        seed = unchecked(seed * 1664525u + 1013904223u);
        return (int)((seed >> 8) % limit);
    }

    private static int Destination(int from, bool closed)
    {
        // Rush hours bias the trips: 7–10 h towards downtown, 17–20 h towards the homes. Otherwise any station.
        var pool = hour is >= 7 and < 10 ? Downtown : hour is >= 17 and < 20 ? Homes : null;
        if (pool is not null && Next(100) < 60)
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var pick = pool[Next(pool.Length)];
                if (pick != from && pick < stations && !(closed && pick == 0)) return pick;
            }
        }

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
        flows[from * Loads.Length + next]++;
        locations[id] = (byte)next;
        if (diverted) diversions++;
        if (next == to)
        {
            trips++;
            destinations[id] = (byte)Destination(next, closed);
        }
        return from * Loads.Length + next;
    }

    /// <summary>
    /// Moves <paramref name="moves"/> passengers one stop each at simulated <paramref name="hourOfDay"/> and reports
    /// "population|ana|anaDestination|trips|diversions|loads|flows|computeMs|anaFrom": the loads per station, the hops over each
    /// directed track as "track:count" pairs (only the non-zero ones) and the C# time the moves took.
    /// </summary>
    [JSExport("advance")]
    public static string Advance(int population, int moves, bool closed, bool moveAna, double hourOfDay)
    {
        if (population is < 2 or > 1_000_000) throw new ArgumentOutOfRangeException(nameof(population));
        if (locations.Length != population) Reset(population);
        hour = hourOfDay % 24;
        Array.Clear(flows);
        var started = Stopwatch.GetTimestamp();
        for (var i = 0; i < moves; i++)
        {
            Move(cursor++, closed);
            if (cursor == population) cursor = 1;
        }

        var anaFrom = locations[0];
        if (moveAna) Move(0, closed);
        var computeMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        var b = output.Clear();
        b.Append(population).Append('|').Append(locations[0]).Append('|').Append(destinations[0]).Append('|')
            .Append(trips).Append('|').Append(diversions).Append('|');
        for (var i = 0; i < Loads.Length; i++)
        {
            if (i > 0) b.Append(',');
            b.Append(Loads[i]);
        }

        b.Append('|');
        var firstFlow = true;
        for (var i = 0; i < flows.Length; i++)
        {
            if (flows[i] == 0) continue;
            if (!firstFlow) b.Append(';');
            b.Append(i).Append(':').Append(flows[i]);
            firstFlow = false;
        }

        b.Append('|').Append(Math.Round(computeMs, 3).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('|').Append(anaFrom);
        return b.ToString();
    }
}
