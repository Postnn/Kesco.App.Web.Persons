using System.Globalization;
using Clayzor.Lib.Entities.Persons;
using Microsoft.AspNetCore.WebUtilities;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Входные условия поиска и признак явного execute.</summary>
public sealed record PersonSearchRequest(PersonSearchQuery Query, bool Execute)
{
    private static readonly string[] FilterNames =
    [
        "Search", "PersonWhereSearch", "PersonHowSearch", "PersonType", "PersonCheck", "PersonBProject",
        "PersonSubBProject", "PersonAllBProject", "PersonOPForma", "PersonArea", "PersonTUnion", "PersonLink",
        "PersonLinkType", "PersonLinkValidAt", "PersonSignType", "PersonValidAt", "PersonValidAtTicks", "PersonForSend", "PersonAdvSearch",
        "PersonEmployee", "PersonThemes", "PersonUsers", "PersonSubThemes"
    ];

    /// <summary>Параметры, явно заданные в URL и имеющие приоритет над настройками.</summary>
    public IReadOnlySet<string> Supplied { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Применяет сохранённые значения только к отсутствующим параметрам URL.</summary>
    public PersonSearchRequest WithDefaults(PersonSearchQuery defaults)
    {
        var result = this with
        {
            Query = Query with
        {
            WhereSearch = Supplied.Contains("PersonWhereSearch") ? Query.WhereSearch : defaults.WhereSearch,
            HowSearch = Supplied.Contains("PersonHowSearch") ? Query.HowSearch : defaults.HowSearch,
            PersonType = Supplied.Contains("PersonType") ? Query.PersonType : defaults.PersonType,
            PersonCheck = Supplied.Contains("PersonCheck") ? Query.PersonCheck : defaults.PersonCheck,
            BusinessProject = Supplied.Contains("PersonBProject") ? Query.BusinessProject : defaults.BusinessProject,
            SubBusinessProject = Supplied.Contains("PersonSubBProject") ? Query.SubBusinessProject : defaults.SubBusinessProject,
            AllBusinessProject = Supplied.Contains("PersonAllBProject") ? Query.AllBusinessProject : defaults.AllBusinessProject,
            LegalForm = Supplied.Contains("PersonOPForma") ? Query.LegalForm : defaults.LegalForm,
            Area = Supplied.Contains("PersonArea") ? Query.Area : defaults.Area,
            CustomsUnion = Supplied.Contains("PersonTUnion") ? Query.CustomsUnion : defaults.CustomsUnion,
            Link = Supplied.Contains("PersonLink") ? Query.Link : defaults.Link,
            LinkType = Supplied.Contains("PersonLinkType") ? Query.LinkType : defaults.LinkType,
            ValidAt = Supplied.Contains("PersonValidAt") || Supplied.Contains("PersonValidAtTicks") ? Query.ValidAt : defaults.ValidAt,
            ForSend = Supplied.Contains("PersonForSend") ? Query.ForSend : defaults.ForSend,
            AdvancedSearch = Supplied.Contains("PersonAdvSearch") ? Query.AdvancedSearch : defaults.AdvancedSearch,
            Employee = Supplied.Contains("PersonEmployee") ? Query.Employee : defaults.Employee,
            Themes = Supplied.Contains("PersonThemes") ? Query.Themes : defaults.Themes,
            ResponsibleEmployees = Supplied.Contains("PersonUsers") ? Query.ResponsibleEmployees : defaults.ResponsibleEmployees,
                SubThemes = Supplied.Contains("PersonSubThemes") ? Query.SubThemes : defaults.SubThemes
            }
        };
        _ = result.Query.ToParameters();
        return result;
    }

    /// <summary>Разбирает поддерживаемые параметры legacy и фиксирует навязанные ограничения.</summary>
    public static PersonSearchRequest Parse(Uri address)
    {
        var values = QueryHelpers.ParseQuery(address.Query);
        string? Text(string key)
        {
            if (!values.TryGetValue(key, out var value)) return null;
            if (value.Count > 1) throw new FormatException($"Параметр {key} задан повторно.");
            return value.ToString();
        }
        int? Int(string key)
        {
            var text = Text(key);
            if (string.IsNullOrEmpty(text)) return null;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)) return value;
            throw new FormatException($"Неверный параметр {key}.");
        }
        int RequiredInt(string key, int fallback) => Int(key) ?? fallback;
        bool Flag(string key) => Int(key) switch
        {
            null or 0 => false,
            1 => true,
            _ => throw new FormatException($"Неверный параметр {key}.")
        };
        IReadOnlyList<int>? Ids(string key)
        {
            if (!values.ContainsKey(key)) return null;
            var text = Text(key);
            if (string.IsNullOrEmpty(text)) return null;
            if (string.IsNullOrWhiteSpace(text)) return [];
            return text.Split(',').Select(item => int.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
                ? id : throw new FormatException($"Неверный параметр {key}.")).ToArray();
        }
        var ticksText = Text("PersonValidAtTicks");
        var dateText = Text("PersonValidAt");
        if (!string.IsNullOrEmpty(ticksText) && !string.IsNullOrEmpty(dateText))
            throw new FormatException("Календарная дата задана двумя конфликтующими способами.");
        DateTime? validAt;
        if (!string.IsNullOrEmpty(ticksText))
        {
            if (!long.TryParse(ticksText, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks))
                throw new FormatException("Неверная календарная дата.");
            try { validAt = new DateTime(1970, 1, 1).AddTicks(ticks).Date; }
            catch (ArgumentOutOfRangeException) { throw new FormatException("Неверная календарная дата."); }
        }
        else validAt = PersonSearchQuery.ParseDate(dateText);
        var query = new PersonSearchQuery
        {
            Search = Text("Search"),
            WhereSearch = RequiredInt("PersonWhereSearch", 1),
            HowSearch = RequiredInt("PersonHowSearch", 1),
            PersonType = Int("PersonType"),
            PersonCheck = Int("PersonCheck"),
            BusinessProject = Int("PersonBProject"),
            SubBusinessProject = Flag("PersonSubBProject"),
            AllBusinessProject = Int("PersonAllBProject"),
            LegalForm = Int("PersonOPForma"),
            Area = Int("PersonArea"),
            CustomsUnion = Int("PersonTUnion"),
            Link = Int("PersonLink"),
            LinkType = Int("PersonLinkType"),
            LinkValidAt = PersonSearchQuery.ParseDate(Text("PersonLinkValidAt")),
            SignType = Int("PersonSignType"),
            ValidAt = validAt,
            ForSend = Int("PersonForSend"),
            AdvancedSearch = Int("PersonAdvSearch"),
            Employee = Int("PersonEmployee"),
            Themes = Ids("PersonThemes"),
            ResponsibleEmployees = Ids("PersonUsers"),
            SubThemes = Flag("PersonSubThemes"),
            WhereSearchLocked = !string.IsNullOrEmpty(Text("PersonWhereSearch")),
            ProjectLocked = !string.IsNullOrEmpty(Text("PersonBProject")) ||
                !string.IsNullOrEmpty(Text("PersonSubBProject")) || !string.IsNullOrEmpty(Text("PersonAllBProject")),
            LockedFilters = FilterNames.Where(name => !string.IsNullOrEmpty(Text(name)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase),
            InitialValues = FilterNames.Where(name => Text("_" + name) is not null)
                .ToDictionary(name => name, name => Text("_" + name)!, StringComparer.OrdinalIgnoreCase)
        };
        _ = query.ToParameters();
        return new(query, Int("execute") > 0)
        {
            Supplied = values.Keys.Concat(FilterNames.Where(name => values.ContainsKey("_" + name)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
        };
    }
}
