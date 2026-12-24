using System.Globalization;
using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Web.Controls.Services;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Вход Natural по карточке, personID/idClient, act, employerId и text.</summary>
public sealed record NaturalPersonRequest(int CardId, int? PersonId, bool EditCard, int? EmployerId, string? Text)
{
    /// <summary>Включительное начало, полученное из Card.</summary>
    public DateTime? From { get; init; }

    /// <summary>Включительный конец, полученный из Card.</summary>
    public DateTime? To { get; init; }

    /// <summary>Разбирает известные ключи, отклоняет конфликтующие коды и превращает employerId=0 в отсутствие.</summary>
    public static NaturalPersonRequest Parse(Uri address)
    {
        var values = ClayPageQuery.Parse(address, "id", "personid", "idclient", "act", "employerid", "text", "from", "to");
        int? Id(string name, bool zero = false)
        {
            if (!values.TryGetValue(name, out var value) || string.IsNullOrEmpty(value.ToString())) return null;
            if (!int.TryParse(value.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                id < 0 || id == 0 && !zero) throw new FormatException($"Неверный параметр {name}.");
            return id;
        }
        var cardValue = Id("id", true);
        var card = cardValue ?? 0;
        var person = Id("personid");
        var client = Id("idclient");
        if (person.HasValue && client.HasValue && person != client)
            throw new FormatException("Параметры personID и idClient конфликтуют.");
        var act = Id("act", true);
        if (act is > 1 || act == 1 && (person ?? client) is not > 0)
            throw new FormatException("Для act=1 необходим существующий personID или idClient.");
        if (cardValue == 0 && (act != 1 || (person ?? client) is not > 0) || card > 0 && act == 0)
            throw new FormatException("Параметры id и act не соответствуют режиму карточки.");
        var employer = Id("employerid", true);
        DateTime? Day(string name)
        {
            if (!values.TryGetValue(name, out var value) || string.IsNullOrEmpty(value.ToString())) return null;
            if (!DateTime.TryParseExact(value.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var day)) throw new FormatException($"Неверный параметр {name}.");
            return day;
        }
        var from = Day("from");
        var to = Day("to");
        if (from.HasValue && to.HasValue && from > to) throw new FormatException("Дата начала больше даты окончания.");
        return new(card, person ?? client, card > 0 || act == 1, employer == 0 ? null : employer,
            values.TryGetValue("text", out var text) ? text.ToString() : null) { From = from, To = to };
    }

    /// <summary>Применяет text только к новой карточке и сохраняет лишние части в отчестве.</summary>
    public void ApplyText(IndividualCardForSave card)
    {
        if (card.КодЛица != 0 || card.КодКарточки != 0 || string.IsNullOrWhiteSpace(Text)) return;
        var names = NaturalPersonRules.ParseNameText(Text);
        card.ФамилияРус = names.Last;
        card.ИмяРус = names.First;
        card.ОтчествоРус = names.Middle;
    }

    /// <summary>Применяет полученный из Card период только к новой версии существующего лица.</summary>
    public void ApplyPeriod(IndividualCardForSave card)
    {
        if (!EditCard || CardId != 0 || PersonId is not > 0) return;
        card.От = From;
        card.До = To;
    }
}
