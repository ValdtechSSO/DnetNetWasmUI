using System;
using System.Globalization;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>A flight's state as the radar, the chips and the grid show it.</summary>
internal enum FlightStatus : byte
{
    EnRoute = 0,
    Delayed = 1,
    Alert = 2,      // inside the storm
    Conflict = 3,   // closer than the separation minimum to another flight at the same level
}

/// <summary>An airport the simulation flies between.</summary>
internal readonly record struct Airport(string Code, string City, double Lat, double Lon, int Weight);

/// <summary>
/// The air traffic simulation behind /AirTraffic: up to 100,000 flights on great-circle routes between real airports, moved every
/// frame, checked against a storm and against each other through a spatial hash, and written into flat buffers the radar draws
/// without copying them one by one. Everything is struct-of-arrays and allocation-free per frame.
/// </summary>
internal sealed class AirTrafficSim
{
    public const int MaxFlights = 100_000;
    private const int Segments = 64;                 // waypoints per route
    private const double CellDeg = 0.25;             // spatial hash cell: at least the separation, so neighbours suffice
    private const int GridW = (int)(360 / CellDeg);
    private const int GridH = (int)(180 / CellDeg);
    private const double SeparationDeg = 0.12;       // ≈ 7 NM
    private const float SeparationFt = 1000;
    private const float CruiseFloorFt = 26000;

    public static readonly Airport[] Airports =
    [
        new("ATL", "Atlanta", 33.64, -84.43, 5), new("LAX", "Los Angeles", 33.94, -118.41, 5), new("ORD", "Chicago", 41.98, -87.90, 5),
        new("DFW", "Dallas", 32.90, -97.04, 4), new("DEN", "Denver", 39.86, -104.67, 4), new("JFK", "New York", 40.64, -73.78, 5),
        new("SFO", "San Francisco", 37.62, -122.38, 4), new("SEA", "Seattle", 47.45, -122.31, 3), new("MIA", "Miami", 25.79, -80.29, 4),
        new("YYZ", "Toronto", 43.68, -79.63, 3), new("YVR", "Vancouver", 49.19, -123.18, 2), new("MEX", "Mexico City", 19.44, -99.07, 4),
        new("BOG", "Bogotá", 4.70, -74.15, 3), new("LIM", "Lima", -12.02, -77.11, 2), new("GRU", "São Paulo", -23.43, -46.47, 4),
        new("EZE", "Buenos Aires", -34.82, -58.54, 3), new("SCL", "Santiago", -33.39, -70.79, 2), new("PTY", "Panamá", 9.07, -79.38, 2),
        new("HNL", "Honolulu", 21.32, -157.92, 2), new("ANC", "Anchorage", 61.17, -149.99, 1), new("LHR", "London", 51.47, -0.45, 5),
        new("CDG", "Paris", 49.01, 2.55, 5), new("AMS", "Amsterdam", 52.31, 4.76, 4), new("FRA", "Frankfurt", 50.04, 8.56, 5),
        new("MAD", "Madrid", 40.49, -3.57, 4), new("BCN", "Barcelona", 41.30, 2.08, 3), new("LIS", "Lisbon", 38.78, -9.14, 2),
        new("FCO", "Rome", 41.80, 12.25, 3), new("MUC", "Munich", 48.35, 11.79, 3), new("ZRH", "Zurich", 47.46, 8.55, 2),
        new("DUB", "Dublin", 53.42, -6.27, 2), new("CPH", "Copenhagen", 55.62, 12.65, 2), new("IST", "Istanbul", 41.26, 28.74, 5),
        new("SVO", "Moscow", 55.97, 37.41, 3), new("CAI", "Cairo", 30.12, 31.41, 2), new("DXB", "Dubai", 25.25, 55.36, 5),
        new("DOH", "Doha", 25.27, 51.61, 4), new("RUH", "Riyadh", 24.96, 46.70, 2), new("ADD", "Addis Ababa", 8.98, 38.80, 2),
        new("NBO", "Nairobi", -1.32, 36.93, 2), new("LOS", "Lagos", 6.58, 3.32, 2), new("JNB", "Johannesburg", -26.14, 28.24, 3),
        new("CPT", "Cape Town", -33.97, 18.60, 1), new("DEL", "Delhi", 28.56, 77.10, 4), new("BOM", "Mumbai", 19.09, 72.87, 3),
        new("SIN", "Singapore", 1.36, 103.99, 5), new("KUL", "Kuala Lumpur", 2.75, 101.71, 3), new("BKK", "Bangkok", 13.69, 100.75, 4),
        new("CGK", "Jakarta", -6.13, 106.66, 3), new("MNL", "Manila", 14.51, 121.02, 2), new("HKG", "Hong Kong", 22.31, 113.91, 5),
        new("CAN", "Guangzhou", 23.39, 113.30, 3), new("PVG", "Shanghai", 31.14, 121.81, 4), new("PEK", "Beijing", 40.08, 116.58, 5),
        new("ICN", "Seoul", 37.46, 126.44, 4), new("TPE", "Taipei", 25.08, 121.23, 2), new("HND", "Tokyo", 35.55, 139.78, 5),
        new("SYD", "Sydney", -33.94, 151.18, 4), new("MEL", "Melbourne", -37.67, 144.84, 3), new("AKL", "Auckland", -37.01, 174.79, 2),
    ];

