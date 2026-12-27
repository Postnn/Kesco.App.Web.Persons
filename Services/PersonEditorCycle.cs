using Clayzor.Lib.Web.Controls.Components.Form;
using MudBlazor;
using MudBlazor.Extensions;
using MudBlazor.Extensions.Options;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Версия ввода и разделение записи, возврата и перечитывания одного редактора Persons.</summary>
internal sealed class PersonEditorCycle
{
    private string? _original;
    private string? _observed;
    private long _revision;
    private long _generation;
    private object? _write;

    internal bool ReadingSaved { get; set; }

    internal bool Saving => _write != null;

    internal static bool IsTemporary(Microsoft.Data.SqlClient.SqlException error) =>
        error.Number is -2 or 1205 || error.IsTransient;

    internal void Loaded(string current)
    {
        ReadingSaved = false;
        _generation++;
        _write = null;
        _observed = _original = current;
    }

    internal bool Changed(string current)
    {
        if (current != _observed)
        {
            _observed = current;
            _revision++;
        }
        return _original is not null && _original != current;
    }

    internal Task<ClayEditorState?> StateAsync(bool unavailable, bool changed, long generation) =>
        Task.FromResult<ClayEditorState?>(unavailable || Saving ? null :
            new ClayEditorState(changed, generation, _revision, _generation));

    internal async Task<bool> WriteAsync(Func<Task> save, Func<bool> confirmed, Func<Task> redraw)
    {
        if (Saving) return false;
        var owner = _write = new object();
        try
        {
            var pending = save();
            await redraw();
            await pending;
            return _write == owner && confirmed();
        }
        finally
        {
            if (_write == owner)
            {
                _write = null;
                await redraw();
            }
        }
    }

    internal async Task<bool> AllowNavigationAsync(IDialogService dialogs, Func<Task<ClayEditorState?>> read)
    {
        if (await read() is not { } state) return false;
        if (!state.Modified) return true;
        var dialog = await dialogs.ShowExAsync<ClayEditorCancelDialog>("Отмена изменений",
            new DialogParameters { [nameof(ClayEditorCancelDialog.AllowReset)] = false },
            new DialogOptionsEx { CloseButton = true, CloseOnEscapeKey = true,
                DragMode = MudDialogDragMode.Simple, BackdropClick = false });
        return await dialog.Result is { Canceled: false, Data: ClayEditorCancelChoice.CloseWithoutSaving } &&
            await read() == state;
    }
}
