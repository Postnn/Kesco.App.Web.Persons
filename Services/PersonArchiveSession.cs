namespace Kesco.App.Web.Persons.Services;

/// <summary>Состояние локального клиента архива для конкретной команды.</summary>
public enum PersonArchiveStatus
{
    /// <summary>Требуется ожидание.</summary>
    Wait,
    /// <summary>Клиент завершил команду без сообщения.</summary>
    Completed,
    /// <summary>Клиент вернул ноль, наличие документов неизвестно.</summary>
    Zero,
    /// <summary>Ошибка архива.</summary>
    Error,
    /// <summary>Пользователь отменил действие.</summary>
    Cancelled,
    /// <summary>Ответ потерян, повтор запрещён.</summary>
    Unknown
}

/// <summary>Исполнитель и опрос одной команды. Рабочий поставщик не зарегистрирован.</summary>
public interface IPersonArchiveClient
{
    /// <summary>Однократно передаёт запрос поиска по лицу.</summary>
    Task<string> ExecuteAsync(Guid request, string command, string arguments, CancellationToken token);
    /// <summary>Читает ответ конкретной команды без её повторения.</summary>
    Task<string> PollAsync(Guid request, CancellationToken token);
}

/// <summary>Одна команда в одном досье. Ожидание ограничено общим сроком.</summary>
public sealed class PersonArchiveSession(IPersonArchiveClient client)
{
    private int _busy;
    /// <summary>Нельзя повторить команду до выяснения результата.</summary>
    public bool Uncertain { get; private set; }

    /// <summary>Открывает поиск документов и различает неопределённый исход и явную ошибку клиента.</summary>
    public async Task<PersonArchiveStatus> SearchAsync(int personId, CancellationToken token, TimeSpan? timeout = null)
    {
        if (personId <= 0) throw new ArgumentOutOfRangeException(nameof(personId));
        if (token.IsCancellationRequested) return PersonArchiveStatus.Cancelled;
        if (Interlocked.Exchange(ref _busy, 1) != 0) return PersonArchiveStatus.Wait;
        try
        {
            if (Uncertain) return PersonArchiveStatus.Unknown;
            using var pending = CancellationTokenSource.CreateLinkedTokenSource(token);
            pending.CancelAfter(timeout ?? TimeSpan.FromSeconds(15));
            var request = Guid.NewGuid();
            var value = await client.ExecuteAsync(request, "SEARCHDISCONNECTED", $"persons={personId}", pending.Token)
                .WaitAsync(pending.Token);
            while (value == "WAIT")
            {
                await Task.Delay(250, pending.Token);
                value = await client.PollAsync(request, pending.Token).WaitAsync(pending.Token);
            }
            pending.Token.ThrowIfCancellationRequested();
            return value switch
            {
                "-1" => PersonArchiveStatus.Error,
                "0" => PersonArchiveStatus.Zero,
                "CANCEL" => PersonArchiveStatus.Cancelled,
                "1" => PersonArchiveStatus.Completed,
                _ => MarkUnknown()
            };
        }
        catch (Exception) { return MarkUnknown(); }
        finally { Volatile.Write(ref _busy, 0); }
    }

    private PersonArchiveStatus MarkUnknown()
    {
        Uncertain = true;
        return PersonArchiveStatus.Unknown;
    }
}
