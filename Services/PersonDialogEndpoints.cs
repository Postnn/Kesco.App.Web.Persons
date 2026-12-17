using Microsoft.AspNetCore.Http;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Тонкие маршруты совместимости Persons.</summary>
public static class PersonDialogEndpoints
{
    /// <summary>Принимает Start с clientContext, не исполняя переданный JavaScript.</summary>
    public static void Map(WebApplication app) =>
        app.MapMethods("/Default.aspx/Start", ["GET", "POST"], Start).RequireAuthorization();

    /// <summary>Разрешает только подтверждённый локальный переход Search.</summary>
    public static IResult Start(HttpContext context)
    {
        if (context.Request.ContentLength > 65536) return Results.StatusCode(413);
        var clientContext = context.Request.HasFormContentType
            ? context.Request.Form["clientContext"].ToString()
            : context.Request.Query["clientContext"].ToString();
        var target = PersonDialogEntry.Start(context.Request.PathBase.Value == null
            ? new Uri($"{context.Request.Scheme}://{context.Request.Host}")
            : new Uri($"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}"), clientContext);
        return target == null ? Results.BadRequest() : Results.Redirect(target, permanent: false, preserveMethod: false);
    }
}
