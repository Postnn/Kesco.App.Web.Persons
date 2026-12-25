using Clayzor.Lib.Web.Controls.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.JSInterop;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Единый возврат ID строки и ID лица по каналу редактора.</summary>
public static class PersonEditorResult
{
    /// <summary>Возвращает ID результата по Clay/MVC/legacy, а в Browse открывает досье фактического лица.</summary>
    public static async Task<bool> ReturnAsync(IJSRuntime js, NavigationManager navigation, IConfiguration config,
        PersonDialogEntry entry, string? requestId, int id, int personId, string label, int? sectionId,
        CancellationToken cancellationToken = default)
    {
        if (entry.Return == PersonReturnMode.Browse)
        {
            navigation.NavigateTo(QueryHelpers.AddQueryString(navigation.ToAbsoluteUri("Dossier.aspx").AbsoluteUri,
                "id", personId.ToString()));
            return true;
        }
        if (!entry.CanDeliver) return false;
        if (entry.Return == PersonReturnMode.Clay)
            return await js.InvokeAsync<bool>("claySelectAdvancedSearch.returnValue", cancellationToken, requestId,
                entry.ReturnFormat == "items" ? new[] { new { value = id, label, sectionId } } : id);
        return await ClayDialogResult.ReturnAsync(js, navigation, config, entry.Return == PersonReturnMode.Mvc
            ? new[] { new { value = id.ToString(), label, sectionId } }
            : PersonDialogResult.LegacyText(new PersonChoice(id, label)), false);
    }
}
