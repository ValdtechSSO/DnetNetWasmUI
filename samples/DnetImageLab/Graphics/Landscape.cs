using System;
using System.Text;
using Dnet.Image;
using Dnet.Image.Vector;

internal static class Landscape
{
    // One source for the SVG download and the raster preview. Coordinates are integral
    // so the generated path data also works with a comma as the decimal separator.
    private sealed record Palette(string Zenith, string Sky, string Horizon, string Sun,
        string Haze, string Ridge, string Light, string Hills, string Pines, string Shore);

    private static readonly Palette[] Palettes =
    [
        new("#58489e", "#eb7090", "#ffba76", "#fff3bd", "#d56584", "#824781", "#f98786", "#483977", "#292554", "#121730"),
        new("#073a6a", "#179da6", "#9be9d2", "#fcffde", "#55b6be", "#237497", "#7ee1d4", "#1a517d", "#15355b", "#091c39"),
        new("#100e3c", "#47358c", "#a38cea", "#e7f6ff", "#7564c4", "#493c93", "#9b85fc", "#2d286b", "#1f2054", "#0c1130")
    ];

    public static RgbaImage Render(string svg) => SvgDocument.Parse(svg).ToScene().Render();

    public static string Build(int palette, int altitude, bool forest, bool reflections)
    {
        Palette p = Palettes[palette];
        int y = 266 - 2 * altitude;
        var svg = new StringBuilder($"""
            <svg xmlns="http://www.w3.org/2000/svg" width="960" height="540" viewBox="0 0 960 540">
            <defs>
              <linearGradient id="sky" x2="0%" y2="100%">
                <stop stop-color="{p.Zenith}" offset="0"/><stop stop-color="{p.Sky}" offset="0.57"/>
                <stop stop-color="{p.Horizon}" offset="0.87"/><stop stop-color="{p.Sun}" offset="1"/>
              </linearGradient>
              <linearGradient id="lake" x2="0%" y2="100%">
                <stop stop-color="{p.Horizon}" offset="0"/><stop stop-color="{p.Sky}" offset="0.28"/>
                <stop stop-color="{p.Ridge}" offset="0.63"/><stop stop-color="{p.Hills}" offset="1"/>
              </linearGradient>
            </defs>
            <rect width="960" height="344" fill="url(#sky)"/>
            <g fill="{p.Sun}">
              <circle cx="573" cy="{y}" r="139" fill-opacity="0.06"/>
              <circle cx="573" cy="{y}" r="109" fill-opacity="0.11"/>
              <circle cx="573" cy="{y}" r="82"/>
              <path fill-opacity="0.36" d="M0 111Q103 92 233 112L97 113L135 117H0Z M208 127Q319 106 451 128H333L393 132H172Z M645 87Q727 71 784 80Q822 62 960 60V88H818L874 92H701L766 87Z M590 149Q682 132 758 147L822 151H631L714 156H543Z"/>
            </g>
            """);
        var random = new Random(839);
        for (int i = 0; i < (palette == 2 ? 110 : 36); i++)
        {
            int x = random.Next(960), star = random.Next(130);
            svg.Append($"<circle cx='{x}' cy='{star}' r='1' fill='{p.Sun}' fill-opacity='0.66'/>");
        }
        svg.Append($"""
            <path fill="{p.Haze}" d="M0 186L275 214L330 180L353 192L380 163L455 233L483 207L512 229L549 200L569 215L623 182L648 191L693 149L773 220L960 175V344H0Z"/>
            <path fill="{p.Horizon}" fill-opacity="0.62" d="M380 163L389 188L380 183L408 224L455 233Z M549 200L538 222L564 240L556 221L569 215Z M693 149L667 189L683 182L653 211L648 191Z"/>
            <path fill="{p.Ridge}" d="M0 190L86 146L114 177L146 162L222 82L242 118L259 123L293 171L309 159L366 216L397 207L457 263L527 288L638 223L658 226L743 135L778 164L846 104L960 201V344H0Z"/>
            <path fill="{p.Light}" d="M222 82L219 136L239 168L233 146L279 209L269 179L325 230L293 171L259 123L242 118Z M309 159L323 196L391 240L366 216Z M397 207L422 249L457 263Z M743 135L717 196L696 205L663 257L658 226Z M846 104L829 148L816 143L775 205L778 164Z"/>
            <path fill="{p.Sun}" fill-opacity="0.8" d="M222 82L177 129L211 109L204 125L219 113L240 139L234 120L267 135L259 123L242 118Z M743 135L711 169L733 158L732 169L745 150L764 162Z M846 104L800 145L825 135L819 144L846 125L877 131Z"/>
            <path fill="{p.Hills}" d="M0 153L132 211L155 209L213 248L275 233L319 259L364 261L430 305L502 325L606 283L652 278L744 230L781 232L863 164L960 142V344H0Z"/>
            <rect y="344" width="960" height="196" fill="url(#lake)"/>
            <path fill="{p.Pines}" d="M0 215Q74 211 153 276L270 310L373 320L459 343L333 348L393 354L0 364Z M960 208L832 241L742 296L645 309L567 343L783 345L708 355L960 378Z"/>
            <path fill="{p.Pines}" d="M334 122q14 -3 23 7q8 -15 25 -15q-13 4 -24 21q-12 -11 -24 -13 M386 99q10 -1 16 6q6 -10 17 -10q-11 5 -16 14Z M396 151q10 -2 17 6q6 -11 18 -11q-12 5 -17 15Z"/>
            """);
        if (reflections)
        {
            for (int i = 0; i < 145; i++)
            {
                int dy = random.Next(191), w = random.Next(6, 73);
                int x = i < 75 ? 573 + random.Next(-40 - dy / 4, 41 + dy / 4) - w / 2 : random.Next(960);
                string ink = i < 75 ? p.Sun : p.Pines;
                svg.Append($"<path d='M{x} {345 + dy}l{w} -1l{-w / 4} 2h{-w}Z' fill='{ink}' fill-opacity='{(i < 75 ? "0.68" : "0.23")}'/>");
            }
        }
        // A small sailboat and its shadow.
        svg.Append($"""
            <path fill="{p.Pines}" fill-opacity="0.52" d="M374 421H450L423 428L435 431H390L401 435H424L412 455L400 439L378 435L398 431Z"/>
            <path fill="{p.Shore}" d="M369 406L453 403L436 419H387Z M408 321H411V406H408Z"/>
            <path fill="{p.Sun}" d="M404 327L404 399H370Q395 366 404 327Z M415 343L448 398H415Z"/>
            <path fill="{p.Light}" d="M415 343L448 398H433Z M409 321L384 328H409Z"/>
            <path fill="{p.Shore}" d="M0 359L78 385L130 389L219 420L252 448L312 467L326 483L394 504L470 540H0Z M960 334L871 386L830 394L756 447L691 467L668 488L517 540H960Z"/>
            """);
        if (forest)
        {
            random = new Random(96);
            for (int i = 0; i < 95; i++)
            {
                int d = random.Next(322);
                Pine(d, 370 + d / 3, (333 - d) * random.Next(10, 48) / 100);
                Pine(960 - d, 362 + d * 2 / 5, (333 - d) * random.Next(10, 45) / 100);
            }
            Pine(67, 408, 313);
            Pine(145, 430, 222);
            Pine(903, 423, 288);
            Pine(789, 450, 176);
        }
        return svg.Append("</svg>").ToString();

        void Pine(int x, int bottom, int height)
        {
            int width = Math.Max(1, height / 7);
            svg.Append($"<path fill='{p.Shore}' d='M{x} {bottom - height}");
            for (int side = 1; side >= -1; side -= 2)
            {
                for (int i = 0; i < 6; i++)
                {
                    int j = side == 1 ? i : 5 - i;
                    int dx = side * width * (j + 3) / 8;
                    int by = bottom - height * (6 - j) / 8;
                    string tip = $"L{x + dx} {by}";
                    string notch = $"L{x + dx / 3} {by - height / 20}";
                    svg.Append(side == 1 ? tip + notch : notch + tip);
                }
                if (side == 1) svg.Append($"L{x + width / 6} {bottom}H{x - width / 6}");
            }
            svg.Append("Z'/>");
        }
    }
}
