using System.Text.RegularExpressions;
using NetDaemon.HassModel;
using NuttyTree.NetDaemon.Infrastructure.Extensions;
using static NuttyTree.NetDaemon.Application.AppointmentReminders.AppointmentConstants;

namespace NuttyTree.NetDaemon.Application.People;

// The people an appointment or an announcement is for are stored as a comma separated list of the names of the Home Assistant
// person entities: "Chris,Melissa"
internal static partial class PeopleList
{
    public static IReadOnlyList<string> Parse(string? people)
        => string.IsNullOrWhiteSpace(people)
            ? []
            : Separators().Split(people)
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

    // Melissa, Chris and Mayson are always in that order, and anybody else comes after them in alphabetical order
    public static IReadOnlyList<string> Order(IEnumerable<string> people)
        => people
            .OrderBy(p => GetOrder(p))
            .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static string? Join(IEnumerable<string> people)
    {
        var list = string.Join(',', people);
        return list.Length == 0 ? null : list;
    }

    // "Chris", "Chris and Melissa", "Chris, Melissa and Mayson"
    public static string ToSentence(IReadOnlyList<string> people)
        => people.Count switch
        {
            0 => string.Empty,
            1 => people[0],
            _ => $"{string.Join(", ", people.Take(people.Count - 1))} and {people[^1]}",
        };

    public static IReadOnlyList<string> GetPeopleAtHome(this IHaContext haContext, IEnumerable<string> people)
        => people
            .Where(p => haContext.GetState($"person.{p.ToLowerInvariant()}")?.State?.CaseInsensitiveEquals("home") == true)
            .ToList();

    private static int GetOrder(string person)
    {
        for (var i = 0; i < Everyone.Count; i++)
        {
            if (string.Equals(Everyone[i], person, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return Everyone.Count;
    }

    [GeneratedRegex(@"\s*(?:,|;|&|\band\b)\s*", RegexOptions.IgnoreCase)]
    private static partial Regex Separators();
}
