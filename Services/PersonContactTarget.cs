using System.Net.Mail;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Назначение команды. CID — владелец, ContactId — строка досье.</summary>
public sealed record PersonContactTarget(int PersonId, int? ContactId, int Type, string Text, string Phone)
{
    /// <summary>Тип владельца в договоре клиента контактов.</summary>
    public int CType => 3;

    /// <summary>Выделяет адресата без извлечения номера из отображаемой подписи.</summary>
    public string? Destination()
    {
        if (PersonId <= 0 || ContactId is <= 0 || string.IsNullOrWhiteSpace(Text) || Text.Any(char.IsControl)) return null;
        if (Type is >= 20 and <= 39)
        {
            var digits = Phone.StartsWith('+') ? Phone[1..] : Phone;
            return digits.Length is > 0 and <= 15 && digits.All(char.IsAsciiDigit) ? Phone : null;
        }
        // Для -1 источник даёт подпись сотрудника, подтверждённого номера нет.
        if (Type is -2 or 40)
        {
            var recipients = Text.Split(';', StringSplitOptions.TrimEntries);
            foreach (var address in recipients)
                if (address.Any(char.IsWhiteSpace) || !MailAddress.TryCreate(address, out var mail) ||
                    mail.Address != address || !mail.Host.Contains('.') || address.IndexOfAny(['?', '#', '&']) >= 0)
                    return null;
            return string.Join("; ", recipients);
        }
        return Type == 50 && Uri.TryCreate(Text, UriKind.Absolute, out var uri) &&
            uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0 ? uri.AbsoluteUri : null;
    }
}

/// <summary>Изолированное подтверждение адресата и отдельная команда. Рабочий поставщик не подключён.</summary>
public interface IPersonContactClient
{
    /// <summary>Определяет доступность клиента и подтверждает адресата без внешнего действия.</summary>
    Task<string?> ConfirmAsync(PersonContactTarget target, CancellationToken token);
    /// <summary>Передаёт одну команду для подтверждённого адресата.</summary>
    Task<bool> SendAsync(PersonContactTarget target, string destination, CancellationToken token);
}
