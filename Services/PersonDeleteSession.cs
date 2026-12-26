using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Persons;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Состояние раздельных предпросмотров и однократного подтверждения удаления.</summary>
public sealed class PersonDeleteSession : IDisposable
{
    private readonly DbManager _sourcePersons;
    private readonly DbManager _replacementPersons;
    private readonly Func<DbManager, DbManager> _replacementFactory;
    private readonly DbManager _users;
    private readonly string? _windowsPrincipal;
    private CancellationTokenSource? _sourceCts;
    private CancellationTokenSource? _replacementCts;
    private CancellationTokenSource? _execution;
    private bool _disposed;
    private bool _completed;

    /// <summary>Создаёт сессию с независимыми чтениями сторон.</summary>
    public PersonDeleteSession(DbManager sourcePersons, DbManager replacementPersons,
        DbManager users, string? windowsPrincipal = null, Func<DbManager, DbManager>? replacementFactory = null)
    {
        _sourcePersons = sourcePersons;
        _replacementPersons = replacementPersons;
        _replacementFactory = replacementFactory ?? (db => db.CreateIndependent());
        _users = users;
        _windowsPrincipal = windowsPrincipal;
        ExecutionAllowed = PersonDeleteWriteGate.IsAllowed(users);
    }

    /// <summary>Текущий источник удаления.</summary>
    public int? SourceId { get; private set; }
    /// <summary>Текущая замена.</summary>
    public int? ReplacementId { get; private set; }
    /// <summary>Явно выбранный режим.</summary>
    public PersonDeleteMode Mode { get; private set; }
    /// <summary>Разрешён изолированный вызов записи.</summary>
    public bool ExecutionAllowed { get; }
    /// <summary>Загружается источник.</summary>
    public bool LoadingSource { get; private set; }
    /// <summary>Не удалось загрузить доступную сторону для сравнения.</summary>
    public bool SourceFailed { get; private set; }
    /// <summary>Загружается замена.</summary>
    public bool LoadingReplacement { get; private set; }
    /// <summary>Не удалось загрузить доступную сторону для сравнения.</summary>
    public bool ReplacementFailed { get; private set; }
    /// <summary>Выполняется запись.</summary>
    public bool Executing { get; private set; }
    /// <summary>Исход записи неизвестен, повтор запрещён.</summary>
    public bool Uncertain { get; private set; }
    /// <summary>Результат успешной операции.</summary>
    public int? Result { get; private set; }
    /// <summary>Текущий предпросмотр источника.</summary>
    public PersonDeleteParty? SourcePreview { get; private set; }
    /// <summary>Текущий предпросмотр замены.</summary>
    public PersonDeleteParty? ReplacementPreview { get; private set; }
    /// <summary>Последняя подготовленная пара.</summary>
    public PersonDeletePreview? ConfirmationPreview { get; private set; }

    /// <summary>Проверяет возможность перейти к подтверждению.</summary>
    public bool CanExecute => ExecutionAllowed && !_disposed && !_completed && !Executing && !Uncertain && !LoadingSource && !LoadingReplacement &&
        SourcePreview is { CanDelete: true } && Mode is (PersonDeleteMode.WithReplacement or PersonDeleteMode.WithoutReplacement) &&
        (Mode != PersonDeleteMode.WithReplacement || ReplacementPreview is not null && ReplacementId != SourceId) &&
        (Mode != PersonDeleteMode.WithoutReplacement || ReplacementId is null);

    /// <summary>Меняет источник, немедленно очищает его превью и отменяет прежнее чтение.</summary>
    public Task SetSourceAsync(int? value)
    {
        if (_disposed || SourceId == value && (LoadingSource || SourcePreview is not null)) return Task.CompletedTask;
        SourceFailed = false;
        SourceId = value;
        SourcePreview = null;
        Invalidate();
        CancelSource();
        if (value is not > 0) return Task.CompletedTask;
        LoadingSource = true;
        return LoadSourceAsync(value.Value);
    }

    /// <summary>Меняет замену, немедленно очищает её превью и отменяет прежнее чтение.</summary>
    public Task SetReplacementAsync(int? value)
    {
        if (_disposed || ReplacementId == value && (LoadingReplacement || ReplacementPreview is not null)) return Task.CompletedTask;
        ReplacementFailed = false;
        ReplacementId = value;
        ReplacementPreview = null;
        Invalidate();
        CancelReplacement();
        if (value is not > 0) return Task.CompletedTask;
        LoadingReplacement = true;
        return LoadReplacementAsync(value.Value);
    }