    private static readonly string[] Airlines =
    [
        "IBE", "AAL", "DAL", "UAL", "BAW", "AFR", "KLM", "DLH", "UAE", "QTR", "SIA", "CPA", "JAL", "ANA", "QFA", "TAM", "AVA", "LAN",
        "THY", "ETH", "SAA", "KAL", "CCA", "CES", "ACA", "AMX", "VIR", "EZY", "RYR", "VLG", "SWR", "TAP", "AEA", "CMP", "ETD", "SVA",
    ];

    private static readonly int[] WeightedAirports = CreateWeighted();
    private static readonly float[] RowCos = CreateRowCos();

    private readonly Route?[] routes = new Route?[Airports.Length * Airports.Length];
    private readonly string?[] routeText = new string?[Airports.Length * Airports.Length];

    // Flights (struct of arrays).
    private readonly int[] route = new int[MaxFlights];
    private readonly float[] progress = new float[MaxFlights];
    private readonly float[] rate = new float[MaxFlights];          // progress per simulated second at cruise speed
    private readonly float[] cruiseAlt = new float[MaxFlights];
    private readonly float[] cruiseKt = new float[MaxFlights];
    private readonly float[] delay = new float[MaxFlights];         // minutes
    private readonly float[] fuel = new float[MaxFlights];          // percent
    private readonly float[] lat = new float[MaxFlights];
    private readonly float[] lon = new float[MaxFlights];
    private readonly float[] alt = new float[MaxFlights];
    private readonly float[] speed = new float[MaxFlights];
    private readonly float[] heading = new float[MaxFlights];
    private readonly string[] callsign = new string[MaxFlights];
    private readonly bool[] conflict = new bool[MaxFlights];

    // Spatial hash: per-cell counts and offsets over the whole grid, but only the occupied cells are touched each frame.
    private readonly int[] cellCount = new int[GridW * GridH];
    private readonly int[] cellStart = new int[GridW * GridH];
    private readonly int[] cellNext = new int[GridW * GridH];
    private readonly int[] occupied = new int[MaxFlights];
    private readonly int[] cellOf = new int[MaxFlights];
    private readonly int[] sorted = new int[MaxFlights];
    // The cruising flights' latitude, longitude and altitude gathered in cell order: the pair checks read memory in sequence.
    private readonly float[] sLat = new float[MaxFlights];
    private readonly float[] sLon = new float[MaxFlights];
    private readonly float[] sAlt = new float[MaxFlights];
    private readonly bool[] sHit = new bool[MaxFlights];
    private readonly int[] ranges = new int[10];

    private uint rng = 0x2545F491u;

    /// <summary>x, y in [0, 1] (equirectangular), two floats per flight, for the radar.</summary>
    public float[] Positions { get; } = new float[MaxFlights * 2];

    /// <summary>One <see cref="FlightStatus"/> byte per flight, for the radar's colours.</summary>
    public byte[] Status { get; } = new byte[MaxFlights];

