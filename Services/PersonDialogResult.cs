using System.Text.Json;
using System.Text.Json.Serialization;
using Clayzor.Lib.Entities.Persons;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Выбранное лицо с сохранением пустой подписи.</summary>
public sealed record PersonChoice(int Id, string Label, int? SectionId = null);

/// <summary>Сериализация подтверждённых результатов выбора.</summary>
public static class PersonDialogResult
{
    /// <summary>Формирует JSON-массив value/label для control.</summary>
    public static string SelectionJson(IEnumerable<PersonChoice> choices) =>
        JsonSerializer.Serialize(choices.Select(choice => new { value = choice.Id.ToString(), label = choice.Label }));

    /// <summary>Формирует строку ID + U+001F + label для старого клиента.</summary>
    public static string LegacyText(PersonChoice choice) => $"{choice.Id}\u001F{choice.Label}";

    /// <summary>Создаёт объект Card с явными ключами personID/from/to для JSRuntime camelCase.</summary>
    public static object PeriodValue(PersonCardPeriodChoice choice) => new PeriodWire
    {
        PersonID = choice.PersonId, From = choice.From, To = choice.To
    };

    /// <summary>Сериализует период тем же Web-контрактом, который применяет JSRuntime.</summary>
    public static string PeriodJson(PersonCardPeriodChoice choice) =>
        JsonSerializer.Serialize(PeriodValue(choice), JsonSerializerOptions.Web);

    /// <summary>Разбирает типизированный результат Card с включительными календарными датами.</summary>
    public static PersonCardPeriodChoice? ParsePeriod(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var value = JsonSerializer.Deserialize<PeriodWire>(json, JsonSerializerOptions.Web);
            if (value is null || value.PersonID <= 0) return null;
            var from = value.From?.Date;
            var to = value.To?.Date;
            return from.HasValue && to.HasValue && from > to ? null : new(value.PersonID, from, to);
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    private sealed class PeriodWire
    {
        [JsonPropertyName("personID"), JsonRequired]
        public int PersonID { get; set; }

        [JsonPropertyName("from"), JsonRequired]
        public DateTime? From { get; set; }

        [JsonPropertyName("to"), JsonRequired]
        public DateTime? To { get; set; }
    }

    /// <summary>Разбирает строго типизированный массив; пустой массив не является выбором.</summary>
    public static IReadOnlyList<PersonChoice> ParseSelection(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return [];
            var result = new List<PersonChoice>();
            var ids = new HashSet<int>();
            foreach (var row in document.RootElement.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("value", out var id)) return [];
                var text = id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var number)
                    ? number.ToString() : id.ValueKind == JsonValueKind.String ? id.GetString() : null;
                if (!int.TryParse(text, out var personId) || personId <= 0 || !ids.Add(personId)) return [];
                var label = row.TryGetProperty("label", out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString() ?? "" : "";
                int? sectionId = null;
                if (row.TryGetProperty("sectionId", out var section) && section.ValueKind != JsonValueKind.Null)
                {
                    if (section.ValueKind != JsonValueKind.Number || !section.TryGetInt32(out var parsed) || parsed <= 0)
                        return [];
                    sectionId = parsed;
                }
                result.Add(new(personId, label, sectionId));
            }
            return result;
        }
        catch (JsonException) { return []; }
    }
}
