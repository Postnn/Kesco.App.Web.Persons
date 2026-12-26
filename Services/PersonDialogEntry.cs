using Clayzor.Lib.Web.Controls.Services;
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
    string? CallbackKey, string? CallbackUrl, int? SectionId, string Title, int[] SelectedIds, string? ReturnFormat = null)
{
    private string? StaticDeliveryError { get; init; }

    /// <summary>Причина, по которой выбор нельзя доставить вызывающей форме.</summary>
    public string? DeliveryError => StaticDeliveryError ?? (Return is PersonReturnMode.Browse or PersonReturnMode.Clay ? null :
        string.IsNullOrWhiteSpace(CallbackUrl) && string.IsNullOrWhiteSpace(CallbackKey)
            ? "Для этого вызова не задан канал передачи результата." : null);

    /// <summary>Разрешён ли возврат значения без подмены его простым закрытием.</summary>
    public bool CanDeliver => Return != PersonReturnMode.Browse && DeliveryError is null;
    /// <summary>Разбирает параметры страницы и отклоняет конфликтующие режимы.</summary>
    public static PersonDialogEntry Parse(Uri address, IConfiguration config)
    {
        var query = QueryHelpers.ParseQuery(address.Query);
        string? Read(string key)
        {
            if (!query.TryGetValue(key, out var value)) return null;
            if (value.Count > 1) throw new FormatException($"Параметр {key} задан повторно.");
            return value.ToString();
        }
        if (!int.TryParse(Read("clid") ?? "0", NumberStyles.None, CultureInfo.InvariantCulture, out var clid))
            throw new FormatException("Неверный код клиента.");
        int? section = Read("sectionId") is { Length: > 0 } value
            ? int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
                ? parsed : throw new FormatException("Неверный раздел досье.")
            : null;
        var control = Read("control") ?? "";
        var returnFormat = Read("returnFormat");
        if (returnFormat is not null && returnFormat != "items")
            throw new FormatException("Неподдерживаемый формат возврата лица.");
        if (Read("returnAck") is not (null or "1")) throw new FormatException("Неверный режим подтверждения возврата.");
        if (!query.ContainsKey("return") && (query.ContainsKey("requestId") || query.ContainsKey("returnOrigin") || returnFormat is not null))
            throw new FormatException("Режим возврата не задан явно.");
        var mode = Read("return") ?? "0";
        var result = mode switch
        {
            "0" when control.Length == 0 => PersonReturnMode.Browse,
            "1" when query.ContainsKey("requestId") || query.ContainsKey("returnOrigin") => PersonReturnMode.Clay,
            "1" when control.Length > 0 => PersonReturnMode.Mvc,
            "1" => PersonReturnMode.Legacy,
            _ => throw new FormatException("Неверный или конфликтующий режим возврата лица.")
        };
        if (result != PersonReturnMode.Clay && returnFormat is not null)
            throw new FormatException("returnFormat=items поддерживается только для адресного вызова Clay.");
        if (result == PersonReturnMode.Clay && (!string.IsNullOrEmpty(Read("callbackUrl")) || !string.IsNullOrEmpty(Read("callbackKey"))))
            throw new FormatException("Смешаны несовместимые способы возврата.");
        if (result == PersonReturnMode.Browse && (query.ContainsKey("requestId") || query.ContainsKey("returnOrigin") || returnFormat is not null))
            throw new FormatException("Режим просмотра конфликтует с параметрами возврата.");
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
            if (!Guid.TryParseExact(Read("requestId"), "N", out _) ||
                !ClayReturnOrigins.Allows(address, origin, ClayReturnOrigins.For(config, "Persons")))
                throw new FormatException("Не подтверждён адрес вызывающего окна.");
        }
        var callbackKey = Read("callbackKey");
        var callbackUrl = Read("callbackUrl");
        var entry = new PersonDialogEntry(clid, control, result, callbackKey, callbackUrl, section,
            Read("title") ?? "", ids, returnFormat);
        return entry with { StaticDeliveryError = ValidateCallback(address, config, result, control, callbackKey, callbackUrl) };
    }

    private static string? ValidateCallback(Uri address, IConfiguration config, PersonReturnMode mode,
        string control, string? key, string? callback)
    {
        if (mode is PersonReturnMode.Browse or PersonReturnMode.Clay) return null;
        var effectiveControl = control;
        var effectiveKey = key ?? "";
        if (!string.IsNullOrWhiteSpace(callback))
        {
            if (!Uri.TryCreate(address, callback, out var target) || target.Scheme is not ("http" or "https") ||
                target.UserInfo.Length > 0 || target.Fragment.Length > 0 ||
                !target.AbsolutePath.EndsWith("/DialogResult.ashx", StringComparison.OrdinalIgnoreCase) || !Trusted(address, target, config))
                return "Некорректный адрес callbackUrl для передачи результата.";
            var targetQuery = QueryHelpers.ParseQuery(target.Query);
            if (targetQuery.ContainsKey("version") || targetQuery.ContainsKey("signal"))
                return "Адрес служебного запроса не принимает результат выбора.";
            if (effectiveControl.Length == 0) effectiveControl = targetQuery.GetValueOrDefault("control").ToString();
            if (effectiveKey.Length == 0) effectiveKey = targetQuery.GetValueOrDefault("callbackkey").ToString();
            if (effectiveKey.Length == 0 && targetQuery.ContainsKey("callbackkey"))
                return "Пустой callbackKey в параметрах callbackUrl.";
        }
        if (effectiveKey.Length > 0 && effectiveControl.Length == 0)
            return "Для callbackKey не задан control в параметрах callbackUrl.";
        return null;
    }

    private static bool Trusted(Uri site, Uri target, IConfiguration config) =>
        site.GetLeftPart(UriPartial.Authority).Equals(target.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase) ||
        config.GetSection("ClayDialog:TrustedOrigins").GetChildren().Any(item =>
            string.Equals(item.Value?.TrimEnd('/'), target.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase));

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
