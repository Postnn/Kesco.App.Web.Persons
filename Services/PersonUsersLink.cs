using Microsoft.AspNetCore.WebUtilities;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Строит прямой вход в карточку Users без возвратного user.aspx.</summary>
public static class PersonUsersLink
{
    /// <summary>Нормализует исторический /user.aspx в /user и сохраняет существующий query.</summary>
    public static string? EmployeeUrl(IConfiguration config, int employeeId)
    {
        var configured = config["URI_user_form"];
        if (employeeId <= 0 || string.IsNullOrWhiteSpace(configured)) return null;
        var address = configured.Trim();
        var suffix = address.IndexOfAny(['?', '#']) is var index && index >= 0 ? address[index..] : "";
        if (index >= 0) address = address[..index];
        if (address.EndsWith("/user.aspx", StringComparison.OrdinalIgnoreCase)) address = address[..^5];
        return QueryHelpers.AddQueryString(address + suffix, "id", employeeId.ToString());
    }
}
