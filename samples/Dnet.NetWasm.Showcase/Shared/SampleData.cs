using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;

namespace Dnet.NetWasm.Showcase.Shared;

/// <summary>A contact of the sample directory (person_500.json), the members the demos show.</summary>
public sealed record SampleContact(string Name, string Company, string Address, string EyeColor, string Email, bool IsActive = false)
{
    /// <summary>The sample data has no last names (the Blazor sorts' second key is always null).</summary>
    public string? LastName => null;
}

/// <summary>Loads the sample's contacts once (the Blazor sample's ApplicationService.GetPersons).</summary>
internal static partial class SampleData
{
    private static Task<List<SampleContact>>? people;
    private static Task<string>? peopleText;

    [JSImport("loadPeople", "showcase.browser")]
    private static extern Task<string> LoadPeople(string url);

    internal static Task<List<SampleContact>> GetPeopleAsync()
    {
        if (people is { IsFaulted: false, IsCanceled: false }) return people;
        return people = LoadAsync();
    }

    private static Task<string> GetPeopleTextAsync()
    {
        if (peopleText is { IsFaulted: false, IsCanceled: false }) return peopleText;
        return peopleText = LoadPeople("sample-data/person_500.json");
    }

    /// <summary>The sample's people with every field the grid demos show, as new objects each time (the demos change them).</summary>
    internal static async Task<List<SamplePerson>> GetPersonsAsync()
    {
        var text = await GetPeopleTextAsync();
        var result = new List<SamplePerson>();
        foreach (var record in text.Split('\u001e'))
        {
            if (record.Length == 0) continue;
            result.Add(SamplePerson.Parse(record.Split('\u001f')));
        }

        return result;
    }

    private static async Task<List<SampleContact>> LoadAsync()
    {
        var text = await GetPeopleTextAsync();
        var result = new List<SampleContact>();
        foreach (var record in text.Split('\u001e'))
        {
            if (record.Length == 0) continue;
            var f = record.Split('\u001f');
            result.Add(new SampleContact(f[0], f[1], f[2], f[3], f[4], f.Length > 5 && f[5] == "1"));
        }

        return result;
    }
}
