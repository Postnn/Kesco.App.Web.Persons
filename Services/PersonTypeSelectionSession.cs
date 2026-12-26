using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Entities.PersonTypes;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Координирует черновик типов лица и отбрасывает ответы неактуального поколения.</summary>
public sealed class PersonTypeSelectionSession : IDisposable
{
    private readonly DbManager _db;
    private readonly PersonTypeLookup _lookup;
    private long _version;
    private int _saving;
    private bool _disposed;

    /// <summary>Создаёт координатор на существующем подключении DS_person.</summary>
    public PersonTypeSelectionSession(DbManager db)
    {
        _db = db;
        _lookup = new PersonTypeLookup(db);
    }

    /// <summary>Все выбранные ID, включая временно невидимые назначения.</summary>
    public IReadOnlyList<int> SelectedIds { get; private set; } = [];

    /// <summary>Видимые строки текущего черновика.</summary>
    public IReadOnlyList<AvailablePersonType> Current { get; private set; } = [];

    /// <summary>Темы, требующие уточнения; их наличие блокирует применение плана.</summary>
    public IReadOnlyList<int> ThemesToClarify { get; private set; } = [];

    /// <summary>Выполняется операция записи; повторный запуск отклоняется.</summary>
    public bool Saving => _saving != 0;

    /// <summary>Задаёт исходные ID без чтения и без автоприсвоения.</summary>
    public void Initialize(IEnumerable<int> ids)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var selected = ids.Distinct().ToArray();
        if (selected.Any(id => id <= 0)) throw new FormatException("Неверный код типа лица.");
        _version++;
        SelectedIds = selected;
        Current = [];
        ThemesToClarify = [];
    }

    /// <summary>Применяет расширенный выбор только если каждая тема имеет ровно один доступный тип.</summary>
    public Task<bool> ReplaceFromExtendedAsync(IEnumerable<int> themeIds, CancellationToken token = default) =>
        ReplaceAsync(themeIds, null, token);

    internal Task<bool> ChooseAsync(IEnumerable<int> themeIds, MudBlazor.IDialogService dialogs, CancellationToken token) =>
        ReplaceAsync(themeIds, dialogs, token);

    private async Task<bool> ReplaceAsync(IEnumerable<int> themeIds, MudBlazor.IDialogService? dialogs, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var version = ++_version;
        var originalIds = SelectedIds.ToArray();
        var current = await _lookup.ByIdsAsync(originalIds.Select(id => new PersonTypeKey(id)), token);
        var themes = themeIds.Distinct().ToArray();
        var available = await _lookup.ByThemesAsync(themes.Select(id => new ThemeKey(id)), token);
        if (!Live(version)) return false;
        var plan = PersonTypeSelection.FromExtended(themes, available);
        if (!plan.CanApply && dialogs is not null)
        {
            var selected = await Components.PersonCatalogDialog.ChooseAsync(dialogs, available,
                originalIds.Concat(plan.Rows.Select(x => x.Id)).Distinct().ToArray(), themes, true, token);
            if (!Live(version) || token.IsCancellationRequested || selected is null) return false;
            var rows = available.Where(x => selected.Contains(x.Id)).ToArray();
            if (themes.Except(rows.Select(x => x.ThemeId)).Any() || selected.Except(rows.Select(x => x.Id)).Any())
                return false;
            plan = new(rows.OrderBy(x => x.ThemeName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.CatalogName, StringComparer.OrdinalIgnoreCase).ToArray(), []);
        }
        return Apply(plan, version, originalIds.Except(current.Select(row => row.Id)).ToArray());
    }

    /// <summary>Добавляет тему либо открывает уточнение без изменения текущего набора.</summary>
    public async Task<bool> AddThemeAsync(int themeId, CancellationToken token = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var version = ++_version;
        var originalIds = SelectedIds.ToArray();
        var current = await _lookup.ByIdsAsync(originalIds.Select(id => new PersonTypeKey(id)), token);
        var available = await _lookup.ByThemesAsync([new ThemeKey(themeId)], token);
        var themes = await PersonTheme.ReadAsync(_db, null, token);
        if (!Live(version)) return false;
        var plan = PersonTypeSelection.AddTheme(current, themeId, available, themes);
        return Apply(plan, version, originalIds.Except(current.Select(row => row.Id)).ToArray());
    }

    /// <summary>Подтверждает каталоги одной темы; пустой или посторонний набор не применяется.</summary>
    public async Task<bool> ConfirmAsync(int themeId, IEnumerable<int> typeIds, CancellationToken token = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var version = ++_version;
        var originalIds = SelectedIds.ToArray();
        var current = await _lookup.ByIdsAsync(originalIds.Select(id => new PersonTypeKey(id)), token);
        var available = await _lookup.ByThemesAsync([new ThemeKey(themeId)], token);
        if (!Live(version)) return false;
        var plan = PersonTypeSelection.Confirm(current, themeId, typeIds, available);
        return Apply(plan, version, originalIds.Except(current.Select(row => row.Id)).ToArray());
    }

    /// <summary>Выполняет одну запись и после успеха обновляет только нужную секцию; Saving всегда снимается.</summary>
    public async Task<PersonTypeSaveStatus> SaveAsync(int sectionId,
        Func<CancellationToken, Task<PersonTypeSaveStatus>> write,
        Func<int, CancellationToken, Task> refresh, CancellationToken token = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (sectionId <= 0) throw new ArgumentOutOfRangeException(nameof(sectionId));
        if (Interlocked.CompareExchange(ref _saving, 1, 0) != 0) return PersonTypeSaveStatus.Conflict;
        try
        {
            var result = await write(token);
            if (result is PersonTypeSaveStatus.Saved or PersonTypeSaveStatus.NoChanges)
                await refresh(sectionId, token);
            return result;
        }
        finally
        {
            Volatile.Write(ref _saving, 0);
        }
    }

    /// <summary>Отменяет уточнение и ожидающие чтения, сохраняя подтверждённый состав.</summary>
    public void CancelChoice()
    {
        if (_disposed) return;
        _version++;
        ThemesToClarify = [];
    }

    /// <summary>Удаляет ровно один ID без повторов и обращения к БД.</summary>
    public void Remove(int typeId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _version++;
        Current = Current.Where(row => row.Id != typeId).ToArray();
        SelectedIds = SelectedIds.Where(id => id != typeId).ToArray();
        ThemesToClarify = [];
    }

    private bool Apply(PersonTypeSelectionPlan plan, long version, IReadOnlyList<int> preserved)
    {
        if (!Live(version)) return false;
        if (!plan.CanApply)
        {
            ThemesToClarify = plan.ThemesToClarify;
            return false;
        }
        Current = plan.Rows;
        SelectedIds = preserved.Concat(plan.Rows.Select(row => row.Id)).Distinct().Order().ToArray();
        ThemesToClarify = [];
        return true;
    }

    private bool Live(long version) => !_disposed && version == _version;

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _version++;
    }
}
