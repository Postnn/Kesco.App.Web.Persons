using System.Text.Json;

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
