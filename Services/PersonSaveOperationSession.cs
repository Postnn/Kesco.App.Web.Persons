using Clayzor.Lib.Entities.Persons;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Сериализует Enter и кнопку сохранения одного редактора без повторного бизнес-вызова.</summary>
public sealed class PersonSaveOperationSession
{
    /// <summary>Выполняется ли операция в текущем редакторе.</summary>
    public bool Running { get; private set; }

    /// <summary>Выполняет один цикл; параллельный вызов возвращает null и не запускает вторую операцию.</summary>
    public async Task<PersonSaveOperationResult?> RunAsync(
        Func<CancellationToken, Task<PersonSaveOperationResult>> operation, CancellationToken cancellationToken = default)
    {
        if (Running) return null;
        Running = true;
        try { return await operation(cancellationToken); }
        finally { Running = false; }
    }
}
