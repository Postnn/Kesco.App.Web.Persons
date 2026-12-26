using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Web.Controls.Components.Grid;
using Microsoft.Data.SqlClient;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Строка, фильтр и поколение последней принятой выдачи для явного выбора.</summary>
public sealed record PersonSearchSelection(PersonSearchRow Row, PersonSearchQuery Query, long Version);

/// <summary>Координирует условия, страницы, сортировку и поколения поиска лиц.</summary>
public sealed class PersonSearchSession : IDisposable
{
    private CancellationTokenSource? _pending;
    private PersonSearchQuery? _executedQuery;
    private long _version;
    private bool _disposed;

    /// <summary>Текущие условия, включая неизменяемые внешние ограничения.</summary>
    public PersonSearchQuery Query { get; private set; } = new();

    /// <summary>Последний выполненный фильтр для проверки выбора; до поиска — текущий.</summary>
    public PersonSearchQuery SelectionQuery => _executedQuery ?? Query;

    /// <summary>Строки последней принятой страницы.</summary>
    public IReadOnlyList<PersonSearchRow> Rows { get; private set; } = [];

    /// <summary>Общее число строк последнего принятого результата.</summary>
    public int TotalCount { get; private set; }

    /// <summary>Номер последней принятой страницы.</summary>
    public int PageNumber { get; private set; } = 1;

    /// <summary>Размер последней принятой страницы.</summary>
    public int PageSize { get; private set; } = 40;

    /// <summary>Первая принятая колонка сортировки.</summary>
    public PersonSearchSortField SortField { get; private set; }

    /// <summary>Направление первой принятой сортировки.</summary>
    public bool SortDescending { get; private set; }

    /// <summary>Вторая принятая колонка сортировки.</summary>
    public PersonSearchSortField? SecondarySortField { get; private set; }

    /// <summary>Направление второй принятой сортировки.</summary>
    public bool SecondarySortDescending { get; private set; }

    /// <summary>Поиск был явно запущен либо задан непустым текстом при входе.</summary>
    public bool HasQuery { get; private set; }

    /// <summary>Актуальный запрос ещё выполняется.</summary>
    public bool Loading { get; private set; }

    /// <summary>Последнее актуальное чтение отменено изменением условий.</summary>
    public bool Canceled { get; private set; }

    /// <summary>Есть завершённый поиск, чьи результаты можно сохранить при отмене следующего чтения.</summary>
    public bool HasExecutedQuery => _executedQuery is not null;

    /// <summary>Поколение запрошенного состояния для синхронизации визуальных контролов.</summary>
    public long StateVersion => _version;

    /// <summary>Последний актуальный запрос завершился SQL-ошибкой.</summary>
    public bool Failed { get; private set; }
    /// <summary>Пояснение к неверному вводу до чтения данных.</summary>
    public string? ValidationError { get; private set; }

    /// <summary>После повторного чтения страница снова исчезла; поиск можно повторить.</summary>
    public bool RecoveryFailed { get; private set; }

    /// <summary>Задаёт исходные условия без обращения к БД.</summary>
    public void Initialize(PersonSearchQuery query)
    {
        CancelPending();
        Query = query;
        Rows = [];
        TotalCount = 0;
        PageNumber = 1;
        PageSize = 40;
        SortField = PersonSearchSortField.Nickname;
        SortDescending = false;
        SecondarySortField = null;
        SecondarySortDescending = false;
        HasQuery = false;
        Canceled = false;
        Failed = false;
        RecoveryFailed = false;
        _executedQuery = null;
    }

