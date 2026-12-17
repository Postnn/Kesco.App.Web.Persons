using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Подтверждённый способ завершения формы Persons.</summary>
public enum PersonReturnMode
{
    /// <summary>Обычный просмотр.</summary>
    Browse,
    /// <summary>Адресный результат ClaySelect.</summary>
    Clay,
    /// <summary>JSON-массив value/label.</summary>
    Mvc,
    /// <summary>Строка ID + U+001F + label.</summary>
    Legacy
}

/// <summary>Типизированные параметры окна Persons без исполняемого клиентского кода.</summary>
public sealed record PersonDialogEntry(int Clid, string Control, PersonReturnMode Return,
    string? CallbackKey, string? CallbackUrl, int? SectionId, string Title, int[] SelectedIds)
{
    /// <summary>Разбирает параметры страницы и отклоняет конфликтующие режимы.</summary>
    public static PersonDialogEntry Parse(Uri address, IConfiguration config)
    {
        var query = QueryHelpers.ParseQuery(address.Query);
        string? Read(string key) => query.TryGetValue(key, out var value) ? value.ToString() : null;
        if (!int.TryParse(Read("clid") ?? "0", NumberStyles.None, CultureInfo.InvariantCulture, out var clid))
            throw new FormatException("Неверный код клиента.");
        int? section = Read("sectionId") is { Length: > 0 } value
            ? int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
                ? parsed : throw new FormatException("Неверный раздел досье.")
            : null;
        var control = Read("control") ?? "";
        var mode = Read("return") ?? (query.ContainsKey("requestId") ? "1" : "0");
        var result = mode switch
        {
            "0" when control.Length == 0 => PersonReturnMode.Browse,
            "1" when query.ContainsKey("requestId") || query.ContainsKey("returnOrigin") => PersonReturnMode.Clay,
            "1" when control.Length > 0 => PersonReturnMode.Mvc,
            "1" => PersonReturnMode.Legacy,
            _ => throw new FormatException("Неверный или конфликтующий режим возврата лица.")
        };
        if (Read("mvc") is not (null or "1" or "4")) throw new FormatException("Неверный режим MVC.");
        var ids = Read("ids") is { Length: > 0 } list
            ? list.Split(',', StringSplitOptions.TrimEntries).Select(id =>
                int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
                    ? value : throw new FormatException("Неверный код выбранного лица.")).ToArray()
            : [];
        if (ids.Distinct().Count() != ids.Length) throw new FormatException("Повторный код выбранного лица.");
        if (result == PersonReturnMode.Clay)
        {
            var origin = Read("returnOrigin");
            if (!Guid.TryParseExact(Read("requestId"), "N", out _) || origin != address.GetLeftPart(UriPartial.Authority) &&
                !config.GetSection("Persons:ReturnOrigins").GetChildren().Any(x => origin != null && x.Value == origin))
                throw new FormatException("Не подтверждён адрес вызывающего окна.");
        }
        return new(clid, control, result, Read("callbackKey"), Read("callbackUrl"), section, Read("title") ?? "", ids);
    }

    /// <summary>Принимает Start только для локального Search и отклоняет внешний callback.</summary>
    public static string? Start(Uri current, string? clientContext)
    {
        if (string.IsNullOrWhiteSpace(clientContext)) return null;
        try
        {
            using var json = JsonDocument.Parse(clientContext);
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("url", out var property) || property.ValueKind != JsonValueKind.String)
                return null;
            var url = property.GetString();
            if (url == null || !url.StartsWith('/') || url.StartsWith("//") || url.Contains('\\')) return null;
            var target = new Uri(current, url);
            var pathBase = current.AbsolutePath.TrimEnd('/');
            if (target.AbsolutePath is not ("/Search" or "/Search.aspx") &&
                target.AbsolutePath != pathBase + "/Search" && target.AbsolutePath != pathBase + "/Search.aspx") return null;
            _ = Parse(target, new ConfigurationBuilder().Build());
            return target.PathAndQuery;
        }
        catch (JsonException) { return null; }
        catch (FormatException) { return null; }
    }
}