    public int Count { get; private set; }
    public bool StormOn { get; set; }
    public double StormLat { get; set; } = 48;
    public double StormLon { get; set; } = -38;
    public double StormRadiusDeg { get; set; } = 9;
    public bool DetectConflicts { get; set; } = true;

    // Last step's figures.
    public int EnRoute { get; private set; }
    public int Delayed { get; private set; }
    public int InStorm { get; private set; }
    public int Conflicts { get; private set; }
    public int InConflict { get; private set; }

    /// <summary>Flights the "Alert" filter shows: inside the storm or in a separation conflict.</summary>
    public int Alerts => InStorm + InConflict;
    public long PairChecks { get; private set; }
    public double StepMs { get; private set; }
    public double HashMs { get; private set; }
    public long Landings { get; private set; }

    public void Reset(int count)
    {
        Count = Math.Clamp(count, 1, MaxFlights);
        for (var i = 0; i < Count; i++)
        {
            Spawn(i, PickAirport(), initial: true);
            Place(i);
        }

        Step(0);
    }

    /// <summary>Advances every flight by <paramref name="simSeconds"/> and refreshes the status of all of them.</summary>
    public void Step(double simSeconds)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var n = Count;
        var dt = (float)simSeconds;
        var dtMinutes = dt / 60f;
        for (var i = 0; i < n; i++)
        {
            var p = progress[i] + rate[i] * dt * SpeedFactor(i);
            if (p >= 1f)
            {
                Landings++;
                Spawn(i, Destination(route[i]), initial: false);
                p = 0f;
            }

            progress[i] = p;
            fuel[i] = Math.Max(3f, fuel[i] - dtMinutes * 0.012f);
            Place(i);
        }

        var hashStart = System.Diagnostics.Stopwatch.GetTimestamp();
        Array.Clear(conflict, 0, n);
        PairChecks = 0;
        Conflicts = 0;
        if (DetectConflicts) FindConflicts(n);
        HashMs = System.Diagnostics.Stopwatch.GetElapsedTime(hashStart).TotalMilliseconds;

        // Storm, status and the radar's buffers.
        int enRoute = 0, delayed = 0, inStorm = 0, inConflict = 0;
        var stormOn = StormOn;
        var stormLat = (float)StormLat;
        var stormLon = (float)StormLon;
        var r2 = (float)(StormRadiusDeg * StormRadiusDeg);
        var positions = Positions;
        for (var i = 0; i < n; i++)
        {
            FlightStatus status;
            if (stormOn && InsideStorm(lat[i], lon[i], stormLat, stormLon, r2))
            {
                status = FlightStatus.Alert;
                delay[i] += dtMinutes * 0.6f;   // holding, rerouting
                inStorm++;
            }
            else
            {
                if (delay[i] > 0f) delay[i] = MathF.Max(0f, delay[i] - dtMinutes * 0.04f);   // making up time
                if (conflict[i])
                {
                    status = FlightStatus.Conflict;
                    inConflict++;
                }
                else if (delay[i] >= 15f)
                {
                    status = FlightStatus.Delayed;
                    delayed++;
                }
                else
                {
                    status = FlightStatus.EnRoute;
                    enRoute++;
                }
            }

            Status[i] = (byte)status;
            positions[i * 2] = (lon[i] + 180f) / 360f;
            positions[i * 2 + 1] = (90f - lat[i]) / 180f;
        }

        EnRoute = enRoute;
        Delayed = delayed;
        InStorm = inStorm;
        InConflict = inConflict;
        StepMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>The flight nearest to a point of the map (x, y in [0, 1]) within <paramref name="maxDeg"/>, or -1.</summary>
    public int Nearest(double x, double y, double maxDeg)
    {
        var qLon = (float)(x * 360 - 180);
        var qLat = (float)(90 - y * 180);
        var cos = MathF.Cos(qLat * MathF.PI / 180f);
        var best = -1;
        var bestD = (float)(maxDeg * maxDeg);
        for (var i = 0; i < Count; i++)
        {
            var dLat = lat[i] - qLat;
            var dLon = Wrap(lon[i] - qLon) * cos;
            var d = dLat * dLat + dLon * dLon;
            if (d < bestD)
            {
                bestD = d;
                best = i;
            }
        }

        return best;
    }

