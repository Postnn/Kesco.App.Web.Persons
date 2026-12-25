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
    /// <summary>Разбирает источники в приоритете версия → лицо → территория → Россия.</summary>
    public static JuridicalRequisitesRequest Parse(Uri address)
    {
        var values = ClayPageQuery.Parse(address, "id", "personid", "areaid", "type");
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
        return new(card, person == 0 ? null : person, Id("areaid") is var area && area > 0 ? area : null, type);
    }
}

/// <summary>Принятые вложенные реквизиты с поколением территории и карточки родителя.</summary>
public sealed record JuridicalRequisitesValue(JuridicalCardForSave Card, long ContextVersion);
