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
    private static readonly HashSet<string> KnownLocalRoutes = new(StringComparer.OrdinalIgnoreCase)
        { "Search", "Search.aspx", "Dossier", "Dossier.aspx", "Employee.aspx", "Card", "Card.aspx", "Card/Index", "Natural", "Natural.aspx", "Natural/Index", "Link", "Link.aspx", "Link/Index",
          "Juridical", "Juridical.aspx", "Juridical/Index", "Requisites", "Requisites.aspx", "Requisites/Index",
          "Contact", "Contact.aspx", "Contact/Index", "Synchronize", "Synchronize.aspx", "Synchronize/Index" };

    /// <summary>Разрешает FormURL, URI_, URLParameters и специальные пункты 9/10.</summary>
    public static PersonDossierLink Resolve(PersonMenuItem item, int personId, int personType, IConfiguration config,
        Uri baseUri) => Resolve(item.FormUrl, item.UrlParameters, item.Id, personId, personType, config, baseUri);

    /// <summary>Строит ссылку с разрешёнными маршрутами и закодированными параметрами.</summary>
    public static PersonDossierLink Resolve(string? formUrl, string? urlParameters, int? itemId,
        int personId, int personType, IConfiguration config, Uri baseUri)
    {
        string? address = null;
        string? error = null;
        if ((string.IsNullOrWhiteSpace(formUrl) || string.Equals(formUrl, "aspect.aspx", StringComparison.OrdinalIgnoreCase)) && itemId is 9 or 10)
        {
            var key = personType == 1 ? "URI_requisites_form" : "URI_natural_form";
            address = config[key];
            if (string.IsNullOrWhiteSpace(address))
            {
                // Сначала согласовать свободный период, затем открыть редактор выбранного вида лица.
                address = new Uri(baseUri, "Card.aspx").AbsoluteUri;
                urlParameters = $"idclient={personId}";
            }
            urlParameters ??= personType == 1
                ? $"id=0&PersonID={personId}&type=1"
                : $"id=0&PersonID={personId}&type=2&act=1";
        }
        else if (!string.IsNullOrWhiteSpace(formUrl) && !string.Equals(formUrl, "aspect.aspx", StringComparison.OrdinalIgnoreCase))
        {
            if (formUrl.StartsWith('@'))
            {
                if (string.Equals(formUrl, "@link_form", StringComparison.OrdinalIgnoreCase))
                    address = new Uri(baseUri, "Link.aspx").AbsoluteUri;
                else
                {
                    var key = "URI_" + formUrl[1..];
                    address = config[key];
                    if (string.IsNullOrWhiteSpace(address)) error = $"Не настроен параметр {key}.";
                }
            }
            else if (KnownLocalRoutes.Contains(formUrl.Split('?', '#')[0]) && !formUrl.Contains('\\'))
            {
                address = new Uri(baseUri, formUrl).AbsoluteUri;
            }
            else if (formUrl.StartsWith('/') && !formUrl.StartsWith("//") && !formUrl.Contains('\\'))
            {
                var relative = formUrl.TrimStart('/');
                var route = relative.Split('?', '#')[0];
                if (!KnownLocalRoutes.Contains(route))
                    error = $"Локальная форма {route} ещё не перенесена.";
                else
                    address = new Uri(baseUri, relative).AbsoluteUri;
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
        else
        {
            error = "Для команды не задан адрес формы.";
        }
        if (string.IsNullOrWhiteSpace(error) && !string.IsNullOrWhiteSpace(address))
        {
            if (address.StartsWith('/') && !address.StartsWith("//") && !address.Contains('\\'))
            {
                var relative = address.TrimStart('/');
                var route = relative.Split('?', '#')[0];
                if (!KnownLocalRoutes.Contains(route)) error = $"Локальная форма {route} ещё не перенесена.";
                else address = new Uri(baseUri, relative).AbsoluteUri;
            }
            else if (Uri.TryCreate(address, UriKind.Absolute, out var absolute))
            {
                if (absolute.Scheme is not ("http" or "https") || absolute.UserInfo.Length != 0)
                    error = "Адрес формы не поддерживается.";
                else
                    address = absolute.AbsoluteUri;
            }
            else
            {
                error = "Адрес формы не поддерживается.";
            }
        }
        if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(address)) return new(null, error ?? "Адрес не задан.");
        if (urlParameters is not null)
        {
            if (urlParameters.StartsWith('@') && !urlParameters.Contains('=', StringComparison.Ordinal))
            {
                var key = urlParameters[1..];
                urlParameters = config[key];
                // В MVC эти восемь направлений были заданы в Web.config самого Persons.
                if (urlParameters is null && new Uri(baseUri, address).AbsolutePath.Equals(
                    new Uri(baseUri, "Link.aspx").AbsolutePath, StringComparison.OrdinalIgnoreCase) &&
                    baseUri.IsBaseOf(new Uri(baseUri, address)))
                {
                    var link = Regex.Match(key, @"^link_([pc])([1-4])_Params$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    if (link.Success)
                    {
                        var side = link.Groups[1].Value.Equals("p", StringComparison.OrdinalIgnoreCase) ? "Parent" : "Child";
                        urlParameters = $"PersonLink{side}=@id&PersonLinkType={link.Groups[2].Value}";
                    }
                }
            }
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

    /// <summary>Назначает единственный ключ строки и новый канал items, оставляя предметные параметры ссылки.</summary>
    internal static string ForExternalEdit(string address, int rowId, int sectionId, bool hideOldVersion)
    {
        var uri = new Uri(address, UriKind.Absolute);
        var query = QueryHelpers.ParseQuery(uri.Query);
        foreach (var key in new[] { "id", "sectionId", "hideOldVer", "return", "returnFormat", "requestId",
            "returnOrigin", "returnAck", "mvc", "callbackUrl", "callbackKey", "multiReturn", "control" })
            query.Remove(key);
        query["id"] = rowId.ToString(CultureInfo.InvariantCulture);
        query["sectionId"] = sectionId.ToString(CultureInfo.InvariantCulture);
        if (hideOldVersion) query["hideOldVer"] = "true";
        query["return"] = "1";
        query["returnFormat"] = "items";
        return QueryHelpers.AddQueryString(uri.GetLeftPart(UriPartial.Path) + uri.Fragment, query);
    }
}
