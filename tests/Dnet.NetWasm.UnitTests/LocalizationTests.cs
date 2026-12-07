using System.Globalization;
using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.UnitTests;

public class LocalizationTests
{
    public static TheoryData<string> Cultures()
    {
        var data = new TheoryData<string>();
        foreach (var c in DnetLocalizer.SupportedCultures) data.Add(c.Name);
        return data;
    }

    [Fact]
    public void Spanish_is_the_default_and_English_translations_apply()
    {
        var localizer = new DnetLocalizer();
        Assert.Equal("es-ES", localizer.Culture.Name);
        Assert.Equal("Cargando…", localizer["Common.Loading"]);

        localizer.SetCulture("en-GB");
        Assert.Equal("en-GB", localizer.Culture.Name);
        Assert.Equal("Loading…", localizer["Common.Loading"]);
    }

    [Fact]
    public void Unknown_keys_return_the_key_and_messages_format_arguments_with_the_culture()
    {
        var localizer = new DnetLocalizer("es-ES");
        Assert.Equal("Does.Not.Exist", localizer["Does.Not.Exist"]);
        Assert.Equal("La fecha debe ser igual o posterior a 1,5.", localizer.Format("DatePicker.MinimumDate", 1.5));
        localizer.SetCulture("en-US");
        Assert.Equal("Date must be on or after 1.5.", localizer.Format("DatePicker.MinimumDate", 1.5));
    }

    [Fact]
    public void Other_languages_are_rejected_without_changing_the_selection()
    {
        var localizer = new DnetLocalizer("en-US");
        Assert.Throws<ArgumentException>(() => localizer.SetCulture("fr-FR"));
        Assert.Throws<ArgumentException>(() => localizer.SetCulture(" "));
        Assert.Equal("en-US", localizer.Culture.Name);
    }

    [Fact]
    public void Regional_variants_without_data_keep_their_name_and_use_the_language_formats()
    {
        var culture = DnetLocalizer.ResolveCulture("es-uy");
        Assert.Equal("es-UY", culture.Name);
        Assert.True(culture.IsApproximation);
        Assert.Equal(",", culture.DecimalSeparator);
        Assert.Equal("es-ES", DnetLocalizer.ResolveCulture("es").Name);
    }

    [Fact]
    public void The_fallback_is_immutable_Spanish()
    {
        Assert.Equal("es-ES", DnetLocalizer.SpanishFallback.Culture.Name);
        Assert.Throws<InvalidOperationException>(() => DnetLocalizer.SpanishFallback.SetCulture("en-US"));
    }

    [Fact]
    public void Changing_culture_notifies_once_and_ignores_the_same_culture()
    {
        var localizer = new DnetLocalizer();
        var changes = 0;
        localizer.Changed += () => changes++;
        localizer.SetCulture("es-ES");
        localizer.SetCulture("en-US");
        localizer.SetCulture("en-US");
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Every_Spanish_key_has_an_English_translation()
    {
        var localizer = new DnetLocalizer("en-US");
        // The generator fails on extra English keys; a missing one would fall back to Spanish silently.
        var generated = File.ReadAllText(Path.Combine(FindRoot(), "src/Dnet.NetWasm/Localization/Generated/DnetStringCatalog.g.cs"));
        Assert.DoesNotContain("        null,", generated);
        Assert.Equal("Loading…", localizer["Common.Loading"]);
    }

    // The oracle is .NET formatting with the table's own data, so the case holds on any machine. The tables themselves follow the ICU
    // of the machine that generated them (B-17); `LocalizationGen --check` compares them with that machine's culture data.
    [Theory]
    [MemberData(nameof(Cultures))]
    public void Date_formats_match_desktop_dotnet(string name)
    {
        var actual = DnetLocalizer.ResolveCulture(name);
        var expected = (CultureInfo)CultureInfo.GetCultureInfo(name).Clone();
        var f = expected.DateTimeFormat;
        f.ShortDatePattern = actual.ShortDatePattern;
        f.LongDatePattern = actual.LongDatePattern;
        f.ShortTimePattern = actual.ShortTimePattern;
        f.LongTimePattern = actual.LongTimePattern;
        f.FullDateTimePattern = actual.LongDatePattern + " " + actual.LongTimePattern;
        f.YearMonthPattern = actual.YearMonthPattern;
        f.MonthDayPattern = actual.MonthDayPattern;
        f.DateSeparator = actual.DateSeparator;
        f.TimeSeparator = actual.TimeSeparator;
        f.AMDesignator = actual.AmDesignator;
        f.PMDesignator = actual.PmDesignator;
        f.MonthNames = Months(actual.MonthNames);
        f.AbbreviatedMonthNames = Months(actual.AbbreviatedMonthNames);
        f.MonthGenitiveNames = Months(actual.MonthGenitiveNames);
        f.AbbreviatedMonthGenitiveNames = Months(actual.AbbreviatedMonthGenitiveNames);
        f.DayNames = actual.DayNames;
        f.AbbreviatedDayNames = actual.AbbreviatedDayNames;
        f.ShortestDayNames = actual.ShortestDayNames;
        // .NET keeps a 13th, empty month for 13-month calendars; the tables keep the 12 Gregorian ones.
        static string[] Months(string[] twelve) => [.. twelve, ""];
        DateTime[] dates = [new(2026, 12, 6, 9, 5, 7), new(2024, 2, 29, 23, 59, 0), new(2000, 1, 1, 0, 0, 0), new(1999, 7, 15, 12, 30, 45)];
        string[] formats = ["d", "D", "t", "T", "g", "G", "f", "F", "y", "m", "dd/MM/yyyy", "MMM yyyy", "ddd d MMM", "hh:mm tt", "yy-M-d H:m:s"];
        foreach (var date in dates)
        {
            foreach (var format in formats)
            {
                Assert.Equal(date.ToString(format, expected), actual.FormatDate(date, format));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Number_formats_match_desktop_dotnet(string name)
    {
        var expected = CultureInfo.GetCultureInfo(name);
        var actual = DnetLocalizer.ResolveCulture(name);
        double[] numbers = [0, 1, -1, 2.5, -2.5, 1234.5, 1234567.891, -0.25, 1e-3];
        foreach (var n in numbers)
        {
            Assert.Equal(n.ToString("N2", expected), actual.FormatNumber(n, 2, grouped: true));
            Assert.Equal(n.ToString("F1", expected), actual.FormatNumber(n, 1));
            Assert.Equal(Convert.ToString(n, expected), actual.FormatValue(n));
        }

        foreach (var i in new long[] { 0, 7, -7, 1000, 1234567, long.MinValue, long.MaxValue })
        {
            Assert.Equal(i.ToString("N0", expected), actual.FormatInteger(i, grouped: true));
            Assert.Equal(Convert.ToString(i, expected), actual.FormatValue(i));
        }

        Assert.Equal(1.5m.ToString(expected), actual.FormatValue(1.5m));
        Assert.Equal(expected.DateTimeFormat.FirstDayOfWeek, actual.FirstDayOfWeek);
    }

    internal static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "styles.upstream.json"))) dir = dir.Parent;
        return dir!.FullName;
    }
}
