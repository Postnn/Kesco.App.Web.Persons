using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Ссылка на ресурс из унаследованного текстового поля досье.</summary>
public sealed record PersonResourceReference(int Id, string Caption);

/// <summary>Извлекает только безопасные подписи и положительные ID элементов a.resourceRef.</summary>
public static class PersonResourceReferenceParser
{
    private static readonly Regex Elements = new("<a\\b(?<attributes>[^>]*)>(?<caption>.*?)</a\\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>Возвращает каждую ссылку независимо; остальной HTML остаётся неисполняемым текстом.</summary>
    public static IReadOnlyList<PersonResourceReference> Read(string? field)
    {
        if (string.IsNullOrWhiteSpace(field)) return [];
        var result = new List<PersonResourceReference>();
        foreach (Match element in Elements.Matches(field))
        {
            var attributes = element.Groups["attributes"].Value;
            var classes = Attribute(attributes, "class");
            if (classes is null || !classes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    .Contains("resourceRef", StringComparer.OrdinalIgnoreCase)) continue;
            var rawId = Attribute(attributes, "data-id");
            if (!int.TryParse(rawId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0) continue;
            var caption = WebUtility.HtmlDecode(Regex.Replace(element.Groups["caption"].Value, "<.*?>", string.Empty,
                RegexOptions.Singleline)).Trim();
            result.Add(new(id, caption));
        }
        return result;
    }

    private static string? Attribute(string attributes, string name)
    {
        var match = Regex.Match(attributes, "(?:^|\\s)" + Regex.Escape(name) +
            "\\s*=\\s*(?:\"(?<value>[^\"]*)\"|'(?<value>[^']*)')",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? match.Groups["value"].Value : null;
    }
}
