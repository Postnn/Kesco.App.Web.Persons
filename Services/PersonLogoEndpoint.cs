using System.Globalization;
using System.Security.Cryptography;
using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Persons;
using Microsoft.Data.SqlClient;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Выдаёт последний логотип лица в GIF с пропорциональным размером и приватным условным кэшем.</summary>
public static class PersonLogoEndpoint
{
    private const int MaxPixels = 16_000_000;

    /// <summary>Регистрирует текущий и совместимые маршруты логотипа.</summary>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/PersonLogo/{id:int}", HandleAsync).RequireAuthorization();
        endpoints.MapGet("/PersonLogo", HandleAsync).RequireAuthorization();
        endpoints.MapGet("/Assets/Logo", HandleAsync).RequireAuthorization();
        endpoints.MapGet("/Assets.aspx/Logo", HandleAsync).RequireAuthorization();
        endpoints.MapGet("/Assets/Logo/{id:int}", HandleAsync).RequireAuthorization();
        endpoints.MapGet("/Assets.aspx/Logo/{id:int}", HandleAsync).RequireAuthorization();
    }

    /// <summary>Проверяет владельца и версию изображения до условного ответа.</summary>
    public static async Task<IResult> HandleAsync(HttpContext context, DbManager persons,
        IConfiguration config, CancellationToken cancellationToken)
    {
        if (context.User.Identity is not { IsAuthenticated: true }) return Results.Unauthorized();
        var request = context.Request;
        var response = context.Response;
        response.Headers.CacheControl = "private, no-store";

        IResult Placeholder()
        {
            var root = config["URI_styles"]?.TrimEnd('/');
            return string.IsNullOrEmpty(root) ? Results.NotFound() : Results.Redirect($"{root}/AlfNoPhoto.jpg");
        }

        int? personId = Positive(request.Query["id"]);
        var routeId = Positive(context.Request.RouteValues["id"]?.ToString());
        if (request.RouteValues.ContainsKey("id") && routeId is null) return Placeholder();
        if (personId.HasValue && routeId.HasValue && personId != routeId) return Placeholder();
        if (request.Query.ContainsKey("id") && personId is null) return Placeholder();
        personId ??= routeId;
        int? photoId = Positive(request.Query["phId"]);
        if (request.Query.ContainsKey("phId") && photoId is null ||
            personId is null && photoId is null) return Placeholder();
        int? width = Positive(request.Query["w"]);
        int? height = Positive(request.Query["h"]);
        if (request.Query.ContainsKey("w") && width is null ||
            request.Query.ContainsKey("h") && height is null) return Placeholder();

        PersonLogotype? photo;
        try
        {
            photo = await PersonInfoData.ReadLogotypeEntryAsync(persons, personId, photoId, cancellationToken);
        }
        catch (SqlException)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
        if (photo?.Bytes is null || photo.ChangedAt is null || photo.Bytes.Length is 0 or > 8_388_608)
            return Placeholder();

        var modified = DateTime.SpecifyKind(photo.ChangedAt.Value, DateTimeKind.Utc);
        var tag = $"\"logo-{(photoId.HasValue ? "phid" : "pid")}{photoId ?? personId}-t{modified.Ticks}" +
            $"-w{width ?? 0}-h{height ?? 0}-{Convert.ToHexString(SHA256.HashData(photo.Bytes))}\"";
        try
        {
            var identified = Image.Identify(photo.Bytes);
            if (identified.Width <= 0 || identified.Height <= 0 || (long)identified.Width * identified.Height > MaxPixels)
                return Placeholder();
            response.Headers.ETag = tag;
            response.Headers.LastModified = modified.ToString("R", CultureInfo.InvariantCulture);
            response.Headers.CacheControl = "private, no-cache";
            using var image = Image.Load(photo.Bytes);
            if (image.Width <= 0 || image.Height <= 0 || (long)image.Width * image.Height > MaxPixels) return Placeholder();
            var targetWidth = height.HasValue ? (long)height.Value * image.Width / image.Height : width ?? image.Width;
            var targetHeight = height ?? (width.HasValue ? (long)width.Value * image.Height / image.Width : image.Height);
            if (targetWidth < 1 || targetHeight < 1 || targetWidth * targetHeight > MaxPixels) return Placeholder();
            if (request.GetTypedHeaders().IfNoneMatch?.Any(item => item.Tag == tag || item.Tag == "*") == true)
                return Results.StatusCode(StatusCodes.Status304NotModified);

            using var resized = image.Clone(operation => operation.Resize((int)targetWidth, (int)targetHeight));
            using var output = new MemoryStream();
            resized.SaveAsGif(output);
            return Results.Bytes(output.ToArray(), "image/gif");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error) when (error is not SqlException)
        {
            return Placeholder();
        }
    }

    private static int? Positive(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : null;
}
