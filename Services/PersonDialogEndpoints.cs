using Microsoft.AspNetCore.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Clayzor.Lib.Web.Controls.Services;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Тонкие маршруты совместимости Persons.</summary>
public static class PersonDialogEndpoints
{
    /// <summary>Принимает Start с clientContext, не исполняя переданный JavaScript.</summary>
    public static void Map(WebApplication app)
    {
        app.MapMethods("/Default.aspx/Start", ["GET", "POST"], Start).RequireAuthorization();
        app.MapMethods("/DialogResult.ashx", ["GET", "POST"], ReceiveAsync).RequireAuthorization();
    }

    private static async Task<IResult> ReceiveAsync(HttpContext context, ClayDialogRegistry registry,
        IConfiguration config, ILogger<ClayDialogRegistry> logger, CancellationToken token)
    {
        var request = context.Request;
        if (HttpMethods.IsPost(request.Method) && request.HasFormContentType &&
            request.ContentLength is not > 262144 && context.User.Identity?.IsAuthenticated == true)
        {
            var form = await request.ReadFormAsync(token);
            string Field(string key) => form.ContainsKey(key) ? form[key].ToString() : request.Query[key].ToString();
            if (Field("callbackKey").Length > 0 && Field("control").Length > 0 &&
                Field("command").Length == 0 && Field("multiReturn") == "1" && form["value"].Count == 1)
            {
                var value = form["value"].ToString();
                if (value.Length > 262144) return Results.StatusCode(413);
                var escaped = Field("escaped") == "1";
                if (escaped)
                    value = Regex.Replace(value, "%(?:u([0-9a-fA-F]{4})|([0-9a-fA-F]{2}))", match =>
                        ((char)Convert.ToInt32(match.Groups[1].Value + match.Groups[2].Value, 16)).ToString());
                if (value.StartsWith('"'))
                {
                    string? text;
                    try { text = JsonSerializer.Deserialize<string>(value); }
                    catch (JsonException) { return Results.BadRequest(); }
                    var pair = text?.Split('\u001f', 2);
                    if (pair is not [var id, var label] ||
                        !int.TryParse(id, System.Globalization.NumberStyles.None, null, out var code) || code <= 0)
                        return Results.BadRequest();
                    var items = JsonSerializer.Serialize(new[] { new { value = id, label } });
                    var fields = form.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
                    fields["value"] = escaped ? items.Replace("%", "%25") : items;
                    request.Form = new FormCollection(fields, form.Files);
                }
            }
        }
        return await ClayDialogResult.HandleAsync(context, registry, config, logger, token);
    }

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
