using System.Xml;
using System.Xml.Linq;
using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Inventory;
using Clayzor.Lib.Entities.Persons;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Совместимость с клиентом wsdirect. До приёмки маршрут остаётся у legacy.</summary>
public static class PersonSoapAdapter
{
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Ns = "http://tempuri.org/";

    /// <summary>Обрабатывает запрос SOAP 1.1 в контексте Windows. В Program не зарегистрирован.</summary>
    public static async Task<IResult> HandleAsync(HttpContext context,
        [FromKeyedServices("DS_user")] DbManager users,
        [FromKeyedServices("DS_person")] DbManager persons,
        [FromKeyedServices("DS_doc")] DbManager documents, CancellationToken token)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (context.User.Identity is not { IsAuthenticated: true, Name: { Length: > 0 } name })
            return Results.Unauthorized();
        var request = context.Request;
        if (request.Method != "POST" || request.ContentType?.Split(';')[0].Trim()
            .Equals("text/xml", StringComparison.OrdinalIgnoreCase) != true) return Results.StatusCode(415);
        if (request.ContentLength > 262144) return Results.StatusCode(413);
        try
        {
            using var reader = XmlReader.Create(request.Body, new XmlReaderSettings
            {
                Async = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 262144
            });
            var doc = await XDocument.LoadAsync(reader, LoadOptions.None, token);
            if (doc.Root?.Name != Soap + "Envelope" ||
                doc.Root.Elements(Soap + "Body").ToArray() is not [var body] ||
                body.Elements().ToArray() is not [var operation] || operation.Name.Namespace != Ns ||
                request.Headers["SOAPAction"].ToString().Trim('"') != Ns.NamespaceName + operation.Name.LocalName)
                return Fault(true);
            var method = operation.Name.LocalName;
            var inputs = operation.Elements().ToArray();
            string[] names = method switch
            {
                "Search" or "SearchBIK" or "SearchSWIFT" => ["searchText", "searchParams"],
                "GetCaption" => ["id"],
                "GetPersonID" => [],
                "GetFullName" or "GetInfo" => ["id", "date"],
                "GetType" or "GetInn" or "GetContactInfo" or "RW_GetCaption" or "RW_GetFormatCaption" => ["id"],
                "GetContactTypes" => [],
                "RW_Search" => ["searchText", "searchParams"],
                "IsCountryInCustomUnion" => ["idCountry"],
                "Contact" => ["АдресИндекс", "АдресОбласть", "АдресГород", "Адрес", "КодСтраны"],
                _ => throw new FormatException()
            };
            if (method is "GetFullName" or "GetInfo" && inputs.Length == 1)
                inputs = [inputs[0], new XElement(Ns + "date")];
            if (!inputs.Select(x => x.Name).SequenceEqual(names.Select(n => Ns + n)) ||
                inputs.Any(x => x.HasElements)) return Fault(true);

            // Синтаксис строки фильтров проверяем до любого обращения к БД, включая DS_user.
            var filters = method is "Search" or "SearchBIK" or "SearchSWIFT" or "RW_Search"
                ? PersonSoapSearch.Parse(inputs[1].Value) : null;
            var actor = await Employee.GetCurrentWithRolesAsync(users, name, token);
            if (actor is not { Id: > 0 }) return Results.StatusCode(403);
            var result = new XElement(Ns + (method + "Response"));
            void Add(object value) => result.Add(new XElement(Ns + (method + "Result"), value));
            switch (method)
            {
                case "GetCaption":
                    Add(await PersonSoapData.CaptionAsync(persons, actor, (int)inputs[0], token));
                    break;
                case "GetPersonID":
                    Add(await PersonSoapData.DocumentPersonAsync(documents, actor, token));
                    break;
                case "GetFullName":
                    Add(await PersonSoapData.FullNameAsync(persons, actor, (int)inputs[0], Day(inputs[1].Value), token));
                    break;
                case "GetType":
                    Add(await PersonSoapData.TypeAsync(persons, actor, (int)inputs[0], token));
                    break;
                case "GetInn":
                    Add(await PersonSoapData.InnAsync(persons, actor, (int)inputs[0], token));
                    break;
                case "GetInfo":
                    var info = await PersonSoapData.InfoAsync(persons, actor, (int)inputs[0], Day(inputs[1].Value), token);
                    result.Add(new XElement(Ns + "fullName", info.FullName), new XElement(Ns + "inn", info.Inn),
                        new XElement(Ns + "corAccount", info.CorAccount), new XElement(Ns + "bik", info.Bik),
                        new XElement(Ns + "bProject", info.BProject), new XElement(Ns + "kpp", info.Kpp),
                        new XElement(Ns + "jAddress", info.JAddress));
                    break;
                case "GetContactInfo":
                    var contacts = await PersonSoapData.ContactsAsync(persons, actor, (int)inputs[0], token);
                    result.Add(new XElement(Ns + "workPhones", contacts.Phones), new XElement(Ns + "postAddress", contacts.Address));
                    break;
                case "GetContactTypes":
                    Add(await PersonSoapData.ContactTypesAsync(persons, actor, token));
                    break;
                case "RW_GetCaption":
                case "RW_GetFormatCaption":
                    Add(await PersonSoapData.RailCaptionAsync(persons, actor, (int)inputs[0], method == "RW_GetFormatCaption", token));
                    break;
                case "RW_Search":
                    Add(await PersonSoapSearch.RailAsync(persons, actor, inputs[0].Value, filters!, token));
                    break;
                case "IsCountryInCustomUnion":
                    Add(await PersonSoapData.UnionCountAsync(persons, actor, (int)inputs[0], token));
                    break;
                case "Contact":
                    Add(await PersonSoapData.AddressAsync(persons, actor, inputs[0].Value, inputs[1].Value,
                        inputs[2].Value, inputs[3].Value, (int)inputs[4], token));
                    break;
                case "Search":
                    Add(await PersonSoapSearch.SearchAsync(persons, actor, inputs[0].Value, filters!, token));
                    break;
                case "SearchBIK":
                case "SearchSWIFT":
                    var bank = await PersonSoapSearch.BankAsync(persons, actor, method == "SearchSWIFT",
                        inputs[0].Value, filters!, token);
                    Add(bank.Matches);
                    result.Add(new XElement(Ns + "id", bank.Id));
                    break;
            }
            return Envelope(result, 200);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error) when (error is XmlException or FormatException or OverflowException) { return Fault(true); }
        catch (Exception) { return Fault(false); }
    }

    private static DateTime Day(string input) => string.IsNullOrWhiteSpace(input) ? DateTime.Today :
        DateTime.ParseExact(input.Trim(), ["yyyyMMdd", "yyyy-MM-dd", "dd.MM.yyyy", "d.M.yyyy"],
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None);

    private static IResult Fault(bool client) => Envelope(new XElement(Soap + "Fault",
        new XElement("faultcode", client ? "soap:Client" : "soap:Server"),
        new XElement("faultstring", client ? "Неверные параметры запроса." : "Ошибка чтения данных.")), 500);

    private static IResult Envelope(XElement value, int status) => Results.Text(
        new XElement(Soap + "Envelope", new XAttribute(XNamespace.Xmlns + "soap", Soap.NamespaceName),
            new XElement(Soap + "Body", value)).ToString(SaveOptions.DisableFormatting),
        "text/xml", System.Text.Encoding.UTF8, status);
}