    public FlightStatus StatusOf(int i) => (FlightStatus)Status[i];
    public string Callsign(int i) => callsign[i];
    public string RouteText(int i) => routeText[route[i]] ??=
        Airports[route[i] / Airports.Length].Code + " → " + Airports[route[i] % Airports.Length].Code;

    /// <summary>Whether the callsign contains <paramref name="query"/> or either airport code starts with it (no allocation).</summary>
    public bool Matches(int i, string query)
    {
        if (callsign[i].Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        var r = route[i];
        return Airports[r / Airports.Length].Code.StartsWith(query, StringComparison.OrdinalIgnoreCase)
            || Airports[r % Airports.Length].Code.StartsWith(query, StringComparison.OrdinalIgnoreCase);
    }
    public string RouteCities(int i) => Airports[route[i] / Airports.Length].City + " → " + Airports[route[i] % Airports.Length].City;
    public int Altitude(int i) => (int)(MathF.Round(alt[i] / 100f) * 100f);
    public int Speed(int i) => (int)MathF.Round(speed[i]);
    public int Heading(int i) => ((int)MathF.Round(heading[i]) + 360) % 360;
    public double Delay(int i) => Math.Round(delay[i], 1);
    public double Fuel(int i) => Math.Round(fuel[i], 1);
    public int Progress(int i) => (int)(progress[i] * 100f);
    public double Lat(int i) => lat[i];
    public double Lon(int i) => lon[i];

    private float SpeedFactor(int i) => cruiseKt[i] <= 0 ? 1f : speed[i] / cruiseKt[i];

    private void Spawn(int i, int origin, bool initial)
    {
        int destination;
        var guard = 0;
        do
        {
            destination = PickAirport();
        }
        while ((destination == origin || Distance(origin, destination) < 6) && ++guard < 32);

        var r = origin * Airports.Length + destination;
        var data = RouteData(r);
        route[i] = r;
        cruiseKt[i] = 440 + Next() % 70;
        cruiseAlt[i] = 31000 + (Next() % 9) * 1000;
        rate[i] = cruiseKt[i] / data.LengthNm / 3600f;
        progress[i] = initial ? (Next() % 10_000) / 10_000f : 0f;
        delay[i] = initial ? (Next() % 100 < 8 ? 15 + Next() % 40 : Next() % 10) : Next() % 6;
        fuel[i] = initial ? 100f - progress[i] * 70f : 100f;
        if (initial || callsign[i] is null)
            callsign[i] = Airlines[Next() % Airlines.Length] + (100 + Next() % 8900).ToString(CultureInfo.InvariantCulture);
    }

    private void Place(int i)
    {
        var data = RouteData(route[i]);
        var p = progress[i];
        var s = p * Segments;
        var k = Math.Min(Segments - 1, (int)s);
        var f = s - k;
        lat[i] = data.Lat[k] + (data.Lat[k + 1] - data.Lat[k]) * f;
        lon[i] = WrapLon(data.Lon[k] + (data.Lon[k + 1] - data.Lon[k]) * f);
        heading[i] = data.Heading[k];

        // Climb over the first ~150 NM, descend over the last ~120 NM.
        var climb = MathF.Min(0.3f, 150f / data.LengthNm);
        var descent = MathF.Min(0.3f, 120f / data.LengthNm);
        var level = p < climb ? p / climb : p > 1f - descent ? (1f - p) / descent : 1f;
        alt[i] = 1500f + (cruiseAlt[i] - 1500f) * level;
        speed[i] = 180f + (cruiseKt[i] - 180f) * MathF.Min(1f, level * 1.4f);
    }

    private void FindConflicts(int n)
    {
        // Bucket the cruising flights by 0.25° cell in O(n): count, give each occupied cell its offset, place. Then each flight
        // against the rest of its cell and the next cells (east, and the three below), so every pair is compared once. Only the
        // occupied cells are reset afterwards, so the cost follows the flights, not the 1,036,800 cells.
        var occupiedCount = 0;
        var cruising = 0;
        for (var i = 0; i < n; i++)
        {
            if (alt[i] < CruiseFloorFt)
            {
                cellOf[i] = -1;
                continue;
            }

            var cx = Math.Clamp((int)((lon[i] + 180f) * (1f / (float)CellDeg)), 0, GridW - 1);
            var cy = Math.Clamp((int)((90f - lat[i]) * (1f / (float)CellDeg)), 0, GridH - 1);
            var c = cy * GridW + cx;
            cellOf[i] = c;
            if (cellCount[c]++ == 0) occupied[occupiedCount++] = c;
            cruising++;
        }

        var offset = 0;
        for (var k = 0; k < occupiedCount; k++)
        {
            var c = occupied[k];
            cellStart[c] = offset;
            cellNext[c] = offset;
            offset += cellCount[c];
        }

        for (var i = 0; i < n; i++)
        {
            var c = cellOf[i];
            if (c >= 0) sorted[cellNext[c]++] = i;
        }

        for (var a = 0; a < cruising; a++)
        {
            var i = sorted[a];
            sLat[a] = lat[i];
            sLon[a] = lon[i];
            sAlt[a] = alt[i];
            sHit[a] = false;
        }

        long checks = 0;
        var r2 = (float)(SeparationDeg * SeparationDeg);
        var rs = ranges;
        for (var a = 0; a < cruising; a++)
        {
            var c = cellOf[sorted[a]];
            var cy = c / GridW;
            var cx = c - cy * GridW;
            var cos = RowCos[cy];
            var la = sLat[a];
            var lo = sLon[a];
            var al = sAlt[a];

            // The rest of this cell, then the east cell and the three cells below, as ranges of the gathered arrays.
            rs[0] = a + 1;
            rs[1] = cellStart[c] + cellCount[c];
            var count = 1;
            count = AddRange(rs, count, cx + 1, cy);
            count = AddRange(rs, count, cx - 1, cy + 1);
            count = AddRange(rs, count, cx, cy + 1);
            count = AddRange(rs, count, cx + 1, cy + 1);

            var hit = false;
            for (var k = 0; k < count; k++)
            {
                var to = rs[k * 2 + 1];
                for (var b = rs[k * 2]; b < to; b++)
                {
                    checks++;
                    var dAlt = al - sAlt[b];
                    if (dAlt >= SeparationFt || dAlt <= -SeparationFt) continue;
                    var dLat = la - sLat[b];
                    var dLon = (lo - sLon[b]) * cos;
                    if (dLat * dLat + dLon * dLon >= r2) continue;
                    hit = true;
                    sHit[b] = true;
                }
            }

            if (hit) sHit[a] = true;
        }

        var inConflict = 0;
        for (var a = 0; a < cruising; a++)
        {
            if (!sHit[a]) continue;
            conflict[sorted[a]] = true;
            inConflict++;
        }

        for (var k = 0; k < occupiedCount; k++) cellCount[occupied[k]] = 0;
        PairChecks = checks;
        Conflicts = inConflict;
    }

    private int AddRange(int[] rs, int count, int cx, int cy)
    {
        if ((uint)cx >= GridW || (uint)cy >= GridH) return count;
        var c = cy * GridW + cx;
        var n = cellCount[c];
        if (n == 0) return count;
        rs[count * 2] = cellStart[c];
        rs[count * 2 + 1] = cellStart[c] + n;
        return count + 1;
    }

    private static bool InsideStorm(float lat, float lon, float stormLat, float stormLon, float r2)
    {
        var dLat = lat - stormLat;
        if (dLat * dLat >= r2) return false;
        var dLon = Wrap(lon - stormLon) * MathF.Cos(stormLat * MathF.PI / 180f);
        return dLat * dLat + dLon * dLon < r2;
    }

    private static float Wrap(float dLon) => dLon > 180f ? dLon - 360f : dLon < -180f ? dLon + 360f : dLon;
    private static float WrapLon(float lon) => lon > 180f ? lon - 360f : lon < -180f ? lon + 360f : lon;

    private static int Destination(int routeIndex) => routeIndex % Airports.Length;

    private int PickAirport() => WeightedAirports[Next() % WeightedAirports.Length];

    private Route RouteData(int r) => routes[r] ??= Route.Create(Airports[r / Airports.Length], Airports[r % Airports.Length]);

    private static double Distance(int a, int b) =>
        Route.CentralAngle(Airports[a].Lat, Airports[a].Lon, Airports[b].Lat, Airports[b].Lon) * 180 / Math.PI;

    private uint Next()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return rng;
    }

