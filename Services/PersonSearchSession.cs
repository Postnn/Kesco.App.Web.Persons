using Clayzor.Lib.Entities.Persons;
using Microsoft.Data.SqlClient;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Координирует условия, поколения и отображаемый результат поиска лиц.</summary>
public sealed class PersonSearchSession : IDisposable
{
    private CancellationTokenSource? _pending;
    private long _version;
    private bool _disposed;

    /// <summary>Текущие условия, включая неизменяемые внешние ограничения.</summary>
    public PersonSearchQuery Query { get; private set; } = new();

    /// <summary>Результат последнего актуального запроса.</summary>
    public IReadOnlyList<PersonSearchRow> Rows { get; private set; } = [];

    /// <summary>Поиск был явно запущен либо задан непустым текстом при входе.</summary>
    public bool HasQuery { get; private set; }

    /// <summary>Актуальный запрос ещё выполняется.</summary>
    public bool Loading { get; private set; }

    /// <summary>Последний актуальный запрос завершился SQL-ошибкой.</summary>
    public bool Failed { get; private set; }

    /// <summary>Процедура вернула больше строк, чем помещается на странице.</summary>
    public bool HasMore { get; private set; }

    /// <summary>Задаёт исходные условия без обращения к БД.</summary>
    public void Initialize(PersonSearchQuery query) => Query = query;

    /// <summary>Меняет текст без выполнения поиска и отменяет неактуальное чтение.</summary>
    public void EditSearch(string? text)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.Equals(Query.Search, text, StringComparison.Ordinal)) return;
        CancelPending();
        Query = Query.WithSearchText(text);
    }

    /// <summary>Выполняет начальный поиск только по execute или непустому тексту.</summary>
    public Task InitializeAsync(Func<PersonSearchQuery, int, CancellationToken, Task<PersonSearchDataResult>> read,
        int pageSize, bool execute, CancellationToken cancellationToken = default) =>
        execute || !string.IsNullOrWhiteSpace(Query.Search)
            ? SearchAsync(read, pageSize, cancellationToken)
            : Task.CompletedTask;

    /// <summary>Запускает одну явную команду поиска, включая поиск с пустым текстом.</summary>
    public Task EnterAsync(Func<PersonSearchQuery, int, CancellationToken, Task<PersonSearchDataResult>> read,
        int pageSize, CancellationToken cancellationToken = default) => SearchAsync(read, pageSize, cancellationToken);

    /// <summary>Отменяет прежнее чтение и принимает результат только последнего поколения.</summary>
    public async Task SearchAsync(Func<PersonSearchQuery, int, CancellationToken, Task<PersonSearchDataResult>> read,
        int pageSize, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending();
        var version = _version;
        var pending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _pending = pending;
        var query = Query;
        HasQuery = true;
        Loading = true;
        Failed = false;
        HasMore = false;
        Rows = [];
        try
        {
            var result = await read(query, pageSize, pending.Token);
            if (_disposed || version != _version || pending.IsCancellationRequested) return;
            Rows = result.Rows;
            HasMore = result.HasMore;
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested) { }
        catch (SqlException) when (!_disposed && version == _version)
        {
            Failed = true;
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

    /// <summary>Изменяет условия фильтра и отменяет поиск прежнего поколения.</summary>
    public void UpdateQuery(Func<PersonSearchQuery, PersonSearchQuery> update)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending();
        Query = update(Query);
    }

    /// <summary>Сбрасывает редактируемые условия, сохраняя результат и внешние ограничения.</summary>
    public void ResetEditable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending();
        Query = Query.ResetEditable();
    }

    private void CancelPending()
    {
        _version++;
        _pending?.Cancel();
        _pending = null;
        Loading = false;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPending();
    }
}