    /// <summary>Меняет режим и сбрасывает согласие.</summary>
    public void SetMode(PersonDeleteMode value)
    {
        if (Mode == value) return;
        Mode = value;
        Invalidate();
        if (value == PersonDeleteMode.WithReplacement) return;
        ReplacementId = null;
        ReplacementFailed = false;
        ReplacementPreview = null;
        CancelReplacement();
    }

    /// <summary>Формирует снимок подтверждения из текущих сторон без вызова записи.</summary>
    public PersonDeletePreview? CreateConfirmation()
    {
        if (!CanExecute || SourcePreview is null) return null;
        var sourceId = SourcePreview.PersonId;
        var replacementId = ReplacementPreview?.PersonId;
        if (sourceId <= 0 || replacementId == sourceId ||
            Mode == PersonDeleteMode.WithReplacement && replacementId is null ||
            Mode == PersonDeleteMode.WithoutReplacement && replacementId is not null)
            return null;
        ConfirmationPreview = new PersonDeletePreview(new PersonDeleteConfirmation(Mode, SourcePreview, ReplacementPreview));
        return ConfirmationPreview;
    }

    /// <summary>Выполняет один вызов, блокирует повтор после неизвестного исхода.</summary>
    public async Task<PersonDeleteResult> ExecuteAsync()
    {
        var preview = CreateConfirmation();
        if (preview is null) return new(PersonDeleteStatus.Invalid);
        using var execution = _execution = new CancellationTokenSource();
        Executing = true;
        try
        {
            var result = await PersonDeleteData.ExecuteConfirmedAsync(_sourcePersons, _users,
                _windowsPrincipal, preview.Confirmation, execution.Token);
            if (result.Status == PersonDeleteStatus.Ready)
            {
                Result = result.ReplacementPersonId;
                _completed = true;
                ConfirmationPreview = null;
            }
            return result;
        }
        catch (Exception)
        {
            Uncertain = true;
            return new(PersonDeleteStatus.Conflict);
        }
        finally { _execution = null; Executing = false; }
    }

    private async Task LoadSourceAsync(int personId)
    {
        var cts = _sourceCts = new CancellationTokenSource();
        try
        {
            var party = await PersonDeleteData.ReadPartyAsync(_sourcePersons, personId, cts.Token);
            if (_sourceCts == cts && !cts.IsCancellationRequested)
            {
                SourcePreview = party;
                SourceFailed = party is null;
            }
        }
        catch (Microsoft.Data.SqlClient.SqlException)
        {
            if (_sourceCts == cts && !cts.IsCancellationRequested) SourceFailed = true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        finally
        {
            if (_sourceCts == cts)
            {
                LoadingSource = false;
                _sourceCts = null;
            }
            cts.Dispose();
        }
    }

    private async Task LoadReplacementAsync(int personId)
    {
        var cts = _replacementCts = new CancellationTokenSource();
        try
        {
            using var persons = _replacementFactory(_replacementPersons);
            var party = await PersonDeleteData.ReadPartyAsync(persons, personId, cts.Token);
            if (_replacementCts == cts && !cts.IsCancellationRequested)
            {
                ReplacementPreview = party;
                ReplacementFailed = party is null;
            }
        }
        catch (Microsoft.Data.SqlClient.SqlException)
        {
            if (_replacementCts == cts && !cts.IsCancellationRequested) ReplacementFailed = true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        finally
        {
            if (_replacementCts == cts)
            {
                LoadingReplacement = false;
                _replacementCts = null;
            }
            cts.Dispose();
        }
    }

    private void Invalidate()
    {
        _execution?.Cancel();
        ConfirmationPreview = null;
        Result = null;
    }

    private void CancelSource()
    {
        _sourceCts?.Cancel();
        _sourceCts?.Dispose();
        _sourceCts = null;
        LoadingSource = false;
    }

    private void CancelReplacement()
    {
        _replacementCts?.Cancel();
        _replacementCts?.Dispose();
        _replacementCts = null;
        LoadingReplacement = false;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Invalidate();
        CancelSource();
        CancelReplacement();
    }
}
