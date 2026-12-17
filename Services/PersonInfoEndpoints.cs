using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Persons;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Маршруты краткой подсказки и логотипа лица.</summary>
public static class PersonInfoEndpoints
{
    /// <summary>Регистрирует защищённые чтения без прокси произвольных URL.</summary>
    public static void Map(WebApplication app)
    {
        app.MapGet("/PersonInfo/{id:int}", async (int id, DbManager persons,
            [FromKeyedServices("DS_user")] DbManager users, CancellationToken token) =>
        {
            var info = await PersonInfoData.ReadAsync(persons, users, id, token);
            return info is null ? Results.NotFound() : Results.Json(info);
        }).RequireAuthorization();

        app.MapGet("/PersonLogo/{id:int}", async (int id, DbManager persons, CancellationToken token) =>
        {
            var bytes = await PersonInfoData.ReadLogotypeAsync(persons, id, token);
            return bytes is null ? Results.NotFound() : Results.Bytes(bytes, ImageContentType(bytes));
        }).RequireAuthorization();
    }

    private static string ImageContentType(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF ? "image/jpeg" :
        bytes.Length >= 6 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 ? "image/gif" : "image/png";
}
