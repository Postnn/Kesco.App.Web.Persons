using System.Buffers.Binary;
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
            var contentType = ImageContentType(bytes);
            return contentType is null ? Results.NotFound() : Results.Bytes(bytes!, contentType);
        }).RequireAuthorization();
    }

    internal static string? ImageContentType(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return null;
        if (bytes.Length >= 5 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF &&
            bytes[^2] == 0xFF && bytes[^1] == 0xD9) return "image/jpeg";
        if (bytes.Length >= 7 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 &&
            bytes[3] == 0x38 && (bytes[4] == 0x37 || bytes[4] == 0x39) && bytes[5] == 0x61 &&
            bytes[^1] == 0x3B) return "image/gif";
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        return bytes.AsSpan(0, Math.Min(bytes.Length, png.Length)).SequenceEqual(png) && IsCompletePng(bytes) ? "image/png" : null;
    }

    private static bool IsCompletePng(byte[] bytes)
    {
        var offset = 8;
        var header = false;
        var data = false;
        while (offset < bytes.Length)
        {
            if (offset + 12 > bytes.Length) return false;
            var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset, 4));
            if (length < 0 || length > bytes.Length - offset - 12) return false;
            var type = bytes.AsSpan(offset + 4, 4);
            if (!header)
            {
                if (length != 13 || !type.SequenceEqual("IHDR"u8)) return false;
                header = true;
            }
            if (type.SequenceEqual("IDAT"u8) && length > 0) data = true;
            if (type.SequenceEqual("IEND"u8))
                return header && data && length == 0 && offset + 12 == bytes.Length;
            offset += 12 + length;
        }
        return false;
    }
}
