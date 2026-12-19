using System.Globalization;
using System.Text.RegularExpressions;
using Clayzor.Lib.Entities.Persons;
using Microsoft.AspNetCore.WebUtilities;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Результат разрешения ссылки либо причина её недоступности.</summary>
public sealed record PersonDossierLink(string? Address, string? Error)
{
    /// <summary>Ссылка доступна для открытия.</summary>
    public bool Available => !string.IsNullOrWhiteSpace(Address);
}

/// <summary>Строит ссылки досье по правилам legacy без небезопасной конкатенации.</summary>
public static class PersonDossierLinks
{
    /// <summary>Разрешает FormURL, URI_, URLParameters и специальные пункты 9/10.</summary>
    public static PersonDossierLink Resolve(PersonMenuItem item, int personId, int personType, IConfiguration config) =>
        Resolve(item.FormUrl, item.UrlParameters, item.Id, personId, personType, config);

    /// <summary>Строит ссылку с разрешёнными маршрутами и закодированными параметрами.</summary>
    public static PersonDossierLink Resolve(string? formUrl, string? urlParameters, int? itemId,
        int personId, int personType, IConfiguration config)
    {
        string? address = null;
        string? error = null;
        if (!string.IsNullOrWhiteSpace(formUrl) && formUrl != "aspect.aspx")
        {
            if (formUrl.StartsWith('@'))
            {
                var key = "URI_" + formUrl[1..];
                address = config[key];
                if (string.IsNullOrWhiteSpace(address)) error = $"Не настроен параметр {key}.";
            }
            else if (formUrl.StartsWith('/') && !formUrl.StartsWith("//") && !formUrl.Contains('\\'))
            {
                address = formUrl;
            }
            else if (Uri.TryCreate(formUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0)
            {
                address = uri.AbsoluteUri;
            }
            else
            {
                error = "Адрес формы не поддерживается.";
            }
        }
        else if (itemId is 9 or 10)
        {
            address = personType == 1
                ? $"/Requisites/Index?id=0&PersonID={personId}&type=1"
                : $"/Natural/Index?id=0&PersonID={personId}&type=2&act=1";
        }
        else
        {
            error = "Для команды не задан адрес формы.";
        }
        if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(address)) return new(null, error ?? "Адрес не задан.");

        if (urlParameters is not null)
        {
            if (urlParameters.StartsWith('@') && !urlParameters.Contains('=', StringComparison.Ordinal))
                urlParameters = config[urlParameters.Replace("@", "")];
            if (urlParameters is null) return new(null, "Не настроены параметры URL.");
            urlParameters = Regex.Replace(urlParameters, "@id", personId.ToString(CultureInfo.InvariantCulture), RegexOptions.IgnoreCase);
            var query = QueryHelpers.ParseQuery(urlParameters.TrimStart('?'));
            foreach (var parameter in query)
                address = QueryHelpers.AddQueryString(address, parameter.Key, parameter.Value.ToString());
        }
        else if (!address.Contains('?', StringComparison.Ordinal))
        {
            address = QueryHelpers.AddQueryString(address, "idclient", personId.ToString(CultureInfo.InvariantCulture));
        }
        return new(address, null);
    }
}
