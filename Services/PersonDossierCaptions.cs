using System.Globalization;
using System.Resources;
using Clayzor.Lib.Entities.Persons;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Локализует ключи досье через ресурсы приложения, сохраняя подпись БД при неизвестном ключе.</summary>
public static class PersonDossierCaptions
{
    private static readonly ResourceManager Resources = new(
        "Kesco.App.Web.Persons.Resources.PersonDossier", typeof(PersonDossierCaptions).Assembly);

    /// <summary>Возвращает перевод для языка сотрудника либо исходную подпись.</summary>
    public static string Get(string? key, string fallback, string? language)
    {
        if (string.IsNullOrWhiteSpace(key)) return fallback;
        var culture = PersonInterfaceCulture.Resolve(language) switch
        {
            PersonInterfaceLanguage.Russian => CultureInfo.GetCultureInfo("ru"),
            PersonInterfaceLanguage.Estonian => CultureInfo.GetCultureInfo("et"),
            _ => CultureInfo.InvariantCulture
        };
        return Resources.GetString(key, culture) ?? fallback;
    }
}
