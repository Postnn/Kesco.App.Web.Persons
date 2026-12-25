using System.Globalization;
using Clayzor.Lib.Web.Controls.Services;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Вход Contact с раздельными id, idClient, фильтрами типов и DocView.</summary>
public sealed record PersonContactRequest(int ContactId, int PersonId, string? InitialText,
    IReadOnlyList<int> TypeIds, IReadOnlyList<int> CategoryIds, bool DocView)
{
    /// <summary>Признак вызова из списка контактов сохраняется без изменения маршрута.</summary>
    public bool PersonsListContact { get; init; }
    /// <summary>Разбирает только поддерживаемые параметры и числовые пересечения фильтров.</summary>
    public static PersonContactRequest Parse(Uri address)
    {
        var values = ClayPageQuery.Parse(address, "id", "idclient", "personcontacttext", "personcontacttype",
            "personcontactcategor", "personslistcontact", "docview");
        int Id(string name)
        {
            if (!values.TryGetValue(name, out var value) || string.IsNullOrEmpty(value.ToString())) return 0;
            if (!int.TryParse(value.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id < 0)
                throw new FormatException($"Неверный параметр {name}.");
            return id;
        }
        int[] Ids(string name)
        {
            if (!values.TryGetValue(name, out var value) || string.IsNullOrWhiteSpace(value.ToString())) return [];
            var result = new List<int>();
            foreach (var part in value.ToString()!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                    throw new FormatException($"Неверный параметр {name}.");
                result.Add(id);
            }
            return result.Distinct().ToArray();
        }
        return new(Id("id"), Id("idclient"),
            values.TryGetValue("personcontacttext", out var text) ? text.ToString() : null,
            Ids("personcontacttype"), Ids("personcontactcategor"),
            values.TryGetValue("docview", out var docview) && docview.ToString() == "yes")
        {
            PersonsListContact = values.TryGetValue("personslistcontact", out var list) &&
                list.ToString() is "1" or "true" or "yes"
        };
    }
}
