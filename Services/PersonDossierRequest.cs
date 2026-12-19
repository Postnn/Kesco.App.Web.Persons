using System.Globalization;
using Clayzor.Lib.Web.Controls.Services;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Параметры входа в досье без посторонних ключей URL.</summary>
public sealed record PersonDossierRequest(int? PersonId, int? EmployeeId, bool ShowMainMenu, bool HideOldVersion, int Clid = 0)
{
    /// <summary>Разбирает id и employeeId без учёта регистра и отклоняет конфликтующие значения.</summary>
    public static PersonDossierRequest Parse(Uri address)
    {
        var values = ClayPageQuery.Parse(address, "id", "employeeid", "PersonMainMenu", "hideoldver", "clid");
        int? Id(string name)
        {
            if (!values.TryGetValue(name, out var value) || value.Count == 0 || string.IsNullOrEmpty(value.ToString())) return null;
            return int.TryParse(value.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
                ? id : throw new FormatException($"Неверный параметр {name}.");
        }
        bool Flag(string name, bool fallback)
        {
            if (!values.TryGetValue(name, out var value) || string.IsNullOrEmpty(value.ToString())) return fallback;
            return value.ToString() switch
            {
                "true" => true,
                "false" => false,
                _ => throw new FormatException($"Неверный параметр {name}.")
            };
        }
        var personId = Id("id");
        var employeeId = Id("employeeid");
        if (personId is null && employeeId is null)
            throw new FormatException("Не указан код лица или сотрудника.");
        var clid = 0;
        if (values.TryGetValue("clid", out var rawClid) && rawClid.ToString().Length > 0 &&
            (!int.TryParse(rawClid.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out clid) || clid < 0))
            throw new FormatException("Неверный параметр clid.");
        return new(personId, employeeId, Flag("PersonMainMenu", true), Flag("hideoldver", false), clid);
    }
}
