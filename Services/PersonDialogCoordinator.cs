using System.Collections.Concurrent;
using Clayzor.Lib.Web.Controls.Services;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Разделяет выбор, изменение секции и отмену в адресном транспорте Clayzor.</summary>
public sealed class PersonDialogCoordinator(ClayDialogRegistry registry)
{
    private readonly ConcurrentDictionary<string, string> _sections = new();

    /// <summary>Регистрирует одноразовый выбор с разбором массива на границе.</summary>
    public string Select(string owner, string control, Func<IReadOnlyList<PersonChoice>, Task> accept) =>
        registry.Register(owner, control, null, async message =>
        {
            if (message.Kind != "select") return;
            var choices = PersonDialogResult.ParseSelection(message.Value);
            if (choices.Count > 0) await accept(choices);
        });

    /// <summary>Регистрирует одно обновление секции без повторного callback выбора.</summary>
    public string Section(string owner, int personId, int sectionId, Func<Task> refresh)
    {
        if (personId <= 0 || sectionId <= 0) throw new ArgumentOutOfRangeException(nameof(sectionId));
        var key = registry.Register(owner, "section", SectionKey(personId, sectionId), async message =>
        {
            if (message.Kind == "select") await refresh();
        });
        _sections[key] = SectionKey(personId, sectionId);
        return key;
    }

    /// <summary>Подтверждает изменение конкретной секции один раз.</summary>
    public async Task<bool> CompleteSectionAsync(string owner, string key, int personId, int sectionId)
    {
        if (!_sections.TryGetValue(key, out var expected) || expected != SectionKey(personId, sectionId)) return false;
        var delivered = await registry.DeliverAsync(owner, key, new("select", "section"));
        if (delivered) _sections.TryRemove(key, out _);
        return delivered;
    }

    /// <summary>Отмена освобождает регистрацию без записи, callback и навигации.</summary>
    public void Cancel(string key)
    {
        _sections.TryRemove(key, out _);
        registry.Release(key);
    }

    private static string SectionKey(int personId, int sectionId) => $"person:{personId}:section:{sectionId}";
}
