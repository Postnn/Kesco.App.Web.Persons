using System.Globalization;
using Clayzor.Lib.Entities;
using Clayzor.Lib.Entities.Persons;
using Clayzor.Lib.Web.Controls.Services;

namespace Kesco.App.Web.Persons.Services;

/// <summary>Строгий вход редактора связи без влияния посторонних параметров URL.</summary>
public sealed record PersonLinkRequest(int Id, int? ParentId, int? ChildId, ТипыСвязейЛиц? TypeId)
{
    /// <summary>Фиксируется ли родитель при создании; при редактировании по ID фиксируется потомок, как в legacy.</summary>
    public bool FixedParent => Id == 0 && ParentId.HasValue;

    /// <summary>Разбирает только четыре известных ключа и отклоняет конфликт id с параметрами новой связи.</summary>
    public static PersonLinkRequest Parse(Uri address)
    {
        var values = ClayPageQuery.Parse(address, "id", "PersonLinkParent", "PersonLinkChild", "PersonLinkType");
        int? Read(string name, bool zeroAllowed = false)
        {
            if (!values.TryGetValue(name, out var value) || string.IsNullOrEmpty(value.ToString())) return null;
            if (!int.TryParse(value.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                id < 0 || id == 0 && !zeroAllowed) throw new FormatException($"Неверный параметр {name}.");
            return id;
        }
        var id = Read("id", true) ?? 0;
        var parent = Read("PersonLinkParent");
        var child = Read("PersonLinkChild");
        var rawType = Read("PersonLinkType");
        if (rawType.HasValue && !Enum.IsDefined(typeof(ТипыСвязейЛиц), rawType.Value))
            throw new FormatException("Неверный параметр PersonLinkType.");
        if (id > 0 && (parent.HasValue || child.HasValue || rawType.HasValue))
            throw new FormatException("Параметр id несовместим с параметрами новой связи.");
        if (id == 0 && (!rawType.HasValue || parent is null && child is null))
            throw new FormatException("Для новой связи укажите PersonLinkType и хотя бы одну сторону.");
        return new(id, parent, child, rawType.HasValue ? (ТипыСвязейЛиц)rawType.Value : null);
    }
}