    private static float[] CreateRowCos()
    {
        var table = new float[GridH];
        for (var cy = 0; cy < GridH; cy++) table[cy] = MathF.Cos((90f - (cy + 0.5f) * (float)CellDeg) * MathF.PI / 180f);
        return table;
    }

    private static int[] CreateWeighted()
    {
        var total = 0;
        foreach (var a in Airports) total += a.Weight * a.Weight;
        var list = new int[total];
        var k = 0;
        for (var i = 0; i < Airports.Length; i++)
            for (var w = 0; w < Airports[i].Weight * Airports[i].Weight; w++)
                list[k++] = i;
        return list;
    }

    /// <summary>A great-circle route sampled at <see cref="Segments"/> + 1 waypoints (longitudes unwrapped), with headings.</summary>
    private sealed class Route
    {
        public required float[] Lat { get; init; }
        public required float[] Lon { get; init; }
        public required float[] Heading { get; init; }
        public required float LengthNm { get; init; }

        public static double CentralAngle(double lat1, double lon1, double lat2, double lon2)
        {
            var p1 = lat1 * Math.PI / 180;
            var p2 = lat2 * Math.PI / 180;
            var dl = (lon2 - lon1) * Math.PI / 180;
            var h = Math.Sin((p2 - p1) / 2) * Math.Sin((p2 - p1) / 2) + Math.Cos(p1) * Math.Cos(p2) * Math.Sin(dl / 2) * Math.Sin(dl / 2);
            return 2 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
        }

