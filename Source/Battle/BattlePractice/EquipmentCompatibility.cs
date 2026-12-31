using System;
using System.Collections.Generic;
using System.Linq;

namespace BattlePractice;

internal readonly record struct CharacterEquipmentTypes(int Character, int Weapon, int Armor);

internal static class EquipmentCompatibility
{
    private static readonly Dictionary<int, CharacterEquipmentTypes> TypesByCharacter =
        Catalog.EquipmentTypes.ToDictionary(x => x.Character);

    internal static bool CanEquip(Ally character, EquipmentItem item)
    {
        if (character == null || item == null || !TypesByCharacter.TryGetValue(character.Character, out var types))
            return false;
        return item.Kind switch
        {
            0 => item.EquipmentType == types.Weapon && item.EquipmentType == character.Weapon,
            1 => item.EquipmentType == types.Armor,
            2 => true,
            _ => false
        };
    }

    internal static EquipmentItem[] Choices(Ally character, IEnumerable<EquipmentItem> equipment, int kind, string search)
    {
        if (character == null || kind < 0 || kind > 2) return Array.Empty<EquipmentItem>();
        return equipment.Where(item => item.Kind == kind && CanEquip(character, item) &&
            (string.IsNullOrWhiteSpace(search) ||
             item.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
             item.Id.ToString().Contains(search) || item.Rank.ToString() == search)).ToArray();
    }
}
