namespace Kesco.App.Web.Persons.Services;

/// <summary>Часть имени, для которой вызвана fn_TransLit.</summary>
public enum NaturalNameField
{
    /// <summary>Фамилия.</summary>
    LastName,
    /// <summary>Имя.</summary>
    FirstName,
    /// <summary>Отчество.</summary>
    MiddleName
}

/// <summary>Запрос транслитерации, связанный с полем, поколением и исходным текстом.</summary>
public sealed record NaturalTranslitRequest(NaturalNameField Field, long Version, string Source);

/// <summary>Отбрасывает поздние ответы и не перезаписывает ручную латиницу.</summary>
public sealed class NaturalTranslitSession
{
    private readonly Dictionary<NaturalNameField, long> _versions = [];
    private readonly HashSet<NaturalNameField> _manual = [];

    /// <summary>Фиксирует исходный текст и делает прежние ответы поля устаревшими.</summary>
    public NaturalTranslitRequest Begin(NaturalNameField field, string? source)
    {
        var version = _versions.GetValueOrDefault(field) + 1;
        _versions[field] = version;
        return new(field, version, source ?? "");
    }

    /// <summary>Явная команда перевода разрешает замену, но последующий ручной ввод снова получает приоритет.</summary>
    public NaturalTranslitRequest BeginExplicit(NaturalNameField field, string? source)
    {
        _manual.Remove(field);
        return Begin(field, source);
    }

    /// <summary>Ручной ввод имеет приоритет и отменяет ожидающий автоматический ответ.</summary>
    public void MarkManual(NaturalNameField field)
    {
        _manual.Add(field);
        _versions[field] = _versions.GetValueOrDefault(field) + 1;
    }

    /// <summary>Применяет ответ только к тому же поколению и исходному тексту; ручной ввод не затирается.</summary>
    public string? Apply(NaturalTranslitRequest request, string? currentSource, string? translation)
    {
        if (_manual.Contains(request.Field) || _versions.GetValueOrDefault(request.Field) != request.Version ||
            !string.Equals(request.Source, currentSource ?? "", StringComparison.Ordinal)) return null;
        _manual.Remove(request.Field);
        return translation ?? "";
    }
}