    /// <summary>Меняет текст без выполнения поиска и отменяет неактуальное чтение.</summary>
    public void EditSearch(string? text)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.Equals(Query.Search, text, StringComparison.Ordinal)) return;
        CancelPending(true);
        Query = Query.WithSearchText(text);
    }

    /// <summary>Выполняет начальный поиск только по execute или непустому тексту.</summary>
    public Task InitializeAsync(Func<PersonSearchQuery, PersonSearchPageRequest, CancellationToken, Task<PersonSearchDataResult>> read,
        int pageSize, bool execute, CancellationToken cancellationToken = default)
    {
        if (execute || !string.IsNullOrWhiteSpace(Query.Search))
            return EnterAsync(read, pageSize, cancellationToken);
        PageSize = pageSize;
        return Task.CompletedTask;
    }

    /// <summary>Запускает поиск с первой страницы, включая пустой текст.</summary>
    public Task SearchAsync(Func<PersonSearchQuery, PersonSearchPageRequest, CancellationToken, Task<PersonSearchDataResult>> read,
        int pageSize, CancellationToken cancellationToken = default) => EnterAsync(read, pageSize, cancellationToken);

    /// <summary>Запускает поиск с первой страницы, включая пустой текст.</summary>
    public Task EnterAsync(Func<PersonSearchQuery, PersonSearchPageRequest, CancellationToken, Task<PersonSearchDataResult>> read,
        int pageSize, CancellationToken cancellationToken = default)
    {
        var request = new PersonSearchPageRequest(1, pageSize, SortField, SortDescending,
            SecondarySortField, SecondarySortDescending);
        return SearchAsync(read, cancellationToken, request);
    }

    /// <summary>Применяет страницу, размер и сортировку только после успешного чтения.</summary>
    public Task<bool> ChangePageAsync(Func<PersonSearchQuery, PersonSearchPageRequest, CancellationToken, Task<PersonSearchDataResult>> read,
        ClayDataQuery query, CancellationToken cancellationToken = default)
    {
        if (!HasQuery) return Task.FromResult(false);
        var sorts = query.SortColumns.Where(column => SortFieldFor(column.Column).HasValue).Take(2).ToArray();
        var sort = sorts.FirstOrDefault();
        var primary = SortFieldFor(sort?.Column) ?? PersonSearchSortField.Nickname;
        var secondary = SortFieldFor(sorts.Skip(1).FirstOrDefault()?.Column);
        if (secondary == primary) secondary = null;
        var request = new PersonSearchPageRequest(query.PageNumber, query.PageSize, primary, sort?.Desc == true,
            secondary, sorts.Skip(1).FirstOrDefault()?.Desc == true);
        return SearchAsync(read, cancellationToken, request, useExecutedQuery: true);
    }

    /// <summary>Фиксирует строку только в стабильной принятой выдаче.</summary>
    public PersonSearchSelection? CaptureSelection(PersonSearchRow row)
    {
        if (_disposed || Loading || Failed || _executedQuery is null || Rows.All(item => !ReferenceEquals(item, row))) return null;
        return new(row, _executedQuery, _version);
    }

    /// <summary>Проверяет, что выдача и явный выбор не сменились во время ожидания.</summary>
    public bool IsSelectionCurrent(PersonSearchSelection selection) =>
        !_disposed && !Loading && !Failed && selection.Version == _version &&
        ReferenceEquals(selection.Query, _executedQuery) && Rows.Any(item => ReferenceEquals(item, selection.Row));

    /// <summary>Изменяет условия фильтра и отменяет поиск прежнего поколения.</summary>
    public void UpdateQuery(Func<PersonSearchQuery, PersonSearchQuery> update)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending(true);
        Query = update(Query);
    }

    /// <summary>Сбрасывает редактируемые условия, сохраняя результат и внешние ограничения.</summary>
    public void ResetEditable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending(true);
        Query = Query.ResetEditable();
    }

    private async Task<bool> SearchAsync(
        Func<PersonSearchQuery, PersonSearchPageRequest, CancellationToken, Task<PersonSearchDataResult>> read,
        CancellationToken cancellationToken, PersonSearchPageRequest request, bool useExecutedQuery = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending();
        var version = _version;
        var pending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _pending = pending;
        var query = useExecutedQuery ? _executedQuery ?? Query : Query;
        HasQuery = true;
        Loading = true;
        Failed = false;
        RecoveryFailed = false;
        Canceled = false;
        try
        {
            var result = await read(query, request, pending.Token);
            if (_disposed || version != _version || pending.IsCancellationRequested) return false;
            if (result.TotalCount == 0)
            {
                request = request with { PageNumber = 1 };
                result = new PersonSearchDataResult([], 0);
            }
            else
            {
                var lastPage = 1 + (result.TotalCount - 1) / request.PageSize;
                if (request.PageNumber > lastPage)
                {
                    request = request with { PageNumber = lastPage };
                    result = await read(query, request, pending.Token);
                    if (_disposed || version != _version || pending.IsCancellationRequested) return false;
                    if (result.TotalCount == 0)
                    {
                        request = request with { PageNumber = 1 };
                        result = new PersonSearchDataResult([], 0);
                    }
                    else if (request.PageNumber > 1 + (result.TotalCount - 1) / request.PageSize || result.Rows.Count == 0)
                    {
                        Failed = true;
                        RecoveryFailed = true;
                        Rows = [];
                        TotalCount = 0;
                        _executedQuery = null;
                        return false;
                    }
                }
            }
            Rows = result.Rows;
            TotalCount = result.TotalCount;
            PageNumber = request.PageNumber;
            PageSize = request.PageSize;
            SortField = request.SortField;
            SortDescending = request.Descending;
            SecondarySortField = request.SecondarySortField;
            SecondarySortDescending = request.SecondaryDescending;
            _executedQuery = query;
            return true;
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested) { return false; }
        catch (Exception error) when (error is SqlException or FormatException)
        {
            if (!_disposed && version == _version)
            {
                ValidationError = error is FormatException ? error.Message : null;
                Failed = true;
                Rows = [];
                TotalCount = 0;
                _executedQuery = null;
            }
            return false;
        }
        finally
        {
            if (version == _version)
            {
                Loading = false;
                _pending = null;
            }
            pending.Dispose();
        }
    }

    private static PersonSearchSortField? SortFieldFor(string? column) => column switch
    {
        "INN" => PersonSearchSortField.Inn,
        "Nickname" or "Nickname, ID" or "Name" => PersonSearchSortField.Nickname,
        _ => null
    };

    private void CancelPending(bool markCanceled = false)
    {
        if (markCanceled && _pending is null && !Loading) return;
        var canceled = markCanceled && Loading;
        _version++;
        _pending?.Cancel();
        _pending = null;
        Loading = false;
        if (canceled)
        {
            Canceled = true;
            Failed = false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPending();
    }
}
