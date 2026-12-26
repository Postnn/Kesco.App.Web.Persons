using System.Globalization;
using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Web.Controls.Services;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Вход Juridical: personID/idClient для правки и text только для нового псевдонима.</summary>
public sealed record JuridicalPersonRequest(int? PersonId, string? Text)
{
    /// <summary>Разбирает поддерживаемые ключи и отклоняет конфликт двух кодов лица.</summary>
    public static JuridicalPersonRequest Parse(Uri address)
    {
        var values = ClayPageQuery.Parse(address, "personid", "idclient", "text");
        int? Id(string name)
        {
            if (!values.TryGetValue(name, out var value) || string.IsNullOrEmpty(value.ToString())) return null;
            if (!int.TryParse(value.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                throw new FormatException($"Неверный параметр {name}.");
            return id;
        }
        var person = Id("personid");
        var client = Id("idclient");
        if (person.HasValue && client.HasValue && person != client)
            throw new FormatException("Параметры personID и idClient конфликтуют.");
        return new(person ?? client, values.TryGetValue("text", out var text) ? text.ToString() : null);
    }
}

/// <summary>Вход Requisites: id версии, personID, areaID и отдельный OperationTypeId.</summary>
public sealed record JuridicalRequisitesRequest(int CardId, int? PersonId, int? AreaId, int OperationTypeId)
{
    /// <summary>Первый день новой версии из диалога периода.</summary>
    public DateTime? From { get; init; }
    /// <summary>Последний включённый день новой версии.</summary>
    public DateTime? To { get; init; }

    /// <summary>Разбирает источники в приоритете версия → лицо → территория → Россия.</summary>
    public static JuridicalRequisitesRequest Parse(Uri address)
    {
        var values = ClayPageQuery.Parse(address, "id", "personid", "areaid", "type", "from", "to");
        int Id(string name)
        {
            if (!values.TryGetValue(name, out var value) || string.IsNullOrEmpty(value.ToString())) return 0;
            if (!int.TryParse(value.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id < 0)
                throw new FormatException($"Неверный параметр {name}.");
            return id;
        }
        var card = Id("id");
        var person = Id("personid");
        var type = Id("type");
        if (type is < 0 or > 1) throw new FormatException("Неверный параметр type.");
        DateTime? Day(string key)
        {
            if (card != 0 || person == 0 || !values.TryGetValue(key, out var raw) || raw.ToString().Length == 0) return null;
            if (!DateTime.TryParseExact(raw.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var day)) throw new FormatException("Неверная дата новой версии.");
            return day;
        }
        var from = Day("from");
        var to = Day("to");
        if (from > to) throw new FormatException("Дата начала позже даты окончания.");
        return new(card, person == 0 ? null : person, Id("areaid") is var area && area > 0 ? area : null, type)
            { From = from, To = to };
    }
}

/// <summary>Принятые вложенные реквизиты с поколением территории и карточки родителя.</summary>
public sealed record JuridicalRequisitesValue(JuridicalCardForSave Card, long ContextVersion);
