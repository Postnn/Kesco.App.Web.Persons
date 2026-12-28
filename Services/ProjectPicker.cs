using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Web.Controls.Components.Select;
using Clayzor.Lib.Web.Controls.Services;
using Microsoft.AspNetCore.WebUtilities;

namespace Kesco.App.Web.Persons.Services;

internal static class ProjectPicker
{
    internal static async Task<ClaySelectExternalResult<PersonFilterLookup,int?>?> Open(
        ClaySelectAdvancedSearchContext context,ClaySelectAdvancedSearchService windows,string? address,
        int? selected,Func<bool> current,CancellationToken token)
    {
        if(string.IsNullOrWhiteSpace(address) || !current()) return null;
        var query=new Dictionary<string,string?> { ["search"]=context.SearchText };
        if (selected is >0) query.Add("selectedid",selected.Value.ToString());
        var url=QueryHelpers.AddQueryString(address,query);
        await windows.OpenItemAsync<PersonFilterLookup,int?>(url,(id,label)=>new(){Id=id,Name=label},
            (choice,ct)=>!current() || ct.IsCancellationRequested
                ? Task.FromResult(ClaySelectReturnDecision.Stale):context.ApplyAsync(choice,ct),token);
        return null;
    }
}
