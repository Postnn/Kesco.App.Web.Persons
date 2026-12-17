namespace Kesco.App.Web.Persons.Services;

/// <summary>Элемент выбора с устойчивым ID и отображаемой подписью.</summary>
public sealed record PersonSelectionItem(int Id, string Label);

/// <summary>Выдача поиска с признаком неполного результата.</summary>
public sealed record PersonSelectionSearchResult(IReadOnlyList<PersonSelectionItem> Items, bool HasMore);

/// <summary>Исход клавиатурной операции.</summary>
public enum PersonSelectionOutcome
{
    /// <summary>Значение подтверждено.</summary>
    Selected,
    /// <summary>Нужен явный выбор из списка.</summary>
    Choices,
    /// <summary>Ответ устарел или отменён.</summary>
    Cancelled,
    /// <summary>Совпадений нет.</summary>
    NoMatch,
    /// <summary>Результат неполон, автовыбор запрещён.</summary>
    HasMore
}

/// <summary>Хранит подтверждённую пару и редактируемый текст независимо от формы.</summary>
public sealed class PersonSelectionSession : IDisposable
{
    private PersonSelectionItem? _selected;
    private PersonSelectionItem? _beforeEdit;
    private int _version;
    private CancellationTokenSource? _pending;
    private bool _disposed;

    /// <summary>Текущий текст ввода.</summary>
    public string Text { get; private set; } = "";
    /// <summary>Подтверждённый ID; null до принятия варианта.</summary>
    public int? SelectedId => _selected?.Id;
    /// <summary>Обязательность вычисляется по принятому ID, а не по тексту.</summary>
    public bool RequiredSatisfied => SelectedId.HasValue;
    /// <summary>Есть неподтверждённый текст.</summary>
    public bool HasUnacceptedInput => _selected is null && _beforeEdit is not null || Text != (_selected?.Label ?? "");

    /// <summary>Принимает конкретный элемент и отменяет прежние запросы.</summary>
    public void Select(PersonSelectionItem item)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending();
        _selected = item;
        _beforeEdit = item;
        Text = item.Label;
    }

    /// <summary>Изменяет только текст; прежний ID не отправляется при записи.</summary>
    public void Edit(string? text)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending();
        _selected = null;
        Text = text ?? "";
    }

    /// <summary>Esc восстанавливает прежнюю пару без закрытия редактора.</summary>
    public void Escape()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CancelPending();
        _selected = _beforeEdit;
        Text = _selected?.Label ?? "";
    }

    /// <summary>Enter выбирает активный элемент либо ищет, но никогда не отправляет форму.</summary>
    public async Task<(PersonSelectionOutcome Outcome, IReadOnlyList<PersonSelectionItem> Items)> EnterAsync(
        Func<string, CancellationToken, Task<PersonSelectionSearchResult>> search,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_selected != null && Text == _selected.Label)
            return (PersonSelectionOutcome.Selected, [_selected]);
        CancelPending();
        var version = ++_version;
        var pending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _pending = pending;
        var text = Text;
        try
        {
            var result = await search(text, pending.Token);
            if (version != _version || pending.IsCancellationRequested) return (PersonSelectionOutcome.Cancelled, []);
            if (result.HasMore) return (PersonSelectionOutcome.HasMore, result.Items);
            if (result.Items.Count == 0) return (PersonSelectionOutcome.NoMatch, []);
            if (result.Items.Count > 1) return (PersonSelectionOutcome.Choices, result.Items);
            Select(result.Items[0]);
            return (PersonSelectionOutcome.Selected, result.Items);
        }
        catch (OperationCanceledException) when (version != _version && !cancellationToken.IsCancellationRequested)
        {
            return (PersonSelectionOutcome.Cancelled, []);
        }
        finally
        {
            if (version == _version)
            {
                _pending = null;
                pending.Dispose();
            }
        }
    }

    private void CancelPending()
    {
        _version++;
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelPending();
    }
}
