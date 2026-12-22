using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Web.Controls.Components.Grid;
using Microsoft.Data.SqlClient;

namespace Kesco.App.Web.Persons.Services;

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

    /// <summary>Строки текущей страницы.</summary>
    public IReadOnlyList<PersonSearchRow> Rows { get; private set; } = [];

    /// <summary>Общее число строк результата.</summary>
    public int TotalCount { get; private set; }

    /// <summary>Текущий номер страницы.</summary>
    public int PageNumber { get; private set; } = 1;

    /// <summary>Текущий размер страницы.</summary>
    public int PageSize { get; private set; } = 40;

    /// <summary>Текущая колонка сортировки.</summary>
    public PersonSearchSortField SortField { get; private set; }

    /// <summary>Сортировка по убыванию.</summary>
    public bool SortDescending { get; private set; }

    /// <summary>Вторая видимая колонка сортировки.</summary>
    public PersonSearchSortField? SecondarySortField { get; private set; }

    /// <summary>Направление второй колонки сортировки.</summary>
    public bool SecondarySortDescending { get; private set; }

    /// <summary>Поиск был явно запущен либо задан непустым текстом при входе.</summary>
    public bool HasQuery { get; private set; }

    /// <summary>Актуальный запрос ещё выполняется.</summary>
    public bool Loading { get; private set; }

    /// <summary>Последнее актуальное чтение отменено изменением условий.</summary>
    public bool Canceled { get; private set; }

    /// <summary>Есть завершённый поиск, чьи результаты можно сохранить при отмене следующего чтения.</summary>
    public bool HasExecutedQuery => _executedQuery is not null;

    /// <summary>Последний актуальный запрос завершился SQL-ошибкой.</summary>
    public bool Failed { get; private set; }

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
        int pageSize, bool execute, CancellationToken cancellationToken = default) =>
        execute || !string.IsNullOrWhiteSpace(Query.Search)
            ? EnterAsync(read, pageSize, cancellationToken)
            : Task.CompletedTask;

    /// <summary>Запускает поиск с первой страницы, включая пустой текст.</summary>
    public Task SearchAsync(Func<PersonSearchQuery, PersonSearchPageRequest, CancellationToken, Task<PersonSearchDataResult>> read,
        int pageSize, CancellationToken cancellationToken = default) => EnterAsync(read, pageSize, cancellationToken);

    /// <summary>Запускает поиск с первой страницы, включая пустой текст.</summary>
    public Task EnterAsync(Func<PersonSearchQuery, PersonSearchPageRequest, CancellationToken, Task<PersonSearchDataResult>> read,
        int pageSize, CancellationToken cancellationToken = default)
    {
        PageSize = pageSize;
        PageNumber = 1;
        return SearchAsync(read, cancellationToken);
    }

    /// <summary>Применяет страницу, размер и сортировку из ClayGrid.</summary>
    public Task ChangePageAsync(Func<PersonSearchQuery, PersonSearchPageRequest, CancellationToken, Task<PersonSearchDataResult>> read,
        ClayDataQuery query, CancellationToken cancellationToken = default)
    {
        if (!HasQuery) return Task.CompletedTask;
        PageNumber = query.PageNumber;
        PageSize = query.PageSize;
        var sorts = query.SortColumns.Where(column => SortFieldFor(column.Column).HasValue).Take(2).ToArray();
        var sort = sorts.FirstOrDefault();
        SortField = SortFieldFor(sort?.Column) ?? PersonSearchSortField.Nickname;
        SortDescending = sort?.Desc == true;
        var secondary = sorts.Skip(1).FirstOrDefault();
        SecondarySortField = SortFieldFor(secondary?.Column);
        if (SecondarySortField == SortField) SecondarySortField = null;
        SecondarySortDescending = secondary?.Desc == true;
        return SearchAsync(read, cancellationToken, useExecutedQuery: true);
    }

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

    private async Task SearchAsync(Func<PersonSearchQuery, PersonSearchPageRequest, CancellationToken, Task<PersonSearchDataResult>> read,
        CancellationToken cancellationToken, bool useExecutedQuery = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending();
        var version = _version;
        var pending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _pending = pending;
        var query = useExecutedQuery ? _executedQuery ?? Query : Query;
        var request = new PersonSearchPageRequest(PageNumber, PageSize, SortField, SortDescending,
            SecondarySortField, SecondarySortDescending);
        HasQuery = true;
        Loading = true;
        Failed = false;
        Canceled = false;
        try
        {
            var result = await read(query, request, pending.Token);
            if (_disposed || version != _version || pending.IsCancellationRequested) return;
            Rows = result.Rows;
            TotalCount = result.TotalCount;
            _executedQuery = query;
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested) { }
        catch (SqlException)
        {
            if (!_disposed && version == _version)
            {
                Failed = true;
                Rows = [];
                TotalCount = 0;
            }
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