        public static Route Create(Airport from, Airport to)
        {
            var la = new float[Segments + 1];
            var lo = new float[Segments + 1];
            var hd = new float[Segments];
            var p1 = from.Lat * Math.PI / 180;
            var l1 = from.Lon * Math.PI / 180;
            var p2 = to.Lat * Math.PI / 180;
            var l2 = to.Lon * Math.PI / 180;
            var omega = CentralAngle(from.Lat, from.Lon, to.Lat, to.Lon);
            var sinOmega = Math.Sin(omega);
            double previousLon = from.Lon;
            for (var k = 0; k <= Segments; k++)
            {
                var t = (double)k / Segments;
                var a = Math.Sin((1 - t) * omega) / sinOmega;
                var b = Math.Sin(t * omega) / sinOmega;
                var x = a * Math.Cos(p1) * Math.Cos(l1) + b * Math.Cos(p2) * Math.Cos(l2);
                var y = a * Math.Cos(p1) * Math.Sin(l1) + b * Math.Cos(p2) * Math.Sin(l2);
                var z = a * Math.Sin(p1) + b * Math.Sin(p2);
                var latDeg = Math.Atan2(z, Math.Sqrt(x * x + y * y)) * 180 / Math.PI;
                var lonDeg = Math.Atan2(y, x) * 180 / Math.PI;
                // Unwrap so interpolating across the antimeridian goes the short way.
                while (lonDeg - previousLon > 180) lonDeg -= 360;
                while (lonDeg - previousLon < -180) lonDeg += 360;
                previousLon = lonDeg;
                la[k] = (float)latDeg;
                lo[k] = (float)lonDeg;
            }

            for (var k = 0; k < Segments; k++)
            {
                var dLat = la[k + 1] - la[k];
                var dLon = (lo[k + 1] - lo[k]) * Math.Cos((la[k] + la[k + 1]) * 0.5 * Math.PI / 180);
                hd[k] = (float)((Math.Atan2(dLon, dLat) * 180 / Math.PI + 360) % 360);
            }

            return new Route { Lat = la, Lon = lo, Heading = hd, LengthNm = (float)Math.Max(100, omega * 3440.065) };
        }
    }
}
