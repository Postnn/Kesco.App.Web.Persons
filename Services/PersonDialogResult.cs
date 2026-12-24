using System.Text.Json;
using Clayzor.Lib.Entities.Persons;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Выбранное лицо с сохранением пустой подписи.</summary>
public sealed record PersonChoice(int Id, string Label);

/// <summary>Сериализация подтверждённых результатов выбора.</summary>
public static class PersonDialogResult
{
    /// <summary>Формирует JSON-массив value/label для control.</summary>
    public static string SelectionJson(IEnumerable<PersonChoice> choices) =>
        JsonSerializer.Serialize(choices.Select(choice => new { value = choice.Id.ToString(), label = choice.Label }));

    /// <summary>Формирует строку ID + U+001F + label для старого клиента.</summary>
    public static string LegacyText(PersonChoice choice) => $"{choice.Id}\u001F{choice.Label}";

    /// <summary>Разбирает типизированный результат Card с включительными календарными датами.</summary>
    public static PersonCardPeriodChoice? ParsePeriod(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("PersonID", out var id) || !id.TryGetInt32(out var personId) || personId <= 0)
                return null;
            DateTime? ReadDay(string name)
            {
                if (!root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return null;
                return value.ValueKind == JsonValueKind.String && value.TryGetDateTime(out var day) ? day.Date : throw new FormatException();
            }
            var from = ReadDay("From");
            var to = ReadDay("To");
            return from.HasValue && to.HasValue && from > to ? null : new(personId, from, to);
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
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
                result.Add(new(personId, label));
            }
            return result;
        }
        catch (JsonException) { return []; }
    }
}
